using System.Runtime.Serialization;
namespace InfiniteWorld.Admin.Core
{
    [DataContract] public sealed class Snapshot
    {
        [DataMember(Name="regionSize")] public int RegionSize;
        [DataMember(Name="chunkSize")] public int ChunkSize;
        [DataMember(Name="schema")] public int Schema;
        [DataMember(Name="instance")] public string Instance;
        [DataMember(Name="utcMs")] public long UtcMs;
        [DataMember(Name="online")] public bool Online;
        [DataMember(Name="phase")] public string Phase;
        [DataMember(Name="pid")] public int Pid;
        [DataMember(Name="serverName")] public string ServerName;
        [DataMember(Name="world")] public string World;
        [DataMember(Name="worldType")] public string WorldType;
        [DataMember(Name="worldId")] public string WorldId;
        [DataMember(Name="terrainSeed")] public string TerrainSeed;
        [DataMember(Name="generatorAlgorithm")] public string GeneratorAlgorithm;
        [DataMember(Name="generatorProfile")] public string GeneratorProfile;
        [DataMember(Name="worldFormatVersion")] public int? WorldFormatVersion;
        [DataMember(Name="bootstrapSize")] public int? BootstrapSize;
        [DataMember(Name="bootstrapCreationPercent")] public int? BootstrapCreationPercent;
        [DataMember(Name="bootstrapStatus")] public string BootstrapStatus;
        [DataMember(Name="bootstrapCreationMs")] public double? BootstrapCreationMs;

        [DataMember(Name="seed")] public string Seed;
        [DataMember(Name="gameVersion")] public string GameVersion;
        [DataMember(Name="iweVersion")] public string IweVersion;
        [DataMember(Name="uptimeSeconds")] public double? UptimeSeconds;
        [DataMember(Name="cpuPercent")] public double? CpuPercent;
        [DataMember(Name="ramBytes")] public long? RamBytes;
        [DataMember(Name="managedBytes")] public long? ManagedBytes;
        [DataMember(Name="gcCollections")] public int[] GcCollections;
        [DataMember(Name="tickRate")] public double? TickRate;
        [DataMember(Name="maxPlayers")] public int MaxPlayers;
        [DataMember(Name="players")] public Player[] Players;
        [DataMember(Name="admins")] public Administrator[] Admins;
        [DataMember(Name="regions")] public Region[] Regions;
        [DataMember(Name="chunks")] public ChunkPoint[] Chunks;
        [DataMember(Name="nativeChunks")] public int? NativeChunks;
        [DataMember(Name="observedAdded")] public int? ObservedAdded;
        [DataMember(Name="observedRemoved")] public int? ObservedRemoved;
        [DataMember(Name="chunksUtcMs")] public long? ChunksUtcMs;
        [DataMember(Name="chunkMapTruncated")] public bool ChunkMapTruncated;
        [DataMember(Name="pendingLoads")] public int? PendingLoads;
        [DataMember(Name="pendingUnloads")] public int? PendingUnloads;
        [DataMember(Name="references")] public int? References;
        [DataMember(Name="backgroundState")] public string BackgroundState;
        [DataMember(Name="persistenceState")] public string PersistenceState;
        [DataMember(Name="lastSaveUtcMs")] public long? LastSaveUtcMs;
        [DataMember(Name="failedOperations")] public long FailedOperations;
        [DataMember(Name="health",EmitDefaultValue=false)] public Health Health;
        [DataMember(Name="compatibility",EmitDefaultValue=false)] public Compatibility Compatibility;
        [DataMember(Name="seasons",EmitDefaultValue=false)] public SeasonStatus Seasons;
        [DataMember(Name="farming",EmitDefaultValue=false)] public FarmStatus Farming;
        [DataMember(Name="climate",EmitDefaultValue=false)] public ClimateStatus Climate;
        [DataMember(Name="moon",EmitDefaultValue=false)] public MoonStatus Moon;
        [DataMember(Name="weather",EmitDefaultValue=false)] public WeatherStatus Weather;
        [DataMember(Name="water",EmitDefaultValue=false)] public WaterStatus Water;
        [DataMember(Name="logs")] public LogEntry[] Logs;
    }
    /// <summary>Rain, moisture and irrigation. The revision is that of the farming rules, of which the switches are a part.</summary>
    [DataContract] public sealed class WaterStatus
    {
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="active")] public bool Active;
        [DataMember(Name="drought")] public bool Drought;
        /// <summary>Water use of plants in percent, and millimetres that one rain must bring to count.</summary>
        [DataMember(Name="use")] public int Use;
        [DataMember(Name="rain")] public double Rain;
        [DataMember(Name="revision")] public long Revision;
        [DataMember(Name="problem")] public string Problem;
        [DataMember(Name="networkCount")] public int NetworkCount;
        [DataMember(Name="sprinklers")] public int Sprinklers;
        [DataMember(Name="soils")] public int Soils;
        [DataMember(Name="litres")] public double Litres;
        [DataMember(Name="capacity")] public double Capacity;
        [DataMember(Name="biomes")] public WaterBiome[] Biomes;
        [DataMember(Name="circuits")] public ClimateCircuit[] Circuits;
        [DataMember(Name="species")] public WaterSpecies[] Species;
    }
    [DataContract] public sealed class WaterBiome
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="raining")] public bool Raining;
        [DataMember(Name="days")] public double Days;
        [DataMember(Name="factor")] public double Factor;
        /// <summary>Millimetres and hours of the last rain that is known.</summary>
        [DataMember(Name="amount")] public double Amount;
        [DataMember(Name="hours")] public double Hours;
    }
    [DataContract] public sealed class WaterSpecies
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="biomes")] public string Biomes;
        [DataMember(Name="range")] public string Range;
        [DataMember(Name="best")] public string Best;
        [DataMember(Name="frost")] public double Frost;
        [DataMember(Name="water")] public double Water;
    }
    /// <summary>Extreme weather: settings of every event, what runs, and what has been. Times are world time, 24000 for a day.</summary>
    [DataContract] public sealed class WeatherStatus
    {
        [DataMember(Name="active")] public bool Active;
        [DataMember(Name="now")] public long Now;
        [DataMember(Name="revision")] public long Revision;
        [DataMember(Name="problem")] public string Problem;
        [DataMember(Name="events")] public WeatherEventRow[] Events;
        [DataMember(Name="running")] public WeatherSpan[] Running;
        [DataMember(Name="past")] public WeatherSpan[] Past;
    }
    [DataContract] public sealed class WeatherEventRow
    {
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="effect")] public string Effect;
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="every")] public int Every;
        [DataMember(Name="shortest")] public int Shortest;
        [DataMember(Name="longest")] public int Longest;
        [DataMember(Name="pause")] public int Pause;
        [DataMember(Name="intensity")] public int Intensity;
        [DataMember(Name="seasons")] public int Seasons;
        [DataMember(Name="biomes")] public int Biomes;
        [DataMember(Name="temperature")] public int Temperature;
        [DataMember(Name="rain")] public int Rain;
        [DataMember(Name="fog")] public int Fog;
        [DataMember(Name="wind")] public int Wind;
        [DataMember(Name="storm")] public bool Storm;
        /// <summary>A storm of the game belongs to it. Wide: comes to all its biomes at once.</summary>
        [DataMember(Name="stormPossible")] public bool StormPossible;
        [DataMember(Name="wide")] public bool Wide;
        /// <summary>World time of the next one, 0 if none is planned, and what it waits for.</summary>
        [DataMember(Name="next")] public long Next;
        [DataMember(Name="waiting")] public string Waiting;
    }
    [DataContract] public sealed class WeatherSpan
    {
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="biomes")] public int Biomes;
        [DataMember(Name="begin")] public long Begin;
        [DataMember(Name="end")] public long End;
        [DataMember(Name="strength")] public double Strength;
        [DataMember(Name="admin")] public bool Admin;
        [DataMember(Name="cut")] public bool Cut;
    }
    /// <summary>Plan of the blood moon and what the game makes of it. Missing if the server does not have the module.</summary>
    [DataContract] public sealed class MoonStatus
    {
        [DataMember(Name="mode")] public string Mode;
        [DataMember(Name="interval")] public int Interval;
        [DataMember(Name="minimum")] public int Minimum;
        [DataMember(Name="maximum")] public int Maximum;
        [DataMember(Name="break")] public int Break;
        [DataMember(Name="revision")] public long Revision;
        /// <summary>False after damaged settings; the game then plans alone.</summary>
        [DataMember(Name="managed")] public bool Managed;
        /// <summary>New rules wait for the end of the blood moon that is taking place.</summary>
        [DataMember(Name="waiting")] public bool Waiting;
        [DataMember(Name="active")] public bool Active;
        [DataMember(Name="day")] public int Day;
        [DataMember(Name="hour")] public int Hour;
        /// <summary>0: none.</summary>
        [DataMember(Name="next")] public int Next;
        [DataMember(Name="held")] public int Held;
        /// <summary>Hour of the warning on the day itself, below 0 without one.</summary>
        [DataMember(Name="warning")] public int Warning;
        [DataMember(Name="dusk")] public int Dusk;
        [DataMember(Name="dawn")] public int Dawn;
        [DataMember(Name="enemies")] public int Enemies;
        [DataMember(Name="explanation")] public string Explanation;
        [DataMember(Name="forecast")] public int[] Forecast;
        [DataMember(Name="problem")] public string Problem;
    }
    /// <summary>Optional seasons as the server runs them. Missing if the server does not have the module.</summary>
    [DataContract] public sealed class SeasonStatus
    {
        [DataMember(Name="state")] public string State;
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="cycleDays")] public int CycleDays;
        [DataMember(Name="season")] public string Season;
        [DataMember(Name="progress")] public double Progress;
        [DataMember(Name="seasonProgress")] public double SeasonProgress;
        [DataMember(Name="dayOfCycle")] public int DayOfCycle;
        [DataMember(Name="revision")] public long Revision;
        [DataMember(Name="problem")] public string Problem;
    }
    /// <summary>Seasonal farming as the server runs it. Missing if the server does not have the module.</summary>
    [DataContract] public sealed class FarmStatus
    {
        /// <summary>False if this version of the game does not fit; the rules can then not act.</summary>
        [DataMember(Name="connected")] public bool Connected;
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="active")] public bool Active;
        [DataMember(Name="forestOnly")] public bool ForestOnly;
        [DataMember(Name="winterRest")] public bool WinterRest;
        [DataMember(Name="frostDamage")] public bool FrostDamage;
        [DataMember(Name="speed")] public int Speed;
        [DataMember(Name="revision")] public long Revision;
        [DataMember(Name="problem")] public string Problem;
        [DataMember(Name="plants")] public int Plants;
        [DataMember(Name="roomCount")] public int RoomCount;
        [DataMember(Name="causes")] public FarmCause[] Causes;
        [DataMember(Name="biomes")] public FarmBiome[] Biomes;
        [DataMember(Name="rooms")] public FarmRoom[] Rooms;
    }
    [DataContract] public sealed class FarmCause{[DataMember(Name="text")] public string Text;[DataMember(Name="count")] public int Count;}
    [DataContract] public sealed class FarmBiome
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="temperature")] public double Temperature;
        /// <summary>Crops in the open, mean of the day, 1 is the speed of the game.</summary>
        [DataMember(Name="growth")] public double Growth;
        [DataMember(Name="reason")] public string Reason;
    }
    [DataContract] public sealed class FarmRoom
    {
        [DataMember(Name="x")] public int X;
        [DataMember(Name="y")] public int Y;
        [DataMember(Name="z")] public int Z;
        [DataMember(Name="usable")] public bool Usable;
        [DataMember(Name="text")] public string Text;
        [DataMember(Name="devices")] public string Devices;
        [DataMember(Name="cells")] public int Cells;
        [DataMember(Name="inside")] public double Inside;
        [DataMember(Name="outside")] public double Outside;
    }
    /// <summary>Plant light, heating and air networks, and body temperature as the server runs them.</summary>
    [DataContract] public sealed class ClimateStatus
    {
        [DataMember(Name="connected")] public bool Connected;
        [DataMember(Name="active")] public bool Active;
        [DataMember(Name="light")] public bool Light;
        [DataMember(Name="networks")] public bool Networks;
        [DataMember(Name="survival")] public bool Survival;
        [DataMember(Name="revision")] public long Revision;
        [DataMember(Name="problem")] public string Problem;
        [DataMember(Name="lamps")] public int Lamps;
        [DataMember(Name="networkCount")] public int NetworkCount;
        [DataMember(Name="circuits")] public ClimateCircuit[] Circuits;
        [DataMember(Name="bodies")] public ClimateBody[] Bodies;
    }
    [DataContract] public sealed class ClimateCircuit
    {
        [DataMember(Name="x")] public int X;
        [DataMember(Name="y")] public int Y;
        [DataMember(Name="z")] public int Z;
        [DataMember(Name="working")] public bool Working;
        [DataMember(Name="text")] public string Text;
    }
    /// <summary>Connected players only.</summary>
    [DataContract] public sealed class ClimateBody
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="state")] public string State;
        /// <summary>Degrees Celsius.</summary>
        [DataMember(Name="felt")] public double Felt;
        /// <summary>0 to 1: wetness, strain by cold and by heat.</summary>
        [DataMember(Name="wet")] public double Wet;
        [DataMember(Name="cold")] public double Cold;
        [DataMember(Name="heat")] public double Heat;
    }
    /// <summary>The decision the running mod made at start, not a second opinion. Optional: older servers do not send it.</summary>
    [DataContract] public sealed class Compatibility
    {
        [DataMember(Name="status")] public string Status;
        [DataMember(Name="tested")] public bool Tested;
        [DataMember(Name="worldAllowed")] public bool WorldAllowed;
        [DataMember(Name="approved")] public bool Approved;
        [DataMember(Name="reason")] public string Reason;
        [DataMember(Name="gameVersion")] public string GameVersion;
        [DataMember(Name="reference")] public string Reference;
        [DataMember(Name="unity")] public string Unity;
        [DataMember(Name="adapterVersion")] public int AdapterVersion;
        [DataMember(Name="protocol")] public int Protocol;
        [DataMember(Name="contract")] public string Contract;
        [DataMember(Name="build")] public string Build;
        [DataMember(Name="components")] public CompatibilityComponent[] Components;
    }
    [DataContract] public sealed class CompatibilityComponent
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="critical")] public bool Critical;
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="state")] public string State;
        [DataMember(Name="reason")] public string Reason;
    }
    /// <summary>Vital signs beyond "the process runs". Optional: older servers do not send it.</summary>
    [DataContract] public sealed class Health
    {
        [DataMember(Name="state")] public string State;
        [DataMember(Name="reason")] public string Reason;
        [DataMember(Name="writesAllowed")] public bool WritesAllowed;
        [DataMember(Name="restartRequired")] public bool RestartRequired;
        [DataMember(Name="heartbeatAgeMs")] public long HeartbeatAgeMs;
        [DataMember(Name="recoverable")] public long Recoverable;
        [DataMember(Name="isolated")] public long Isolated;
        [DataMember(Name="critical")] public long Critical;
        [DataMember(Name="persistenceErrors")] public long PersistenceErrors;
        [DataMember(Name="cacheErrors")] public long CacheErrors;
        [DataMember(Name="retryPending")] public int RetryPending;
        [DataMember(Name="quarantined")] public int Quarantined;
        [DataMember(Name="givenUp")] public int GivenUp;
        [DataMember(Name="jobsFinished")] public long JobsFinished;
        [DataMember(Name="jobsFailed")] public long JobsFailed;
        [DataMember(Name="jobAverageMs")] public double JobAverageMs;
        [DataMember(Name="jobMaximumMs")] public double JobMaximumMs;
        [DataMember(Name="gauges")] public Gauge[] Gauges;
    }
    [DataContract] public sealed class Gauge
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="value")] public long Value;
    }
    [DataContract] public sealed class Player
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="platformId")] public string PlatformId;
        [DataMember(Name="crossplatformId")] public string CrossplatformId;
        [DataMember(Name="entityId")] public int EntityId;
        [DataMember(Name="clientNumber")] public int ClientNumber;
        [DataMember(Name="connected")] public bool Connected;
        [DataMember(Name="connectionState")] public string ConnectionState;
        [DataMember(Name="joinedUtcMs")] public long? JoinedUtcMs;
        [DataMember(Name="ping")] public int? Ping;
        [DataMember(Name="x")] public string X;
        [DataMember(Name="y")] public string Y;
        [DataMember(Name="z")] public string Z;
        [DataMember(Name="globalX")] public string GlobalX;
        [DataMember(Name="globalZ")] public string GlobalZ;
        [DataMember(Name="regionX")] public string RegionX;
        [DataMember(Name="regionZ")] public string RegionZ;
        [DataMember(Name="chunkX")] public string ChunkX;
        [DataMember(Name="chunkZ")] public string ChunkZ;
        [DataMember(Name="localUnityPosition")] public string LocalUnityPosition;
        [DataMember(Name="permissionLevel")] public int? PermissionLevel;
        [DataMember(Name="isAdmin")] public bool? IsAdmin;
    }
    [DataContract] public sealed class Administrator
    {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="platformId")] public string PlatformId;
        [DataMember(Name="directLevel")] public int DirectLevel;
    }
    [DataContract] public sealed class Region
    {
        [DataMember(Name="x")] public string X;
        [DataMember(Name="z")] public string Z;
        [DataMember(Name="state")] public string State;
        [DataMember(Name="references")] public int References;
        [DataMember(Name="nativeChunks")] public int? NativeChunks;
        [DataMember(Name="players")] public int? Players;
        [DataMember(Name="generated")] public bool Generated;
        [DataMember(Name="prepared")] public bool Prepared;
        [DataMember(Name="saved")] public bool Saved;
        [DataMember(Name="unloading")] public bool Unloading;
        [DataMember(Name="dataKind")] public string DataKind;
    }
    [DataContract] public sealed class ChunkPoint
    {
        [DataMember(Name="x")] public string X;
        [DataMember(Name="z")] public string Z;
    }
    [DataContract] public sealed class LogEntry
    {
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="utcMs")] public long UtcMs;
        [DataMember(Name="level")] public string Level;
        [DataMember(Name="component")] public string Component;
        [DataMember(Name="message")] public string Message;
    }
    [DataContract] public sealed class Command
    {
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="instance")] public string Instance;
        [DataMember(Name="issuedUtcMs")] public long IssuedUtcMs;
        [DataMember(Name="expiresUtcMs")] public long ExpiresUtcMs;
        [DataMember(Name="actor")] public string Actor;
        [DataMember(Name="action")] public string Action;
        [DataMember(Name="target")] public string Target;
        [DataMember(Name="entityId")] public int? EntityId;
        [DataMember(Name="permissionLevel")] public int? PermissionLevel;
        [DataMember(Name="seasonsEnabled",EmitDefaultValue=false)] public bool? SeasonsEnabled;
        [DataMember(Name="seasonDays",EmitDefaultValue=false)] public int? SeasonDays;
        [DataMember(Name="seasonRevision",EmitDefaultValue=false)] public long? SeasonRevision;
        [DataMember(Name="farmEnabled",EmitDefaultValue=false)] public bool? FarmEnabled;
        [DataMember(Name="farmForestOnly",EmitDefaultValue=false)] public bool? FarmForestOnly;
        [DataMember(Name="farmWinterRest",EmitDefaultValue=false)] public bool? FarmWinterRest;
        [DataMember(Name="farmFrostDamage",EmitDefaultValue=false)] public bool? FarmFrostDamage;
        [DataMember(Name="farmSpeed",EmitDefaultValue=false)] public int? FarmSpeed;
        [DataMember(Name="farmRevision",EmitDefaultValue=false)] public long? FarmRevision;
        [DataMember(Name="climateLight",EmitDefaultValue=false)] public bool? ClimateLight;
        [DataMember(Name="climateNetworks",EmitDefaultValue=false)] public bool? ClimateNetworks;
        [DataMember(Name="climateSurvival",EmitDefaultValue=false)] public bool? ClimateSurvival;
        [DataMember(Name="climateRevision",EmitDefaultValue=false)] public long? ClimateRevision;
        [DataMember(Name="waterEnabled",EmitDefaultValue=false)] public bool? WaterEnabled;
        [DataMember(Name="waterDrought",EmitDefaultValue=false)] public bool? WaterDrought;
        [DataMember(Name="waterUse",EmitDefaultValue=false)] public int? WaterUse;
        [DataMember(Name="waterRain",EmitDefaultValue=false)] public double? WaterRain;
        [DataMember(Name="waterRevision",EmitDefaultValue=false)] public long? WaterRevision;
        [DataMember(Name="weatherEvent",EmitDefaultValue=false)] public string WeatherEvent;
        [DataMember(Name="weatherEnabled",EmitDefaultValue=false)] public bool? WeatherEnabled;
        [DataMember(Name="weatherEvery",EmitDefaultValue=false)] public int? WeatherEvery;
        [DataMember(Name="weatherShortest",EmitDefaultValue=false)] public int? WeatherShortest;
        [DataMember(Name="weatherLongest",EmitDefaultValue=false)] public int? WeatherLongest;
        [DataMember(Name="weatherPause",EmitDefaultValue=false)] public int? WeatherPause;
        [DataMember(Name="weatherIntensity",EmitDefaultValue=false)] public int? WeatherIntensity;
        [DataMember(Name="weatherSeasons",EmitDefaultValue=false)] public int? WeatherSeasons;
        [DataMember(Name="weatherBiomes",EmitDefaultValue=false)] public int? WeatherBiomes;
        [DataMember(Name="weatherTemperature",EmitDefaultValue=false)] public int? WeatherTemperature;
        [DataMember(Name="weatherRain",EmitDefaultValue=false)] public int? WeatherRain;
        [DataMember(Name="weatherFog",EmitDefaultValue=false)] public int? WeatherFog;
        [DataMember(Name="weatherWind",EmitDefaultValue=false)] public int? WeatherWind;
        [DataMember(Name="weatherStorm",EmitDefaultValue=false)] public bool? WeatherStorm;
        [DataMember(Name="weatherHours",EmitDefaultValue=false)] public int? WeatherHours;
        [DataMember(Name="weatherRevision",EmitDefaultValue=false)] public long? WeatherRevision;
        [DataMember(Name="moonMode",EmitDefaultValue=false)] public string MoonMode;
        [DataMember(Name="moonInterval",EmitDefaultValue=false)] public int? MoonInterval;
        [DataMember(Name="moonMinimum",EmitDefaultValue=false)] public int? MoonMinimum;
        [DataMember(Name="moonMaximum",EmitDefaultValue=false)] public int? MoonMaximum;
        [DataMember(Name="moonBreak",EmitDefaultValue=false)] public int? MoonBreak;
        [DataMember(Name="moonRevision",EmitDefaultValue=false)] public long? MoonRevision;
        [DataMember(Name="confirmed")] public bool Confirmed;
        [DataMember(Name="acknowledgeLastAdmin")] public bool AcknowledgeLastAdmin;
    }
    [DataContract] public sealed class CommandResult
    {
        [DataMember(Name="id")] public string Id;
        [DataMember(Name="instance")] public string Instance;
        [DataMember(Name="utcMs")] public long UtcMs;
        [DataMember(Name="success")] public bool Success;
        [DataMember(Name="status")] public string Status;
        [DataMember(Name="message")] public string Message;
        [DataMember(Name="effectiveLevel")] public int? EffectiveLevel;
        [DataMember(Name="directLevel")] public int? DirectLevel;
        [DataMember(Name="persisted")] public bool? Persisted;
    }
    [DataContract] public sealed class Envelope
    {
        [DataMember(Name="body")] public string Body;
        [DataMember(Name="mac")] public string Mac;
    }
    [DataContract] public sealed class BridgeConfiguration
    {
        [DataMember(Name="enabled")] public bool Enabled;
        [DataMember(Name="playerUpdateIntervalMs")] public int PlayerUpdateIntervalMs;
        [DataMember(Name="worldUpdateIntervalMs")] public int WorldUpdateIntervalMs;
    }
}
