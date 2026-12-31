# OniProfiler

OniProfiler is an in-game diagnostic overlay for Oxygen Not Included (.NET Framework 4.8). It measures frame intervals via injected Unity `PlayerLoop` markers, selected ONI method timings via Harmony, managed heap and GC collection-count deltas, colony entity counts, and optional mod attribution leads. The manifests declare `APIVersion: 2` and `minimumSupportedBuild: 642695` (`mod.yaml:1-3`, `mod_info.yaml:1-2`).

## Activation and Controls

The default `Toggle OniProfiler` action binds `KKeyCode.BackQuote` with `Modifier.Backtick`, because ONI adds `BackQuote` to the active modifier mask before evaluating bindings (`Core/OniProfilerMod.cs:23-24`). Opening the overlay enables measurement, injects the `PlayerLoop` markers, and applies Harmony timing patches. Hiding the overlay stops any active recording, removes `PlayerLoop` markers, and unpatches `"OniProfiler.Timing"` (`UI/ProfilerOverlay.cs:325-394,1297-1319`).

| Toolbar Control | Behavior |
|---|---|
| `Capture 60s` | Bounded 60-second recording. On completion or early `Stop`, closes CSVs and writes attribution and analysis reports when file writes succeed (`UI/ProfilerOverlay.cs:542-555`; `Recording/DataRecorder.cs:307-310,403-425`). |
| `Record CSV` | Unbounded manual recording until `Stop` or overlay hide (`UI/ProfilerOverlay.cs:560-574`; `Recording/DataRecorder.cs:335-369`). |
| `Stop` | Finalizes active recording and flushes any partial final interval (`> 0.0001s`) (`UI/ProfilerOverlay.cs:531-539`; `Recording/DataRecorder.cs:380-434`). |
| `Report Now` | Writes a point-in-time attribution snapshot referencing the latest capture artifacts without starting or stopping recording (`UI/ProfilerOverlay.cs:506-520`; `Reporting/AttributionReporter.cs:22-40`). |
| `Validate` | Activates the optional external `ProfilerValidationLoad` dev mod, overrides spike threshold to `35 ms`, enables Bulk Update + Coroutines + supported Allocations, runs a 60-second capture, and writes report, validation, and analysis files (`UI/ProfilerOverlay.cs:584-627`). |

## Output Location and Integrity Caveats

Diagnostic files are written to `<Personal>/Klei/OxygenNotIncluded/OniProfiler` (`Core/ProfilerPaths.cs:8-11`). Always inspect `profiler_<CaptureId>.txt` (capture state, duration, and `Degradation_*` lines) alongside `Player.log`: the overlay status message can miss recorder failures because `UI/ProfilerOverlay.cs:1114-1135` reflects four property names that do not exist on `DataRecorder`.

When sharing captures or reports, review mod lists, custom marker labels, and local file paths first. Two different Discord support invites appear in source (`README.md:11` and `Config/OniProfilerOptions.cs:69` at `1897b7e`); no canonical invite is established in code.

## Navigation

[Documentation Index](index.md) | [Getting Started](Getting-started.md) | [Architecture Diagram](Architecture.drawio) | [Operation](Operation.md) | [Measurements](Measurements.md) | [Captures](Captures.md) | [Markers](Markers.md) | [Validation](Validation.md) | [Development](Development.md) | [Change Guide](Change-guide.md)
