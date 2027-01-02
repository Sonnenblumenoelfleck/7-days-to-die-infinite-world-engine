using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Collections.Generic;

namespace InfiniteWorld.Admin.Core
{
    public static class AdminJson
    {
        public static byte[] Encode<T>(T value){using(var stream=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(stream,value);return stream.ToArray();}}
        public static T Decode<T>(byte[] bytes){using(var stream=new MemoryStream(bytes))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);}
    }
    public static class AdminSecurity
    {
        public const int MaxFileBytes=2097152;
        public static long NowMs{get{return (long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalMilliseconds;}}
        [DllImport("libc",SetLastError=true)] private static extern int chmod(string path,uint mode);
        public static void Private(string path,bool directory)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Admin paths must not be symbolic links.");
            if(Environment.OSVersion.Platform!=PlatformID.Unix || chmod(path,directory?448u:384u)!=0)throw new IOException("Cannot enforce private Unix permissions for admin bridge.");
        }
        public static byte[] Key(string root)
        {
            Directory.CreateDirectory(root);Private(root,true);var path=Path.Combine(root,"shared.key");
            if(!File.Exists(path))
            {
                var bytes=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Private(path,false);var encoded=Encoding.ASCII.GetBytes(Hex(bytes));file.Write(encoded,0,encoded.Length);}
            }
            Private(path,false);string key=File.ReadAllText(path).Trim();if(!Regex.IsMatch(key,"^[0-9a-f]{64}$"))throw new InvalidDataException("Invalid admin bridge key.");
            var result=new byte[32];for(int i=0;i<32;i++)result[i]=Convert.ToByte(key.Substring(2*i,2),16);return result;
        }
        public static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();}
        public static byte[] Sign<T>(T value,byte[] key)
        {
            var body=AdminJson.Encode(value);string mac;using(var h=new HMACSHA256(key))mac=Hex(h.ComputeHash(body));
            return AdminJson.Encode(new Envelope{Body=Convert.ToBase64String(body),Mac=mac});
        }
        public static T Verify<T>(byte[] envelope,byte[] key)
        {
            if(envelope.Length>MaxFileBytes)throw new InvalidDataException("Admin envelope too large.");
            var e=AdminJson.Decode<Envelope>(envelope);
            if(e==null || e.Body==null || e.Mac==null || !Regex.IsMatch(e.Mac,"^[0-9a-f]{64}$"))throw new InvalidDataException("Invalid admin envelope.");
            var body=Convert.FromBase64String(e.Body);string expected;using(var h=new HMACSHA256(key))expected=Hex(h.ComputeHash(body));
            int diff=0;for(int i=0;i<64;i++)diff|=expected[i]^e.Mac[i];if(diff!=0)throw new UnauthorizedAccessException("Invalid admin signature.");
            return AdminJson.Decode<T>(body);
        }
        public static void AtomicWrite(string path,byte[] bytes)
        {
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){Private(temporary,false);file.Write(bytes,0,bytes.Length);file.Flush();}
                // POSIX rename atomically replaces an existing published snapshot on Linux.
                if(rename(temporary,path)!=0)throw new IOException("Atomic admin publication failed.");
            }
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
        [DllImport("libc",SetLastError=true)] private static extern int rename(string oldPath,string newPath);
        public static byte[] ReadBounded(string path)
        {if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 || new FileInfo(path).Length>MaxFileBytes)throw new InvalidDataException("Unsafe admin file.");return File.ReadAllBytes(path);}
    }
    public static class AdminPolicy
    {
        private static readonly string[] WeatherEvents={"ColdSnap","Heatwave","Drought","HeavyRain","Blizzard","Thunderstorm","DenseFog","DustStorm","ToxicStorm"};
        public static void Validate(Command c,string instance,long now)
        {
            if(c==null || !Regex.IsMatch(c.Id??"","^[0-9a-f]{32}$") || c.Instance!=instance || c.IssuedUtcMs>now+2000 || c.IssuedUtcMs<now-30000 || c.ExpiresUtcMs<now || c.ExpiresUtcMs>c.IssuedUtcMs+30000)throw new UnauthorizedAccessException("Invalid, expired or stale-instance command.");
            if(c.Actor!="admin" || !c.Confirmed)throw new UnauthorizedAccessException("Authenticated confirmed administrator action required.");
            if(!Regex.IsMatch(c.Target??"","^[A-Za-z][A-Za-z0-9]{0,15}_[A-Za-z0-9:.-]{1,96}$"))throw new ArgumentException("Invalid platform identifier.");
            if(c.EntityId.HasValue && c.EntityId.Value<0)throw new ArgumentException("Invalid entity ID.");
            if(c.Action=="set_permission")
            {if(!c.PermissionLevel.HasValue || c.PermissionLevel<0 || c.PermissionLevel>1000)throw new ArgumentException("Permission level must be 0..1000.");}
            else if(c.Action=="kick"){if(!c.EntityId.HasValue)throw new ArgumentException("Kick requires an online entity ID.");}
            else if(c.Action=="season_configure"||c.Action=="season_reset"||c.Action=="season_resync")
            {if(c.Target!="IWE_seasons"||!c.SeasonRevision.HasValue||c.SeasonRevision<0||c.Action=="season_configure"&&(!c.SeasonsEnabled.HasValue||!c.SeasonDays.HasValue||c.SeasonDays<4||c.SeasonDays>1000))throw new ArgumentException("Invalid season settings.");}
            else if(c.Action=="farm_configure")
            {if(c.Target!="IWE_farming"||!c.FarmEnabled.HasValue||!c.FarmForestOnly.HasValue||!c.FarmWinterRest.HasValue||!c.FarmFrostDamage.HasValue||!c.FarmSpeed.HasValue||c.FarmSpeed<25||c.FarmSpeed>400||!c.FarmRevision.HasValue||c.FarmRevision<0)throw new ArgumentException("Invalid farming settings.");}
            else if(c.Action=="climate_configure")
            {if(c.Target!="IWE_climate"||!c.ClimateLight.HasValue||!c.ClimateNetworks.HasValue||!c.ClimateSurvival.HasValue||!c.ClimateRevision.HasValue||c.ClimateRevision<0)throw new ArgumentException("Invalid climate settings.");}
            else if(c.Action=="water_configure")
            {if(c.Target!="IWE_water"||!c.WaterEnabled.HasValue||!c.WaterDrought.HasValue||!c.WaterUse.HasValue||c.WaterUse<10||c.WaterUse>500||!c.WaterRain.HasValue||!(c.WaterRain>=.1&&c.WaterRain<=50)||!c.WaterRevision.HasValue||c.WaterRevision<0)throw new ArgumentException("Invalid irrigation settings.");}
            else if(c.Action=="weather_configure"||c.Action=="weather_start"||c.Action=="weather_end")
            {
                if(c.Target!="IWE_weather"||System.Array.IndexOf(WeatherEvents,c.WeatherEvent)<0)throw new ArgumentException("Invalid weather event.");
                if(c.Action=="weather_configure"&&(!c.WeatherEnabled.HasValue||!c.WeatherEvery.HasValue||c.WeatherEvery<1||c.WeatherEvery>1000||!c.WeatherShortest.HasValue||c.WeatherShortest<1||c.WeatherShortest>720||!c.WeatherLongest.HasValue||c.WeatherLongest<1||c.WeatherLongest>720||!c.WeatherPause.HasValue||c.WeatherPause<1||c.WeatherPause>24000||!c.WeatherIntensity.HasValue||c.WeatherIntensity<25||c.WeatherIntensity>150||!c.WeatherSeasons.HasValue||c.WeatherSeasons<1||c.WeatherSeasons>15||!c.WeatherBiomes.HasValue||c.WeatherBiomes<1||c.WeatherBiomes>31||!c.WeatherTemperature.HasValue||c.WeatherTemperature<-25||c.WeatherTemperature>25||!c.WeatherRain.HasValue||c.WeatherRain<-1||c.WeatherRain>100||!c.WeatherFog.HasValue||c.WeatherFog<-1||c.WeatherFog>60||!c.WeatherWind.HasValue||c.WeatherWind<-1||c.WeatherWind>100||!c.WeatherStorm.HasValue||c.WeatherShortest>c.WeatherLongest||!c.WeatherRevision.HasValue||c.WeatherRevision<0))throw new ArgumentException("Invalid weather settings.");
                if(c.Action=="weather_start"&&(!c.WeatherHours.HasValue||c.WeatherHours<0||c.WeatherHours>720))throw new ArgumentException("Invalid length of the weather event.");
            }
            else if(c.Action=="moon_configure")
            {if(c.Target!="IWE_moon"||c.MoonMode!="Game"&&c.MoonMode!="Off"&&c.MoonMode!="Fixed"&&c.MoonMode!="Random"||!c.MoonInterval.HasValue||c.MoonInterval<1||c.MoonInterval>10000||!c.MoonMinimum.HasValue||c.MoonMinimum<1||!c.MoonMaximum.HasValue||c.MoonMaximum>10000||c.MoonMinimum>c.MoonMaximum||!c.MoonBreak.HasValue||c.MoonBreak<0||c.MoonBreak+1>c.MoonMaximum||!c.MoonRevision.HasValue||c.MoonRevision<0)throw new ArgumentException("Invalid blood moon settings.");}
            else if(c.Action!="recover_quarantine")throw new ArgumentException("Unsupported administrator action.");
        }
    }
    public sealed class PermissionExpectation
    {public string Platform,UserId;public int? Level;}
    public static class SavedPermissionVerifier
    {
        public static bool Check(string path,IEnumerable<PermissionExpectation> expectations)
        {
            var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2097152};var document=new XmlDocument{XmlResolver=null};
            using(var reader=XmlReader.Create(path,settings))document.Load(reader);
            foreach(var expected in expectations)
            {
                int count=0;int? level=null;
                foreach(XmlNode node in document.GetElementsByTagName("user"))
                {
                    var element=node as XmlElement;if(element==null || element.ParentNode.Name!="users")continue;
                    if(element.GetAttribute("platform")==expected.Platform && element.GetAttribute("userid")==expected.UserId){count++;int parsed;if(!int.TryParse(element.GetAttribute("permission_level"),out parsed))return false;level=parsed;}
                }
                if(expected.Level.HasValue?(count!=1 || level!=expected.Level):(count!=0))return false;
            }
            return true;
        }
    }
}
