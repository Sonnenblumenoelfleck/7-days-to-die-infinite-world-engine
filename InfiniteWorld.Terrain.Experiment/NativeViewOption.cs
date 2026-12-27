#if IWE_TERRAIN_CLIENT
using System;using InfiniteWorld.Generation;
// The original Vanilla option remains responsible for applying the setting and
// reconnect notice. Its list now exposes each supported b10 value explicitly.
public sealed class XUiC_IweNativeViewOption:XUiC_OptionEntryGamePrefIntIndex
{
 private void Configure(){MapGamePrefToListIndex=n=>Math.Max(0,Math.Min(NativeViewPolicy.Maximum-NativeViewPolicy.Minimum,n-NativeViewPolicy.Minimum));MapListIndexToGamePref=i=>NativeViewPolicy.Validate(i+NativeViewPolicy.Minimum);}
 public override void Init(){base.Init();Configure();}
 public override void OnOpen(){Configure();base.OnOpen();}
}
#endif
