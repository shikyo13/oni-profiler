# OniProfiler Capture Schema 3

See [Architecture](Architecture.drawio) Tabs `05 Recording Lifecycle & Storage` and `06 Analysis & Validation Decisions` for state transitions, storage topology, and grading decision trees.

## Output Files

`Core/ProfilerPaths.cs:8-11` resolves `<Personal>/Klei/OxygenNotIncluded/OniProfiler`. `Recording/DataRecorder.cs:335-377,545-601,1146-1149` generates `CaptureId` as `yyyyMMddTHHmmssfffZ_<32hexGuid>` and creates CSV files using `FileMode.CreateNew`, UTF-8 without BOM, and `FileShare.Read`.

| File Pattern | Writer and Contents |
|---|---|
| `profiler_<CaptureId>.csv` | Main interval CSV (**515 columns**). Written every 1 second of accumulated frame time, on runtime probe-footprint changes (`FlushInterval`), and on finalization if partial duration `> 0.0001 s`. |
| `profiler_<CaptureId>_spikes.csv` | Spike CSV (**251 columns**). One row per frame strictly exceeding the active spike threshold. A header-only file (0 spike rows) passes `CaptureDataQualityValidator`. |
| `profiler_<CaptureId>.txt` | Session metadata written at recording start (`final=false`) and overwritten at stop (`final=true`) with `Capture_State`, artifact paths, and `Degradation_1..N`. |
| `profiler_report_<localTs>_<CaptureId\|live>[_N].txt` | `AttributionReporter`: live snapshot, `OniProfilerSelf` overhead summary from main CSV, census, last spike, Harmony/Bulk leads, and active mods (`Reporting/AttributionReporter.cs:22-275`). |
| `profiler_analysis_<localTs>_<CaptureId>[_N].txt` | `CaptureAnalysisReporter`: Schema-3 contract result, performance summary, top attribution leads, and `PASS` / `WARN` / `FAIL` verdict (`Reporting/CaptureAnalysisReporter.cs:16-276`). |
| `profiler_validation_<localTs>_<CaptureId>[_N].txt` | `ControlledValidationReporter`: 32-check validation summary (`PASS` / `PASS WITH SKIPS` / `FAIL`) written when `Validate` completes and attribution report succeeded (`Reporting/ControlledValidationReporter.cs:109-370`). |
| `playerloop_dump.txt` | Optional Unity `PlayerLoop` tree written independently of recording by `PlayerLoopTimings.DumpPlayerLoopTree()` (overwrites in place, `Timing/PlayerLoopTimings.cs:796-815`). |

`Reporting/ReportFileWriter.cs:10-46` formats report timestamps in local time (`yyyyMMdd_HHmmss_fff`), sanitizes `captureId` up to 80 characters (defaulting to `live`), and retries up to 100 collision suffixes (`_1`..`_99`) before throwing `IOException`.

## Column Groups and Units

`Recording/DataRecorder.cs:623-681,683-992` defines both headers and encoders:

- **Main CSV (515 columns)**: 15 core columns (`SchemaVersion`..`SpikeThresholdMs`) + 231 timing columns (`33 TimingKeys x 7`: `_timing_installed`, `_ms_avg`, `_ms_max`, `_ms_total`, `_samples`, `_active_frames`, `_calls`) + 11 entity census columns + 231 allocation columns (`33 x 7`: `_allocation_available`, `_alloc_kb_avg`, `_alloc_kb_max`, `_alloc_kb_total`, `_alloc_samples`, `_alloc_active_frames`, `_alloc_observations`) + 7 memory/GC columns + 8 attribution observed/dropped totals + 12 probe-footprint columns (`Probe_*`, `AllocationCounterAvailable`, installed counts, `AvailablePlayerLoopPhases`, `TimingCountSource`, `AllocationCountSource`, `FrameIdSource`).
- **Spike CSV (251 columns)**: 15 core columns (`SchemaVersion`..`Gen2CountDelta_GameUpdateStartToFrameSample`) + 99 timing columns (`33 x 3`: `_timing_installed`, `_ms`, `_calls`) + 99 allocation columns (`33 x 3`: `_allocation_available`, `_alloc_kb`, `_alloc_observations`) + 11 `Phase_<LoopPhase>_ms` columns + 15 attribution/unscaled columns + 12 probe-footprint columns.

Key encoding rules:

- `RowId` sequences start independently at `1`. Main `FrameStartId` and `FrameEndId` are inclusive with `FrameSamples == FrameEndId - FrameStartId + 1`. `FPS == FrameSamples / IntervalSeconds`.
- Installed but inactive timing keys emit `0` calls/samples and blank `_ms_*` cells. Uninstalled keys emit blank counts and durations. Mean timing and allocation divide by active frames (not total calls).
- Main-thread allocation rate divides interval KB by `IntervalSeconds`. `HeapMB` uses `1048576` bytes per MB. Blank GC triplets denote unavailable samples. Spike phase columns are populated only when observed in that frame's epoch.
- CSV fields quote commas, double quotes (doubled), and line breaks. All numeric formatting and parsing uses `CultureInfo.InvariantCulture` and rejects `NaN` or `Infinity`. Ranked attribution columns use `|` between entries and the last `:` before the numeric value (`Reporting/CsvTable.cs:364-498`).

## Validation Contract, Grading Thresholds, and Integrity Traps

- **Schema-3 contract (`Reporting/CaptureDataQualityValidator.cs:46-735`)**: Verifies all required columns, `SchemaVersion == "3"`, matching `CaptureId`, monotonic timestamps/IDs, contiguous main frames, clock/FPS tolerances (`<= 0.025`), `TimingCountSource == "core"`, `AllocationCountSource == "core"`, `FrameIdSource == "core"`, timing/allocation group math, census identity (`JetSuitFlyers + NonHoverDupes == Dupes`), and spike 8-phase residual (`<= 0.02 ms`). Spike `FrameId` is bounded by `[FirstFrameId, LastFrameId]` without reconciling each spike against its containing interval extrema.
- **Analysis verdict (`Reporting/CaptureAnalysisReporter.cs:33-125`)**:
  - `FAIL`: any `CaptureDataQualityValidator` issue; missing/unparseable CSV; `duration < 10.0 s`; `OniProfilerSelf max >= 8.0 ms`; `FrameMs_max >= 250.0 ms`; `OutsideMeasuredPhases max >= 250.0 ms`; `spikeRate >= 180.0/min`; or `ProfilerValidationLoad` present in a non-validation capture.
  - `WARN` (when no `FAIL` issues): `OniProfilerSelf max >= 2.0 ms`; `FrameMs_max >= 100.0 ms`; `OutsideMeasuredPhases max >= 100.0 ms`; `gen2SpikeRows >= 2`; any dropped attribution (`bulk`, `coroutines`, or `custom > 0`); or `spikeRate >= 60.0/min`.
  - `PASS`: zero issues and zero warnings. There is no independent check that a timed capture ran to its full 60 seconds (only `>= 10.0 s`).
- **Recording limits**:
  1. **`CsvTable.WeightedAverage` zero-weight throw (`Reporting/CsvTable.cs:157-179`)**: A row with `OniProfilerSelf_samples == 0` and blank `OniProfilerSelf_ms_avg` passes `ValidateTimingGroup`, but `WeightedAverage` throws `InvalidDataException` on `hasValue != hasWeight` before checking zero weight. `AttributionReporter` catches this and prints `"Overhead summary unavailable"`, whereas `CaptureAnalysisReporter` lets it escape `BuildAnalysisReport` and drops the entire analysis report file.
  2. **`O(S^2)` spike validation loop (`Reporting/CaptureDataQualityValidator.cs:531-543`)**: `ValidateSpikes` calls `csv.TaggedMax(...)` five times inside the per-spike-row loop synchronously during capture finalization, re-scanning and sorting all spike rows on every row.
  3. **Lifecycle & flush ordering (`Recording/DataRecorder.cs:427-432,825-832,974-991,1245-1261`)**: A spike write error closes only `spikeWriter`, but the 5-second periodic `spikeWriter?.Flush()` executes inside `WriteRow`'s main-CSV `try/catch`, turning a spike flush error into a fatal main-CSV stop (`Recording -> Failed (transient) -> Finalizing -> Degraded`). `DisposeWriter` clears the reference and calls `Flush()` before `Dispose()`, so a flush exception skips `Dispose()`. `LifecycleState` is finalized before `WriteSessionInfo(true)` and `RecordingStopped`, so late errors do not flip `Completed` to `Degraded`.

## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Measurements](Measurements.md) | [Validation](Validation.md) | [Change Guide](Change-guide.md)


## Reading individual rows

The interval file starts with `SchemaVersion`, `CaptureId`, `RowId`, `TimestampLocal`, `CaptureElapsedSeconds`, `IntervalSeconds`, `FrameStartId`, `FrameEndId`, `Cycle`, `FPS`, `FrameSamples`, `FrameMs_min`, `FrameMs_max`, `FrameMs_total` and `SpikeThresholdMs`. The spike file identifies an event with `SpikeId` and `FrameId` and adds `FrameMs`, three generation count deltas and the residual outside measured top-level phases. Match the capture ID and frame range before comparing an event to an interval.

Both files record `Probe_SystemDetail`, `Probe_BulkUpdate`, `Probe_Coroutines`, `Probe_Allocations`, `AllocationCounterAvailable`, installed method counts and `AvailablePlayerLoopPhases`. The source fields are `TimingCountSource`, `AllocationCountSource` and `FrameIdSource`. A disabled or unavailable probe differs from a measured zero. See `Recording/DataRecorder.cs:623-679,1046-1053`.

The overlay refreshes recorder health while rendering and checks again on stop. The reflected health lookup needs a recognized property and an adverse state string. An unexpected stop can still produce a degraded status through a separate branch if display failure handling is inactive. An expected stop without a recognized issue can show success despite an incomplete output. The files and game log remain necessary evidence. See `UI/ProfilerOverlay.cs:649-675,1088-1142`.
