# IWE multiplayer client — PP15 candidate

Native acceptance is pending. Do not distribute this candidate as validated.
Required game: **7 Days to Die V3.4.0 b10**, with anti-cheat disabled.
This package is bound to the world and exact server build in RELEASE.json.
It contains the two IWE mod folders, resources and public generator metadata;
it includes no game assemblies, saves, server configuration or GPU driver.

1. In Steam choose Manage → Browse local files for 7 Days to Die.
2. Close the game. Back up older IWE mod folders before replacing them.
3. Copy `Mods/InfiniteWorldEngine` and `Mods/ZZ_InfiniteWorldTerrain` from this
   archive into the game's `Mods` directory (create it if absent).
   Do not create `Mods/Mods/`. Keep the game's existing `0_TFP_Harmony` dependency.
4. Start the game through Steam with EAC disabled. No IWE launcher is needed.
   Existing graphics settings apply. The ordinary main menu remains open.
5. Select the corresponding IWE server through the normal multiplayer menu.
   A different build/world/profile is rejected. Install the matching package
   instead of disabling the compatibility check.

Linux: the installation is typically `steamapps/common/7 Days To Die/Mods`.
Use Steam's Browse local files to locate custom libraries.
OpenGL remains available through the game's normal renderer options.
A normal Steam Vulkan start uses Steam's existing Vulkan environment; installing
these mods does **not** select the private AMDVLK backend. The IWE launcher can
select AMDVLK separately. RADV fullscreen has known native stability issues on
some tested Linux configurations; OpenGL is the confirmed fallback.

Windows installation follows the same two-folder layout, but this package has
not been validated on Windows. Shader bundles are built from the reviewed Linux
client and Windows graphics compatibility is unconfirmed. Do not claim support.

To uninstall, close the game and remove only these two IWE folders. Cached public
world metadata/LOD lives under the game's user data directory `IWE`; uninstalling
the mods does not delete saves or preferences. Keep it unless explicitly cleaning
up. Do not delete the server's world or any existing native save.

Troubleshooting: check the game log for `PROFILE_ACCEPTED`,
`MULTIPLAYER_CLIENT_CONFIGURED` and `HANDSHAKE_SERVER_VALIDATED`. If mods are
skipped, verify EAC is disabled and the two folders are installed correctly.
No autojoin, spawn automation, EULA acceptance, God mode or teleport is included.
