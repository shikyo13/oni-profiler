# OniProfiler Controlled Validation

See [Architecture](Architecture.drawio) Tab `06 Analysis & Validation Decisions` for the complete 32-check decision flow and known ordering traps.

## External Companion Boundary (`ProfilerValidationLoad`)

Controlled validation uses an optional development-only mod (`ProfilerValidationLoad`) provided separately from OniProfiler. OniProfiler never takes a compile-time reference to it; instead, two classes interact with it strictly by reflection:

- `Reporting/ControlledValidationBridge.cs:8-90`: resolves assembly `ProfilerValidationLoad` and type `ProfilerValidationLoad.Runtime.ProfilerValidationLoadComponent`, reading static `IsActive` and `LastActivationError` and invoking `SetValidationActive(bool)`.
- `Reporting/ControlledValidationReporter.cs:425-563`: resolves `ProfilerValidationLoad.Runtime.ValidationTelemetry` and reads static ground-truth fields/properties expecting `SchemaVersion == 4`.

Because `ProfilerValidationLoad` resides outside this repository, its internal implementation is an external boundary and is not duplicated in OniProfiler's architecture diagrams.

## In-Repo Validation Orchestration and 32-Check Gate

Clicking **Validate** (`UI/ProfilerOverlay.cs:584-627`) performs the following sequence:

1. Calls `ControlledValidationBridge.SetActive(true)`. If the companion mod is absent or returns false, aborts with a status message and starts no capture.
2. Saves current `ProbeSettings`, overrides `SpikeTracker` threshold to `35 ms`, enables `BulkUpdate` + `Coroutines` + (when supported) `Allocations`, runs `ModDetector.Scan()`, resets runtime data with transition-frame suppression, and calls `DataRecorder.StartValidationCapture(60f)`.
3. On completion (or stop), `DataRecorder.StopRecordingInternal` writes `profiler_report_*.txt`, then `profiler_validation_*.txt` (if the attribution report succeeded), then `profiler_analysis_*.txt` (`Recording/DataRecorder.cs:403-425`).
4. `UI/ProfilerOverlay.cs:637-701,1069-1084` deactivates the workload, clears the threshold override, and schedules `RestoreProbeSettingsAfterValidation()` on the next `OnGUI` frame after recording ends.

`Reporting/ControlledValidationReporter.cs:144-305` evaluates **32 checks** across four groups:

- **Report & Mod (5 checks)**: report file exists, `CaptureDataQualityValidator` Schema-3 contract passes, report reason contains `"controlled validation capture complete"`, controlled mod listed, and report contains `"Game.Update: ProfilerValidationLoad"`.
- **Telemetry & Cleanup (9 checks)**: telemetry available, telemetry `SchemaVersion == 4`, Harmony patch install verified, patch removal verified, cleanup artifact file exists with no write error, workload activity `> 0`, `|UpdateFrames - GameUpdatePatchFrames| <= 2`, `CoroutineStarts == BurstFrames * expectedBurst` (default 8), and all three `StartCoroutine` overloads (`IEnumerator`, `String`, `StringObject`) `> 0`.
- **Threshold & Main CSV (8 checks)**: `SpikeTracker.Threshold <= 40 ms`, main duration `>= 58.0 s`, `GameUpdate_ms_max >= 0.9 * MaxGameUpdatePatchMs`, `OniProfilerSelf` columns present and max `> 0`, plus **3 skippable allocation checks** (controlled allocation ground truth within `[expected, expected + 4096]`, `GameUpdate_alloc_kb_max >= 0.9 * expected`, and `GameUpdate_alloc_kb_total` coverage `>= 90%`).
- **Spike CSV (10 checks)**: `spikeRows >= 1`, Bulk method and owner attribution rows `>= 1`, controlled Update and owner spike maxima `>= 0.8 * expectedSpikeMs` (default `50 ms` fallback, so `>= 40 ms`), measured-vs-ground-truth delta `<= max(5.0 ms, 0.2 * groundTruth)`, controlled coroutine attribution rows and burst sum `> 0`, total observed coroutine calls `+ 0.5 >= CoroutineStarts`, zero dropped Bulk/Coroutine records, and `OniProfilerSelf_ms` column present.

Verdict rules (`Reporting/ControlledValidationReporter.cs:288-305`):

- Any non-skipped check fails -> `FAIL`.
- All non-skipped checks pass and at least one of the 3 allocation checks was skipped (when `schemaCompatible && !allocationValidationAvailable`) -> `PASS WITH SKIPS` (skipped checks are not counted as proof).
- All 32 checks pass -> `PASS`.

## Ordering constraints

1. **Threshold override race on auto-stop (`UI/ProfilerOverlay.cs:296-304,637-647,1078-1083` vs `Reporting/ControlledValidationReporter.cs:180`)**: Before `DataRecorder.Tick()` finalizes a timed validation capture, `OnFrameEnd` invokes `OnRecordingFinalizing(true)` -> `StopControlledValidationWorkload()`, which clears the `35 ms` override and restores the saved PLib threshold **before** `ControlledValidationReporter` evaluates check #16 (`SpikeTracker.Threshold <= 40f`). A saved user `SpikeThresholdMs > 40` will fail an otherwise valid run.
2. **Sorted Harmony owner assumption (`Reporting/ControlledValidationReporter.cs:149` vs `Timing/ModDetector.cs:65`)**: Check #5 tests `profilerReport.Contains("Game.Update: ProfilerValidationLoad")`, although `ModDetector` joins all patch owners on `Game.Update` in ordinal alphabetical order. Any other mod patching `Game.Update` that sorts before `ProfilerValidationLoad` breaks this substring check.
3. **Skipped rescan on identical probe restore (`UI/ProfilerOverlay.cs:689-701`)**: If pre-validation `ProbeSettings` already matched the validation probe set, `TimingPatchManager.SetProbeSettings` returns `false`, skipping `ModDetector.Scan()` and leaving stale Harmony owner labels in memory.
4. **Post-deactivation final CSV write (`Recording/DataRecorder.cs:395-402`)**: Final partial interval flushing happens during `StopRecordingInternal` after `OnRecordingFinalizing(true)` has already deactivated the companion workload, so the final row's write timestamp can fall after workload deactivation.



## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Captures](Captures.md) | [Development](Development.md) | [Change Guide](Change-guide.md)


## Testing an attribution lead

A lead can identify a patch owner or a correlated timing interval. For a save that can safely run with either configuration, use separate disposable copies of the same starting save. Keep the game build, simulation speed, camera, warm-up period, capture length, thresholds and probe selection fixed. Compare the baseline with the suspected mod disabled, then repeat with it enabled. Preserve both CSVs and the report for each capture. A repeatable change in the same timing category strengthens the case. A missing dependency, a changed simulation or unequal probe settings makes the comparison inconclusive. Never overwrite the original save during this comparison.
