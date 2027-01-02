using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using InfiniteWorld.Core;
using InfiniteWorld.Hosting;
using InfiniteWorld.Bridge;
using InfiniteWorld.Admin.Core;
using AdminRegion=InfiniteWorld.Admin.Core.Region;

namespace InfiniteWorld.Bridge.Server
{
    /// <summary>Capture and native actions on UnityUpdate only; file serialization on AdminMailbox's worker.</summary>
    public sealed class GameAdmin : IDisposable
    {
        private readonly AdminMailbox mailbox;
        private readonly IweWorldDefinition definition=IweWorldDefinition.FromRoot(Environment.GetEnvironmentVariable("IWE_TEST_ROOT"));
        private double? bootstrapMs;
        private readonly string instance=Guid.NewGuid().ToString("N");
        private readonly BridgeConfiguration configuration;
        private readonly Process process=Process.GetCurrentProcess();
        private readonly Dictionary<int,long> joins=new Dictionary<int,long>();
        private readonly object logGate=new object();
        private readonly Queue<LogEntry> logs=new Queue<LogEntry>();
        private int regionSize=512,chunkSize=16;
        private long logId,failures,lastSave;
        private DateTime nextFast=DateTime.MinValue,nextWorld=DateTime.MinValue,nextSystem=DateTime.MinValue;
        private DateTime cpuAt=DateTime.UtcNow;
        private TimeSpan previousCpu;
        private double? cpu,uptime;
        private long? ram,managed;
        private int[] collections;
        private AdminRegion[] regions=new AdminRegion[0];private ChunkPoint[] chunks=new ChunkPoint[0];
        private int? nativeCount,added,removed,pendingLoads,pendingUnloads,references;private long? chunksUtc;
        private bool truncated,disposed,nativeReady;private string background="unavailable",persistence="not_started";
        public GameAdmin(string modPath)
        {
            if(definition!=null){string bootstrapRoot=Environment.GetEnvironmentVariable("IWE_TEST_ROOT");string stats=Path.Combine(bootstrapRoot,"runtime","Data","Worlds",definition.Name,"bootstrap-stats.txt");if(File.Exists(stats))foreach(string line in File.ReadAllLines(stats))if(line.StartsWith("generationMs=",StringComparison.Ordinal)){double value;if(double.TryParse(line.Substring(13),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&value>=0&&!double.IsInfinity(value)&&!double.IsNaN(value))bootstrapMs=value;}}
            var path=Path.Combine(modPath,"IWE.Admin.json");
            configuration=File.Exists(path)?AdminJson.Decode<BridgeConfiguration>(AdminSecurity.ReadBounded(path)):new BridgeConfiguration{Enabled=true,PlayerUpdateIntervalMs=500,WorldUpdateIntervalMs=2000};
            if(!configuration.Enabled)return;
            if(configuration.PlayerUpdateIntervalMs<250 || configuration.PlayerUpdateIntervalMs>5000 || configuration.WorldUpdateIntervalMs<1000 || configuration.WorldUpdateIntervalMs>10000)throw new ArgumentException("Invalid IWE.Admin.json update intervals.");
            string root=Path.Combine(GameIO.GetUserGameDataDir(),"IWE","Admin");mailbox=new AdminMailbox(root,instance);
            GameLog.Diagnostic+=Record;
            try{previousCpu=process.TotalProcessorTime;}catch{}
            GameLog.Info("ADMIN_BRIDGE_READY directory="+root+" transport=private-files instance="+instance);
        }
        public void Joined(ClientInfo client){if(client!=null){joins[client.ClientNumber]=AdminSecurity.NowMs;Record("INFO","PLAYER_JOIN entity="+client.entityId);}}
        public void Left(ClientInfo client){if(client!=null){joins.Remove(client.ClientNumber);Record("INFO","PLAYER_DISCONNECT entity="+client.entityId);}}
        private void Record(string level,string message)
        {
            lock(logGate)
            {
                // Only IWE-produced diagnostics, never raw authentication/platform logs.
                string text=message.Length>1200?message.Substring(0,1200):message;
                logs.Enqueue(new LogEntry{Id=(++logId).ToString(CultureInfo.InvariantCulture),UtcMs=AdminSecurity.NowMs,Level=level,Component=text.Split(' ')[0],Message=text});
                while(logs.Count>256)logs.Dequeue();
                if(level=="ERROR")Interlocked.Increment(ref failures);
                if(message.StartsWith("SESSION_READY",StringComparison.Ordinal))persistence="ready";
                if(message.StartsWith("SESSION_SAVED",StringComparison.Ordinal)){lastSave=AdminSecurity.NowMs;persistence="saved";}
                if(message.Contains("SAVE_FAILED") || message.Contains("PERSISTENCE_FAILED"))persistence="error";
            }
        }
        public void Pulse(ServerWorldSession session,NativeWorldObserver observer,bool offline=false)
        {
            if(mailbox==null || disposed)return;
            if(session!=null){regionSize=session.RegionSize;chunkSize=session.ChunkSize;}
            nativeReady=!offline && session!=null && session.NativeRegions!=null;
            if(nativeReady)mailbox.Pump(command=>
            {try{return Execute(command);}catch(Exception ex){Interlocked.Increment(ref failures);GameLog.Info("ADMIN_ACTION_DENIED action="+command.Action+" target="+command.Target+" reason="+ex.Message);throw;}});
            DateTime now=DateTime.UtcNow;if(!offline && now<nextFast)return;nextFast=now.AddMilliseconds(configuration.PlayerUpdateIntervalMs);
            var world=GameManager.Instance.World;
            if(now>=nextWorld || offline){CaptureWorld(session,observer);nextWorld=now.AddMilliseconds(configuration.WorldUpdateIntervalMs);}
            if(now>=nextSystem)
            {
                try{process.Refresh();var current=process.TotalProcessorTime;cpu=Math.Max(0,(current-previousCpu).TotalSeconds/(now-cpuAt).TotalSeconds*100/Environment.ProcessorCount);previousCpu=current;cpuAt=now;ram=process.WorkingSet64;managed=GC.GetTotalMemory(false);collections=new[]{GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)};uptime=Math.Max(0,(now-process.StartTime.ToUniversalTime()).TotalSeconds);}catch{cpu=null;ram=null;uptime=null;}
                nextSystem=now.AddSeconds(3);
            }
            LogEntry[] lines;string persist;long saved;lock(logGate){lines=logs.ToArray();persist=persistence;saved=lastSave;}
            var snapshot=new Snapshot{RegionSize=regionSize,ChunkSize=chunkSize,Schema=1,Instance=instance,UtcMs=AdminSecurity.NowMs,Online=!offline,Phase=offline?"offline":!nativeReady?"starting":"world_ready",Pid=process.Id,ServerName=GamePrefs.GetString(EnumGamePrefs.ServerName),World=GamePrefs.GetString(EnumGamePrefs.GameWorld)+"/"+GamePrefs.GetString(EnumGamePrefs.GameName),Seed=world==null?null:world.Seed.ToString(CultureInfo.InvariantCulture),WorldType=definition==null?"native/lab":StandaloneWorldIntegration.InfiniteWorldEnabled?"IWE procedural / native prototype":"IWE standalone finite",WorldId=definition==null?null:definition.Id,TerrainSeed=definition==null?null:definition.Seed.ToString(CultureInfo.InvariantCulture),GeneratorAlgorithm=definition==null?null:"coherent-v2",GeneratorProfile=definition==null?null:definition.ProfileFingerprint,WorldFormatVersion=definition==null?(int?)null:1,BootstrapSize=definition==null?(int?)null:definition.Size,BootstrapCreationMs=bootstrapMs,BootstrapCreationPercent=definition==null?(int?)null:100,BootstrapStatus=definition==null?null:offline?"offline":nativeReady?"loaded":"loading",GameVersion=RuntimeGuard.GameVersion,IweVersion=CompatibilityIdentity.CurrentModVersion,UptimeSeconds=uptime,CpuPercent=cpu,RamBytes=ram,ManagedBytes=managed,GcCollections=collections,TickRate=null,MaxPlayers=GamePrefs.GetInt(EnumGamePrefs.ServerMaxPlayerCount),Players=offline?new Player[0]:CapturePlayers(world),Admins=CaptureAdmins(),Regions=regions,Chunks=chunks,NativeChunks=nativeCount,ObservedAdded=added,ObservedRemoved=removed,ChunksUtcMs=chunksUtc,ChunkMapTruncated=truncated,PendingLoads=pendingLoads,PendingUnloads=pendingUnloads,References=references,BackgroundState=background,PersistenceState=persist,LastSaveUtcMs=saved==0?(long?)null:saved,FailedOperations=Interlocked.Read(ref failures)+Interlocked.Read(ref mailbox.IoFailures)+Interlocked.Read(ref mailbox.InvalidCommands),Health=CaptureHealth(),Compatibility=compatibility??(compatibility=CaptureCompatibility()),Logs=lines};
            snapshot.Seasons=CaptureSeasons();snapshot.Farming=CaptureFarming(world);snapshot.Climate=CaptureClimate(world);snapshot.Moon=CaptureMoon(world);snapshot.Water=CaptureWater(world);snapshot.Weather=CaptureWeather(world);
            mailbox.Publish(snapshot);
        }
        // The mods have decided before the world starts; the decision does not change afterwards.
        private InfiniteWorld.Admin.Core.Compatibility compatibility;
        private static InfiniteWorld.Admin.Core.Compatibility CaptureCompatibility()
        {
            var d=RuntimeGuard.Decision;return new InfiniteWorld.Admin.Core.Compatibility{Status=d.Status.ToString(),Tested=d.Status==CompatibilityStatus.Verified,WorldAllowed=d.WorldAllowed,Approved=d.Approved,Reason=d.Reason,GameVersion=d.Game.Version.ToString(),Reference=d.Reference,Unity=d.Game.Unity,AdapterVersion=GameCapabilities.AdapterVersion,Protocol=CompatibilityIdentity.CurrentProtocolVersion,Contract=WorldContract.Current,Build=BuildIdentity.Id,
                Components=d.Capabilities.Select(c=>new CompatibilityComponent{Name=c.Capability.ToString(),Critical=c.Critical,Enabled=c.Enabled,State=c.State.ToString(),Reason=c.Reason==null||c.Reason.Length<=300?c.Reason:c.Reason.Substring(0,300)}).ToArray()};
        }
        private static SeasonStatus CaptureSeasons()
        {var c=Seasons.Server;if(c==null)return null;var r=c.Record;return new SeasonStatus{State=c.State.ToString(),Enabled=c.Active,CycleDays=r.CycleDays,Season=r.Season.ToString(),Progress=r.Progress,SeasonProgress=r.SeasonProgress,DayOfCycle=r.DayOfCycle,Revision=r.Revision,Problem=c.Problem};}
        private FarmCause[] farmCauses;private DateTime nextFarmCauses;private static readonly string[] farmBiomes={"Kiefernwald","Wüste","Schnee","Ödland","Verbrannter Wald"};
        private FarmStatus CaptureFarming(World world)
        {
            var f=Seasons.Farm;if(f==null||world==null)return null;var r=f.Rules;var s=new FarmStatus{Connected=Seasons.ConnectFarm!=null,Enabled=r.Enabled,Active=f.Active,ForestOnly=r.ForestOnly,WinterRest=r.WinterRest,FrostDamage=r.FrostDamage,Speed=r.Speed,Revision=r.Revision,Problem=f.Problem,Plants=f.Plants,RoomCount=f.Rooms.Count,Causes=new FarmCause[0],Biomes=new FarmBiome[0],Rooms=new FarmRoom[0]};
            if(!f.Active)return s;var season=Seasons.Server.Record;ulong time=world.worldTime;
            // Counting all plants is cheap, but not needed with every snapshot.
            if(farmCauses==null||DateTime.UtcNow>=nextFarmCauses){nextFarmCauses=DateTime.UtcNow.AddSeconds(15);farmCauses=f.Ledger.GroupBy(p=>p.Last.Cause).OrderByDescending(g=>g.Count()).Select(g=>new FarmCause{Text=FarmText.Reason(g.Key),Count=g.Count()}).ToArray();}s.Causes=farmCauses;
            s.Biomes=Enumerable.Range(0,farmBiomes.Length).Select(i=>{double growth;var cause=FarmClimate.DayMean(season,r,PlantKind.Crop,(SeasonBiome)i,60,time,out growth);return new FarmBiome{Name=farmBiomes[i],Temperature=Math.Round(FarmClimate.Outside(season,(SeasonBiome)i,60,time),1),Growth=Math.Round(growth,3),Reason=FarmText.Reason(cause)};}).ToArray();
            s.Rooms=f.Rooms.Take(40).Select(g=>{var a=new FarmAnswer{Room=g.Room.State,Cells=g.Room.Cells,Openings=g.Room.Openings,Opening=g.Room.Opening};var at=g.Room.Seed;double outside=FarmClimate.Outside(season,g.Biome,at.Y,time);return new FarmRoom{X=at.X,Y=at.Y,Z=at.Z,Usable=g.Room.Usable,Text=FarmText.Room(a),Devices=FarmText.Devices(g.Power),Cells=g.Room.Cells,Outside=Math.Round(outside,1),Inside=Math.Round(g.Room.Usable?g.Temperature:outside,1)};}).ToArray();return s;
        }
        private static WeatherStatus CaptureWeather(World world)
        {
            var w=Seasons.Weather;if(w==null||world==null)return null;var r=w.Record;ulong now=world.worldTime;Func<ExtremeEvent,WeatherSpan> span=e=>new WeatherSpan{Id=e.Kind.ToString(),Name=WeatherText.Name((int)e.Kind),Biomes=e.Biomes,Begin=(long)e.Begin,End=(long)e.End,Strength=Math.Round(e.Strength(now),2),Admin=e.ByAdmin,Cut=e.Cut};
            return new WeatherStatus{Active=w.Active,Now=(long)now,Revision=r.Revision,Problem=w.Problem,Running=r.Running.Select(span).ToArray(),Past=r.Past.Reverse().Take(30).Select(span).ToArray(),Events=ExtremeType.Kinds.Select(k=>{var t=ExtremeType.Of(k);var u=r.Rules[(int)k];return new WeatherEventRow{Id=k.ToString(),Name=WeatherText.Name((int)k),Effect=t.Effect,Wide=t.Wide,StormPossible=t.CanStorm,Next=(long)r.Next[(int)k],Waiting=w.Active?w.Waiting(k):null,Enabled=u.Enabled,Every=u.Every,Shortest=u.Shortest,Longest=u.Longest,Pause=u.Pause,Intensity=u.Intensity,Seasons=u.Seasons,Biomes=u.Biomes,Temperature=u.Temperature,Rain=u.Rain,Fog=u.Fog,Wind=u.Wind,Storm=u.Storm};}).ToArray()};
        }
        private static MoonStatus CaptureMoon(World world)
        {
            var p=Moon.Plan;if(p==null||world==null||world.aiDirector==null)return null;var c=world.aiDirector.BloodMoonComponent;if(c==null)return null;var r=p.Record;var u=r.Rules;
            return new MoonStatus{Mode=u.Mode.ToString(),Interval=u.Interval,Minimum=u.Minimum,Maximum=u.Maximum,Break=u.Break,Revision=r.Revision,Managed=p.Managed,Waiting=r.Waiting,Active=c.isBloodMoon,Day=Moon.Day(world),Hour=GameUtils.WorldTimeToHours(world.worldTime),Next=r.Waiting?0:p.Managed?r.Next:c.bmDay,Held=r.Held,Warning=World.BloodMoonWarningHour,Dusk=c.duskHour,Dawn=c.dawnHour,Enemies=AIDirectorBloodMoonComponent.BloodMoonEnemyCount,Explanation=u.Explanation,Forecast=p.Managed?MoonPlan.Example(r,12):new int[0],Problem=p.Problem};
        }
        private static WaterSpecies[] waterSpecies;
        private static WaterStatus CaptureWater(World world)
        {
            var f=Seasons.Farm;if(f==null||world==null||Seasons.ConnectFarm==null)return null;var r=f.Rules;var w=f.Water;Func<double,double> round=v=>Math.Round(v,2);Func<double,string> plain=v=>v.ToString("0",System.Globalization.CultureInfo.InvariantCulture);
            if(waterSpecies==null)waterSpecies=PlantProfile.Species.Select(p=>{double low,high;FarmClimate.Good(p,out low,out high);var best=GrowthFormula.Best(p);return new WaterSpecies{Name=FarmText.Species(p.Name),Biomes=string.Join(", ",p.Biomes.Select(b=>farmBiomes[(int)b])),Range=plain(low)+" bis "+plain(high)+" °C",Best=plain(best[0])+" bis "+plain(best[1])+" °C",Frost=p.Frost.Critical,Water=p.Water};}).ToArray();
            var s=new WaterStatus{Enabled=r.Water,Active=f.WaterActive&&w.Running,Drought=r.Drought,Use=r.Use,Rain=r.Rain,Revision=r.Revision,Problem=w.Problem,NetworkCount=w.Networks.Count,Sprinklers=w.KnownSprinklers,Soils=w.Soils.Count,Species=waterSpecies,Biomes=new WaterBiome[0],Circuits=new ClimateCircuit[0]};if(!s.Active)return s;ulong now=world.worldTime;
            s.Biomes=farmBiomes.Select((n,i)=>{var b=(SeasonBiome)i;var spells=w.Rain.Spells(b);var last=spells.Count>0?spells[spells.Count-1]:null;return new WaterBiome{Name=n,Raining=w.Rain.Raining(b),Days=round(w.Rain.Days(b,now)),Factor=w.Rain.Factor(b,now),Amount=last==null?0:round(last.Amount),Hours=last==null?0:round(last.Hours)};}).ToArray();
            foreach(var n in w.Networks){s.Litres+=n.Litres;s.Capacity+=n.Capacity;}s.Litres=round(s.Litres);s.Circuits=w.Networks.Where(n=>n.Sprinklers.Count+n.Tanks.Count+n.Collectors.Count>0).Take(40).Select(n=>{var a=Irrigation.Describe(n);return new ClimateCircuit{X=n.Seed.X,Y=n.Seed.Y,Z=n.Seed.Z,Working=n.Fault==NetFault.None,Text=ClimateText.Water(a)};}).ToArray();return s;
        }
        private static ClimateStatus CaptureClimate(World world)
        {
            var f=Seasons.Farm;if(f==null||world==null)return null;var c=f.Surroundings;var r=c.Rules;var s=new ClimateStatus{Connected=Seasons.ConnectFarm!=null&&!c.Faulted,Active=c.LightActive||c.NetworksActive||c.SurvivalActive,Light=r.Light,Networks=r.Networks,Survival=r.Survival,Revision=r.Revision,Problem=c.Problem,Lamps=c.KnownLamps,NetworkCount=c.Networks.Count,Circuits=new ClimateCircuit[0],Bodies=new ClimateBody[0]};
            if(c.NetworksActive)s.Circuits=c.Networks.Take(40).Select(n=>{var a=c.Network(n.Seed.X,n.Seed.Y,n.Seed.Z);return new ClimateCircuit{X=n.Seed.X,Y=n.Seed.Y,Z=n.Seed.Z,Working=n.Working,Text=a.HasValue?ClimateText.Network(a.Value):""};}).ToArray();
            if(c.SurvivalActive){var bodies=new List<ClimateBody>();foreach(var client in ConnectionManager.Instance.Clients.List.Take(64)){Body b;if(client==null||client.InternalId==null||!c.Bodies.TryGetValue(client.InternalId.CombinedString,out b))continue;bodies.Add(new ClimateBody{Name=client.playerName??"",State=ClimateText.Name(b.Core).Replace("Du erfrierst","erfriert").Replace("Dir ist ",""),Felt=Math.Round(b.Felt,1),Wet=Math.Round(b.Wet,2),Cold=Math.Round(b.Cold,2),Heat=Math.Round(b.Heat,2)});}s.Bodies=bodies.ToArray();}return s;
        }
        private static Health CaptureHealth()
        {var h=ServerHealth.Current.Inspect();return new Health{State=h.State.ToString(),Reason=h.Reason,WritesAllowed=h.WritesAllowed,RestartRequired=h.RestartRequired,HeartbeatAgeMs=h.HeartbeatAgeMs,Recoverable=h.Recoverable,Isolated=h.Isolated,Critical=h.CriticalFaults,PersistenceErrors=h.PersistenceErrors,CacheErrors=h.CacheErrors,RetryPending=h.RetryPending,Quarantined=h.Quarantined,GivenUp=h.GivenUp,JobsFinished=h.JobsFinished,JobsFailed=h.JobsFailed,JobAverageMs=h.AverageJobMs,JobMaximumMs=h.MaximumJobMs,Gauges=h.Gauges.Select(g=>new Gauge{Name=g.Key,Value=g.Value}).ToArray()};}
        private Player[] CapturePlayers(World world)
        {
            var rows=new List<Player>();var tools=GameManager.Instance.adminTools;
            if(ConnectionManager.Instance==null)return rows.ToArray();
            foreach(var client in ConnectionManager.Instance.Clients.list)
            {
                var row=new Player{Name=client.playerName,PlatformId=client.PlatformId==null?null:client.PlatformId.CombinedString,CrossplatformId=client.CrossplatformId==null?null:client.CrossplatformId.CombinedString,EntityId=client.entityId,ClientNumber=client.ClientNumber,Connected=client.loginDone && !client.disconnecting,ConnectionState=client.disconnecting?"disconnecting":client.loginDone?"authenticated":"connecting",Ping=client.loginDone?(int?)client.ping:null};
                long joined;if(joins.TryGetValue(client.ClientNumber,out joined))row.JoinedUtcMs=joined;
                if(tools!=null){row.PermissionLevel=tools.Users.GetUserPermissionLevel(client);row.IsAdmin=row.PermissionLevel<1000;}
                var entity=world==null?null:world.GetEntity(client.entityId) as EntityPlayer;
                if(entity!=null)
                {
                    var pos=entity.GetBlockPosition();var precise=entity.GetPosition();row.X=precise.x.ToString("R",CultureInfo.InvariantCulture);row.Y=precise.y.ToString("R",CultureInfo.InvariantCulture);row.Z=precise.z.ToString("R",CultureInfo.InvariantCulture);row.GlobalX=pos.x.ToString(CultureInfo.InvariantCulture);row.GlobalZ=pos.z.ToString(CultureInfo.InvariantCulture);
                    row.RegionX=CoordinateConverter.FloorDivide(pos.x,regionSize).ToString(CultureInfo.InvariantCulture);row.RegionZ=CoordinateConverter.FloorDivide(pos.z,regionSize).ToString(CultureInfo.InvariantCulture);row.ChunkX=CoordinateConverter.FloorDivide(pos.x,chunkSize).ToString(CultureInfo.InvariantCulture);row.ChunkZ=CoordinateConverter.FloorDivide(pos.z,chunkSize).ToString(CultureInfo.InvariantCulture);
                }
                rows.Add(row);
            }
            return rows.ToArray();
        }
        private Administrator[] CaptureAdmins()
        {
            var tools=GameManager.Instance.adminTools;if(tools==null)return new Administrator[0];
            lock(tools)return tools.Users.GetUsers().Values.Select(p=>new Administrator{Name=p.Name,PlatformId=p.UserIdentifier.CombinedString,DirectLevel=p.PermissionLevel}).Take(2048).ToArray();
        }
        private void CaptureWorld(ServerWorldSession session,NativeWorldObserver observer)
        {
            var rows=new List<AdminRegion>();pendingLoads=null;pendingUnloads=null;references=null;
            if(session!=null && session.Manager!=null)
            {
                var interests=session.NativeRegions==null?new RegionInterest[0]:session.NativeRegions.InspectInterests();
                int loads=0,unloads=0,refs=0;
                foreach(var p in session.Manager.Inspect())
                {
                    var interest=Array.Find(interests,i=>i.Coordinate.Equals(p.Coordinate));
                    rows.Add(new AdminRegion{X=p.Coordinate.X.ToString(CultureInfo.InvariantCulture),Z=p.Coordinate.Z.ToString(CultureInfo.InvariantCulture),State=p.State.ToString(),References=p.References,Generated=p.Generated,Prepared=p.Prepared,Saved=p.Saved,Unloading=p.Unloading,NativeChunks=interest==null?0:interest.Chunks,Players=interest==null?0:interest.Players,DataKind=definition==null?"logical-fixture":"coherent-terrain-plan (not native blocks)"});
                    if(!p.Prepared)loads++;if(p.Unloading)unloads++;refs+=p.References;
                }
                pendingLoads=loads;pendingUnloads=unloads;references=refs;background=session.NativeRegions==null?"starting":session.NativeRegions.BackgroundState;
            }
            if(session==null)background="stopped";
            regions=rows.ToArray();
            var snapshot=observer==null?null:observer.LastSnapshot;
            if(snapshot!=null)
            {
                nativeCount=snapshot.Chunks.Count;added=observer.LastAdded;removed=observer.LastRemoved;chunksUtc=(long)(observer.LastCaptureUtc-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalMilliseconds;
                chunks=snapshot.Chunks.Take(4096).Select(c=>new ChunkPoint{X=c.X.ToString(CultureInfo.InvariantCulture),Z=c.Z.ToString(CultureInfo.InvariantCulture)}).ToArray();truncated=nativeCount>chunks.Length;
            }
        }
        private CommandResult Execute(Command command)
        {
            if(!nativeReady || GameManager.Instance.World==null)throw new InvalidOperationException("Native world is not ready.");
            if(command.Action=="recover_quarantine"){var before=ServerHealth.Current.Inspect();ServerHealth.Current.RecoverQuarantined();GameLog.Info("ADMIN_ACTION actor=admin action=recover_quarantine released="+(before.Quarantined+before.GivenUp));return new CommandResult{Success=true,Status="requested",Message="Quarantined work may be tried again. A critical state is not cleared by this."};}
            if(command.Action=="farm_configure")return new CommandResult{Success=true,Status="applied",Message=SeasonServer.Configure(new FarmRules(command.FarmEnabled.Value,command.FarmForestOnly.Value,command.FarmWinterRest.Value,command.FarmFrostDamage.Value,command.FarmSpeed.Value),command.FarmRevision)};
            if(command.Action=="water_configure")return new CommandResult{Success=true,Status="applied",Message=SeasonServer.ConfigureWater(command.WaterEnabled.Value,command.WaterDrought.Value,command.WaterUse.Value,command.WaterRain.Value,command.WaterRevision)};
            if(command.Action=="weather_configure"||command.Action=="weather_start"||command.Action=="weather_end")
            {
                var c=command;var kind=(ExtremeKind)Enum.Parse(typeof(ExtremeKind),c.WeatherEvent);string text=c.Action=="weather_start"?WeatherServer.Begin(kind,0,c.WeatherHours.Value):c.Action=="weather_end"?WeatherServer.End(kind):WeatherServer.Configure(kind,new ExtremeRule(c.WeatherEnabled.Value,c.WeatherEvery.Value,c.WeatherShortest.Value,c.WeatherLongest.Value,c.WeatherPause.Value,c.WeatherIntensity.Value,c.WeatherSeasons.Value,c.WeatherBiomes.Value,c.WeatherTemperature.Value,c.WeatherRain.Value,c.WeatherFog.Value,c.WeatherWind.Value,c.WeatherStorm.Value),c.WeatherRevision);return new CommandResult{Success=true,Status="applied",Message=text};
            }
            if(command.Action=="moon_configure")return new CommandResult{Success=true,Status="applied",Message=MoonServer.Configure(new MoonRules((MoonMode)Enum.Parse(typeof(MoonMode),command.MoonMode),command.MoonInterval.Value,command.MoonMinimum.Value,command.MoonMaximum.Value,command.MoonBreak.Value),command.MoonRevision)};
            if(command.Action=="climate_configure")return new CommandResult{Success=true,Status="applied",Message=SeasonServer.ConfigureClimate(new ClimateRules(command.ClimateLight.Value,command.ClimateNetworks.Value,command.ClimateSurvival.Value),command.ClimateRevision)};
            if(command.Action.StartsWith("season_",StringComparison.Ordinal))return new CommandResult{Success=true,Status="applied",Message=SeasonServer.Execute(command.Action,command.SeasonsEnabled,command.SeasonDays,command.SeasonRevision)};
            var tools=GameManager.Instance.adminTools;if(tools==null)throw new InvalidOperationException("Native administration is not ready.");
            PlatformUserIdentifierAbs id;if(!PlatformUserIdentifierAbs.TryFromCombinedString(command.Target,out id) || id==null || id.CombinedString!=command.Target)throw new ArgumentException("Unsupported canonical platform ID.");
            var client=ConnectionManager.Instance.Clients.ForUserId(id);
            if(command.EntityId.HasValue && (client==null || client.entityId!=command.EntityId))throw new InvalidOperationException("Player disconnected or entity identity changed; refresh before retrying.");
            if(command.Action=="kick")
            {
                if(client==null || client.disconnecting)throw new InvalidOperationException("Player is offline.");
                GameUtils.KickPlayerForClientInfo(client,new GameUtils.KickPlayerData(GameUtils.EKickReason.ManualKick,0,default(DateTime),"IWE Dashboard administration"));
                GameLog.Info("ADMIN_ACTION actor=admin action=kick target="+command.Target+" outcome=requested");
                return new CommandResult{Success=true,Status="requested",Message="Native kick requested; verify disconnect in the player list."};
            }
            int desired=command.PermissionLevel.Value;
            lock(tools)
            {
                var ids=new List<PlatformUserIdentifierAbs>{id};
                if(client!=null && client.CrossplatformId!=null && !client.CrossplatformId.Equals(id))ids.Add(client.CrossplatformId);
                if(client!=null && client.PlatformId!=null && !ids.Any(i=>i.Equals(client.PlatformId)))ids.Add(client.PlatformId);
                bool removesLast=desired>0 && tools.Users.GetUsers().Values.Any(p=>ids.Any(i=>i.Equals(p.UserIdentifier)) && p.PermissionLevel==0) && !tools.Users.GetUsers().Values.Any(p=>p.PermissionLevel==0 && !ids.Any(i=>i.Equals(p.UserIdentifier)));
                if(removesLast && !command.AcknowledgeLastAdmin)throw new InvalidOperationException("This removes the last known direct level-0 administrator. Confirm the recovery warning explicitly.");
                if(client!=null)
                    foreach(var group in client.groupMemberships)
                    {AdminUsers.GroupPermission permission;if(tools.Users.GetGroups().TryGetValue(group.Key,out permission) && (group.Value==2?permission.PermissionLevelMods:permission.PermissionLevelNormal)<desired)throw new InvalidOperationException("Inherited group permission is stronger than requested. Change the original group policy first.");}
                foreach(var user in ids)tools.Users.RemoveUser(user,false);
                if(desired<1000)tools.Users.AddUser(client==null?null:client.playerName,id,desired);else tools.Save();
                int? effective=client==null?(int?)null:tools.Users.GetUserPermissionLevel(client);
                var expectations=new List<PermissionExpectation>();
                foreach(var user in ids)
                {var doc=new XmlDocument();var element=doc.CreateElement("user");user.ToXml(element,"");expectations.Add(new PermissionExpectation{Platform=element.GetAttribute("platform"),UserId=element.GetAttribute("userid"),Level=user.Equals(id) && desired<1000?(int?)desired:null});}
                bool persisted=SavedPermissionVerifier.Check(tools.GetFullPath(),expectations);
                bool verified=persisted && (!effective.HasValue || effective.Value==desired);
                if(!verified)Interlocked.Increment(ref failures);
                GameLog.Info("ADMIN_ACTION actor=admin action=set_permission target="+command.Target+" desired="+desired+" persisted="+persisted+" effective="+(effective.HasValue?effective.ToString():"offline-unknown"));
                return new CommandResult{Success=verified,Status=verified?(client==null?"direct_entry_verified":"effective_verified"):"verification_failed",Message=!verified?"Native memory or saved XML did not confirm the requested permission; inspect native administration.":client==null?"Direct native entry and saved XML verified. Effective crossplatform/group rights require an online check.":"Native effective permission and saved XML verified.",EffectiveLevel=effective,DirectLevel=desired<1000?(int?)desired:null,Persisted=persisted};
            }
        }
        public void Dispose(){if(disposed)return;disposed=true;GameLog.Diagnostic-=Record;if(mailbox!=null)mailbox.Dispose();process.Dispose();}
    }
}
