# OniProfiler Change Guide

Use this guide to locate the exact files, functions, coupled edits, and verification steps required for common changes.

## Where to Change What

| Change Goal | Primary File and Function | Also Touch or Check | Verification |
|---|---|---|---|
| Add or rename a `TimingKey` | `Timing/TimingKey.cs:9-64`, `Timing/SystemPatches.cs:34-350`, `Timing/TimingPatchManager.cs:274-534` | `Timing/FrameTimings.cs:506-594` (`GetCategory`, `GetDisplayName`), `Timing/ModDetector.cs:270-367` (`FindKeyForMethod`, `IsWrapper`), `Recording/DataRecorder.cs:623-681,835-991` (CSV schema), `Reporting/CaptureDataQualityValidator.cs:76-558` | Release build + 60s capture + `CaptureDataQualityValidator` contract `PASS` |
| Change Unity `PlayerLoop` phases or frame-end callback | `Timing/LoopPhase.cs:3-16`, `Timing/PlayerLoopTimings.cs:190-248,386-794` (`Inject`, `Remove`, `InvokeFrameEndCallback`, `CommitFrame`) | `Timing/SpikeAnalysis.cs:7-44` (`TopLevelPhases`), `Reporting/CaptureDataQualityValidator.cs:35-44,499-529`, `Recording/DataRecorder.cs:670-673,766-773` | Enable `DumpPlayerLoopOnOpen`, inspect `playerloop_dump.txt` and `Scheduler: healthy` |
| Change CSV schema or recording lifecycle | `Recording/DataRecorder.cs:19-435,623-999` | `Reporting/CaptureDataQualityValidator.cs:76-735`, `Reporting/CsvTable.cs:35-498`, `Reporting/CaptureAnalysisReporter.cs:33-189`, `Reporting/ControlledValidationReporter.cs:182-286` | 60s capture + verify `profiler_analysis_*.txt` contract `PASS` |
| Fix overlay recorder degradation display | `UI/ProfilerOverlay.cs:1114-1147` (`TryGetRecorderIssue`, `GetRecorderProperty`) | `Recording/DataRecorder.cs:278-282` (`LifecycleState`, `IsDegraded`, `Degradations`) and `UI/ProfilerOverlay.cs:649-674` (`OnRecordingStopped`) | Simulate write/report failure and verify overlay displays degradation state |
| Fix `CsvTable.WeightedAverage` zero-weight throw | `Reporting/CsvTable.cs:157-179` (`WeightedAverage`) | `Reporting/CaptureDataQualityValidator.cs:580-588`, `Reporting/AttributionReporter.cs:256`, `Reporting/CaptureAnalysisReporter.cs:54` | Test CSV row with `OniProfilerSelf_samples = 0` and blank `OniProfilerSelf_ms_avg`; verify analysis report still writes |
| Fix validation threshold override race or owner sort check | `UI/ProfilerOverlay.cs:296-304,637-647,1069-1084` (`OnFrameEnd`, `OnRecordingFinalizing`, `StopControlledValidationWorkload`) | `Reporting/ControlledValidationReporter.cs:149,180,347`, `UI/ProfilerOverlay.cs:689-701` (`RestoreProbeSettingsAfterValidation` rescan), `Timing/ModDetector.cs:63-68` | Run `Validate` with saved `SpikeThresholdMs > 40` and another `Game.Update` mod active |
| Optimize spike validation `O(S^2)` loop | `Reporting/CaptureDataQualityValidator.cs:531-543` (`ValidateSpikes`) | `Reporting/CsvTable.cs:283-291,338-362` (`TaggedMax`, `TaggedValues`) | Run 60s capture with high spike count; check finalization pause |
| Change analysis PASS/WARN/FAIL thresholds | `Reporting/CaptureAnalysisReporter.cs:62-123` (`BuildAnalysisReport`) | `Reporting/AttributionReporter.cs:260-267` (2 ms / 8 ms `OniProfilerSelf` thresholds) | 60s capture + inspect `profiler_analysis_*.txt` verdict |
| Change custom marker API or capacity limits | `CustomProfilerMarkers.cs:5-28`, `Timing/CustomMarkerTimings.cs:82-462` | `Recording/DataRecorder.cs:524-527,650-680,809-821`, `UI/SpikePanel.cs:111-112`, `UI/ProfilerOverlay.cs:1001-1002`, external reflection callers | Reflection smoke test while recording is active vs idle |
| Change alerts or PLib configuration options | `Config/OniProfilerOptions.cs:8-74`, `UI/AlertPanel.cs:25-120` | `Timing/SpikeTracker.cs:268-286` (`GetThreshold`), `Timing/FrameTimings.cs:337-354` (`SetHistoryDepth`), reconcile `Config/OniProfilerOptions.cs at 8cf57cc` | PLib options dialog + reopen overlay to verify refreshed options |
| Change overlay window layout, bars, or input blocking | `UI/ProfilerOverlay.cs:454-990,1231-1474`, `UI/ProfilerInputBlocker.cs:14-145`, `UI/TimingBarRenderer.cs:44-237` | `Core/OniProfilerMod.cs:23-24` (toggle keybind), `UI/ProfilerOverlay.cs:325-394` (`Show`/`Hide`) | Test drag, resize (`PlayerPrefs`), scroll, click-and-release outside window, and `` ` `` toggle |
| Change entity census or GC sampling | `Census/EntityCensus.cs:11-109`, `Census/EntityCensusData.cs:5-40`, `Census/NavTypeBreakdown.cs:8-36`, `Memory/GCMonitor.cs:32-257`, `Memory/GCData.cs:3-55` | `Recording/DataRecorder.cs:509-519,844-845,882-944`, `Reporting/CaptureDataQualityValidator.cs:629-646`, `UI/ProfilerOverlay.cs:1008-1040` | Live overlay values + Main CSV census/GC columns |
| Change build, ILRepack, or mod manifests | `OniProfiler.csproj`, `ILRepack.targets`, `mod.yaml`, `mod_info.yaml` | Release output and installed manifests | `dotnet build OniProfiler.csproj -c Release` + inspect `bin/Release/` contents |

## Fragile Areas and Coupling Traps

1. **Four internal static dependency cycles** (see [Architecture](Architecture.drawio) Tab `09`):
   - `TimingPatchManager <-> SystemPatches <-> FrameTimings`
   - `Recording.DataRecorder <-> Timing.CustomMarkerTimings`
   - `Recording.DataRecorder <-> Reporting.*` (`AttributionReporter`, `CaptureAnalysisReporter`, `ControlledValidationReporter`)
   - `UI.ProfilerOverlay <-> UI.ProfilerInputBlocker`
   Changing static initialization order or reset hooks across these pairs requires checking both sides of the cycle.
2. **Schema-3 coupling**: `DataRecorder.WriteColumnHeader` / `WriteSpikeHeader` and `CaptureDataQualityValidator` enforce exact column names and counts (515 Main CSV columns, 251 Spike CSV columns). Renaming a `TimingKey` or `LoopPhase` breaks validation and external analyzers unless producer and consumers are versioned together.
3. **Pooled `SpikeEvent` array aliasing**: `Timing/SpikeTracker.cs:18-40,95-110` reuses 50 pre-allocated arrays across `SpikeEvent` structs. Consumers must copy values immediately rather than retaining a `SpikeEvent` beyond 50 spikes.
4. **Writer flush and lifecycle ordering in `DataRecorder`**:
   - `DisposeWriter` (`Recording/DataRecorder.cs:1245-1261`) clears the writer reference and calls `Flush()` before `Dispose()`; a flush exception bypasses `Dispose()`.
   - `WriteRow` (`Recording/DataRecorder.cs:974-991`) flushes `spikeWriter` inside the main-CSV `try/catch`, turning a spike flush error into a fatal main-CSV stop (`Recording -> Failed (transient) -> Finalizing -> Degraded`).
   - `StopRecordingInternal` (`Recording/DataRecorder.cs:427-432`) sets final `LifecycleState` before `WriteSessionInfo(true)` and `RecordingStopped`, so late session-write or listener errors do not flip `Completed` to `Degraded`.
5. **Persistent caches across `Reset()`**: `CoroutineTimings` (`512`-entry shared cache) and `CustomMarkerTimings.labelCache` (`256`-entry cache) are not cleared on `Reset()` or recording stop.
6. **Unqualified `Debug` resolution**: `Timing/BulkUpdateTimings.cs:3,9,112` imports both `System.Diagnostics` and `UnityEngine` while calling unqualified `Debug.LogWarning`, relying on ONI's global `Debug` class (verified statically only).
7. **Verification coverage**. The project has no automated test suite. A release build checks assembly resolution and packaging. An in-game capture separately checks the overlay, instrumentation and stored records.

## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Development](Development.md) | [Captures](Captures.md) | [Operation](Operation.md)
