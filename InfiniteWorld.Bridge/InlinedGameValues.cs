using InfiniteWorld.Core;
namespace InfiniteWorld.Bridge
{
    /// <summary>Preferences are numbered by the game and the compiler stores only the number. A game update that inserts one would
    /// silently make IWE read another preference, so every number used is compared with its name at start.
    /// tools/test-compatibility.sh fails if a source uses a preference that is missing here.</summary>
    public static class InlinedGameValues
    {
        private static InlinedValue Preference(GameCapability capability,string name,EnumGamePrefs value){return new InlinedValue(capability,"EnumGamePrefs",name,(long)value);}
        public static readonly InlinedValue[] All=
        {
            Preference(GameCapability.ModRuntime,"GameWorld",EnumGamePrefs.GameWorld),
            Preference(GameCapability.ModRuntime,"GameName",EnumGamePrefs.GameName),
            Preference(GameCapability.ServerAdministration,"ServerName",EnumGamePrefs.ServerName),
            Preference(GameCapability.ServerAdministration,"ServerMaxPlayerCount",EnumGamePrefs.ServerMaxPlayerCount),
            Preference(GameCapability.Seasons,"DayNightLength",EnumGamePrefs.DayNightLength),
            Preference(GameCapability.DistantView,"OptionsGfxViewDistance",EnumGamePrefs.OptionsGfxViewDistance),
            Preference(GameCapability.DistantView,"ServerMaxAllowedViewDistance",EnumGamePrefs.ServerMaxAllowedViewDistance)
        };
    }
}
