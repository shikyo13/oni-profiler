# OniProfiler Development

See [Architecture](Architecture.drawio) Tab `09 Dependencies, Cycles & Build` for the internal module dependency graph, all four named cycles, the MSBuild/ILRepack pipeline, and the configuration history.

## Build and Packaging

The SDK project targets `net48` and C# 8.0. The `AssemblyVersion` and `FileVersion` properties are 1.0.0.0. Automatic assembly information generation is disabled. The properties alone do not establish the version embedded in a DLL. `GameManaged` defaults to `$(ONI_MANAGED)`. See `OniProfiler.csproj:1-18`.

- **Debug build** (skips `ILRepack`, leaves `PLib*.dll` separate):
  ```powershell
  dotnet build OniProfiler.csproj -c Debug -p:GameManaged="<path-to-ONI-Managed>"
  ```
- **Release build** (triggers `ILRepack.targets` merging `OniProfiler.dll` + `PLib*.dll` with `Parallel="true"` and `Internalize="true"`, followed by `CleanSystemShims` deleting `$(OutputPath)System.*.dll`):
  ```powershell
  dotnet build OniProfiler.csproj -c Release -p:GameManaged="<path-to-ONI-Managed>"
  ```

Deploy the merged `bin/Release/OniProfiler.dll`, `mod.yaml`, and `mod_info.yaml` (`APIVersion: 2`, `minimumSupportedBuild: 642695`) to the local ONI mods directory. No Workshop publishing automation exists in this repository, and `mod_info.yaml` does not declare a release version field.

## Dependencies

### External Dependencies (`OniProfiler.csproj:19-78`)

| Dependency | Version / Source | Purpose |
|---|---|---|
| `PLib` | NuGet `4.24.0` (`PrivateAssets="all"`, merged in Release) | Options dialog/JSON (`SingletonOptions`, `POptions`) and keybinding (`PActionManager`) |
| `ILRepack.Lib.MSBuild.Task` | NuGet `2.0.40` (`PrivateAssets="all"`) | Release-only IL merge of `OniProfiler.dll` and `PLib*.dll` |
| ONI & Unity Host Assemblies (12 DLLs) | `$(GameManaged)` (`Private="false"`) | `Assembly-CSharp`, `Assembly-CSharp-firstpass`, `0Harmony`, `Newtonsoft.Json`, `UnityEngine.CoreModule`, `UnityEngine.UI`, `UnityEngine.UIModule`, `UnityEngine.IMGUIModule`, `UnityEngine.TextRenderingModule`, `UnityEngine.InputLegacyModule`, `UnityEngine.TextCoreFontEngineModule`, `Unity.TextMeshPro` |

### Internal Modules and Named Cycles

The 37 local C# files are organized into `Core`, `Config`, `Census`, `Memory`, `Timing`, `Recording`, `Reporting`, `UI`, and root `CustomProfilerMarkers.cs`. Static analysis identifies **four internal dependency cycles**:

1. **`TimingPatchManager <-> SystemPatches <-> FrameTimings`**: `TimingPatchManager` installs `SystemPatches` endpoints; `SystemPatches` calls `FrameTimings` and queries `TimingPatchManager.IsAllocationKeySupported`; `FrameTimings` queries `TimingPatchManager.IsTimingKeyAvailable` and `CurrentProbeSettings`.
2. **`Recording.DataRecorder <-> Timing.CustomMarkerTimings`**: `DataRecorder` reads `CustomMarkerTimings` frame counts; `CustomMarkerTimings` reads `DataRecorder.IsRecording` and subscribes to `DataRecorder.RecordingStopped`.
3. **`Recording.DataRecorder <-> Reporting.*`**: `DataRecorder.StopRecordingInternal` invokes `AttributionReporter`, `ControlledValidationReporter`, and `CaptureAnalysisReporter`; all three reporters read `DataRecorder.LastCaptureId`, `LastCsvPath`, `LastSpikeCsvPath`, and `LastSessionInfoPath`.
4. **`UI.ProfilerOverlay <-> UI.ProfilerInputBlocker`**: `ProfilerOverlay` owns `ProfilerInputBlocker`; the four Harmony input patch classes in `ProfilerInputBlocker.cs` call static routing helpers on `ProfilerOverlay`.

## Design Rationale (From Code Comments)

- **BackQuote + `Modifier.Backtick` (`Core/OniProfilerMod.cs:23`)**: ONI adds `BackQuote` to the active modifier mask before evaluating bindings.
- **Harmony finalizers named `Postfix_*` (`Timing/SystemPatches.cs:37`)**: Method names are retained for source compatibility, but all endpoints are installed only as Harmony finalizers so timing still completes when a patched method throws.
- **`key_def.mIsDown` synchronization (`UI/ProfilerInputBlocker.cs:88-89`)**: `QueueButtonEvent_Internal` normally maintains this latch; keeping it in sync ensures ONI still observes physical releases for intercepted presses.
- **Resize grip Y-flip (`UI/ProfilerOverlay.cs:962`)**: Unity `Texture2D` rows run bottom-up while IMGUI coordinates run top-down.
- **Bulk Update bracketing caveat (`Timing/BulkUpdateTimings.cs:46`)**: `Priority.First` / `Priority.Last` is the widest available Harmony bracket, but equal-priority patches and work outside the patched method can still fall outside it.
- **No documented reason found in source**: Why `ProfilerOverlay.TryGetRecorderIssue` reflects four nonexistent property names instead of reading `DataRecorder.LifecycleState` directly (`UI/ProfilerOverlay.cs:1114-1135`); why `DataRecorder` reflects `FrameTimings.CurrentFrameId` and `SpikeEvent` fields within the same assembly (`Recording/DataRecorder.cs:68-78`); and why `Config/OniProfilerOptions.cs:69` and `README.md:11` specify different Discord invite codes.

## Configuration history and permissions

- **Configuration history**. Revision `1897b7e` added the `OpenDiscord` action after `8cf57cc`. It opens an external support page on request. The option and the root README use different destinations. See `Config/OniProfilerOptions.cs:69-74` and `README.md:11` at `1897b7e`.
- **Process permissions**: OniProfiler runs with the host game process's permissions, inspects managed assemblies via reflection, modifies Unity's `PlayerLoop`, installs Harmony patches, intercepts overlay mouse/keyboard input, and writes local diagnostic files under `<Personal>/Klei/OxygenNotIncluded/OniProfiler`. No network telemetry or automatic upload exists (only the manual `OpenDiscord` button in local options).
- **Licensing**: No standalone `LICENSE` file is present in the repository, and no redistribution rights for ONI host assemblies are implied (`Private="false"` keeps them out of build output).

## Build and runtime verification

The repository has no automated test suite. Both Debug and Release run `CleanSystemShims` after Build to remove `System.*.dll` from the output. Only Release merges the PLib dependencies. Inspect the output against the intended game assemblies before interpreting a capture. See `OniProfiler.csproj:80-85` and `ILRepack.targets:1-21`.

The unqualified `Debug.LogWarning` in `Timing/BulkUpdateTimings.cs:112` depends on name resolution with the game references present. The source imports both `System.Diagnostics` and `UnityEngine`. A build with the target ONI assemblies tests that dependency.

## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Change Guide](Change-guide.md) | [Validation](Validation.md) | [Captures](Captures.md)
