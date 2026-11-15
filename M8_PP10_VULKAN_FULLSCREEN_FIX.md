# PP10 Vulkan fullscreen investigation

Status: active investigation; no final acceptance yet. Existing PP10 changes are
preserved. Stable baseline release9e26e188f9bbdc834c98457d / pp10-vulkan-01.

## Measured display environment

GNOME Mutter, Wayland session with the game running under XWayland DISPLAY:0.
Three monitors, scale1.0, SDR color-mode0:
- HDMI-2 primary:3840x2160 at60Hz, desktop origin1200,0.
- DP-5:1920x1200 at59.950Hz, rotated portrait1200x1920, origin0,435.
- DP-6:1920x1080 at120Hz, rotated portrait1080x1920, origin5040,526.
Desktop6120x2446. Read-only Mutter DisplayConfig and XRandR measurements retained
in /tmp/iwe-fullscreen-display-state.txt and /tmp/iwe-fullscreen-xrandr.txt.
Two RADV RX7900XTX GPUs as documented in the prior compatibility report.
No global display or driver setting was changed.

## Current reproduction

Native Vulkan fullscreen startup can now render in the isolated original client,
both with and without explicit -window-mode borderless / -monitor1. Thus these
flags alone cannot be claimed as the root fix. Startup is distinguished from
runtime switching, which is reliably more problematic in current measurements.

A test-only mod records main-thread frame count, render callback count, focused
state, Screen.fullScreenMode, Screen.width/height, display name/size and refresh.
At12:34:40UTC it requested the real native GameOptionsManager.SetResolution from
1280x720 Windowed to3840x2160 FullScreenWindow. Native logs show:

```
requesting fullscreen 3840 x 2160 at 0/1 Hz
InitializeOrResetSwapChain 3840x2160 hdr=0 samples=1
Changing real window size to 3840 x 2123
InitializeOrResetSwapChain 3840x2123 hdr=0 samples=1
```

Heartbeat and render callbacks stop immediately afterward. This run then crashed
with native SIGSEGV in UnityPlayer.so and a secondary Mono fault (exit255).
The native crash stack contains repeated UnityPlayer address sequences, consistent
with reentrant recreation, but internal stripped native function names are not
available. The measured37-pixel intermediate size matches the decorated-window
height discrepancy. This is an isolated original client with no IWE rendering,
so IWE GPU uploads are not required to trigger it.

The early No worlds found / NullReferenceException came from the deliberately
world-less startup fixture, not a lost IWE save. Empty/Playtesting alone did not
satisfy the normal game-mode list; an isolated copy of original Navezgane was then
added. No source world was changed and no existing save was overwritten.

## Implemented coordinator and launcher

LinuxFullscreenCoordinator is installed only for the Linux Vulkan client. It
patches the reviewed native PlatformApplicationStandalone.SetResolution target
through the existing RuntimeGuard. The new client allowlist entry has token
100718828 and original b10 IL SHA256
96f2ae3a5669708327b96556108abcf828906accc9dc42507a904cf70af3bee9.
The original client assembly hash remains verified; no integrity check is weakened.

The coordinator finds only its own PID's X11 client window. It saves the original
Motif hints, removes decorations, and waits for actual ConfigureNotify acknowledgement and multiple
settled Unity updates before calling Screen.SetResolution. It then requires actual Unity
FullScreenWindow, the compositor's _NET_WM_STATE_FULLSCREEN and additional render
callbacks before committing. On return to Windowed it restores the original hints
only after the new surface renders. Requests coalesce instead of reentering WSI.
Native Windows-exclusive requests normalize to Linux FullScreenWindow. The native
landscape-only clamp is bypassed for this scoped path so portrait displays can
use their actual display geometry. No IWE rendering feature or graphics jobs are
disabled; GPU uploads and texture assets are unchanged.

A small IWE/DisplaySettings.json records successfully applied mode and render
resolution independently from the finite world profile. A transition-pending
file makes an interrupted change recover to Windowed on the next default launch.
The Vulkan process initially boots windowed, then enters real native fullscreen
through the coordinator; requested mode and actual mode are logged separately.
Existing default calls continue to work and now reuse a successfully saved intent.
The optional fourth argument is windowed, fullscreen, borderless or native.
Fullscreen and borderless both select Linux FullScreenWindow, not an ordinary
window given another label. OpenGL keeps its original native API path.

Ten launcher tests passed, including stored intent, unfinished/corrupt preference
recovery, invalid input and explicit monitor selection. Compiled native-mode
normalization tests passed. Existing CPU M7/LOD/graphics contracts and eight
release package checks passed. Those do not substitute for the visible tests below.

The first local standalone renderer build lacked a JSON module reference and
then used an obsolete temporary asset-Python path. The reference was added and
the existing repository asset environment was used; no dependency manager or
system package change was introduced. Initial failed runs are not passing tests.

The first live coordinator deliberately stayed windowed: Mutter retained a stale
_NET_FRAME_EXTENTS top37 after applying Motif decorations0. Requiring that property
to become0 was too strict. The revised coordinator subscribes to StructureNotify
on its own X11 connection, drains older events, and waits for actual ConfigureNotify
completion plus stable frames. Already-undecorated windows are handled idempotently.
This does not infer success from the stale property or release the gate blindly.
The protected first candidate remained usable and did not crash.

## Release candidate paths

Revised candidate build de2cc8333c5e6d01e1c793f9:
`artifacts/releases/client/20261113T130244Z-4902b9ba/IWE-Client-v0.1.0-b10-linux-de2cc8333c5e6d01e1c793f9.zip`.
Fresh matching prefix pp10-fullscreen-01 is inside that release source snapshot.
The first f38d candidate and stable pp10-vulkan-01 remain preserved separately.
The first candidate was saved and stopped normally before the revised pair began.
Both prepared worldgen profiles remain byte-identical to the stable generator;
only display/runtime code and reviewed patch metadata changed.

Unity documents exclusive fullscreen as Windows-only; the Linux solution uses
[FullScreenWindow](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/FullScreenMode.FullScreenWindow.html),
not a Windows exclusive display switch. Native Unity API availability was also
checked against the installed2022.3.62f2 managed assemblies and b10 IL.
