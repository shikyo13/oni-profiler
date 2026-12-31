# OniProfiler Documentation Index

## Source versions

The hosted source at `8cf57cc` has no in-game Discord button. The development reference at `1897b7e` adds `OpenDiscord` in the options class. The other source files are identical. Configuration citations for the button refer to the development revision.

## Overview

OniProfiler is an in-process diagnostic overlay for Oxygen Not Included (.NET Framework 4.8, API 2, minimum game build 642695). It attaches to the `Game` prefab, injects 23 timing markers into the Unity `PlayerLoop`, instruments selected ONI methods with Harmony, and writes Schema-3 CSV and text diagnostics to `<Personal>/Klei/OxygenNotIncluded/OniProfiler`.

Read the documentation in this order:

1. [README](Overview.md): purpose, hotkey, toolbar modes, output folder, and core caveats.
2. [Getting Started](Getting-started.md): five-minute walkthrough for opening the overlay, taking a baseline vs deep-probe capture, and verifying output files.
3. [Architecture](Architecture.drawio) (`00 System Overview`): full in-process component boundaries, external mod interfaces, storage artifacts, and clickable links to all detail tabs.
4. [Operation](Operation.md): PLib configuration thresholds, window/input behavior, failure symptoms, and manual recovery.
5. [Measurements](Measurements.md): PlayerLoop phase boundaries, per-frame execution order, timing/allocation/GC/census semantics, and attribution leads.
6. [Captures](Captures.md): Schema-3 Main CSV (515 columns) and Spike CSV (251 columns), report grading, and integrity traps.
7. [Markers](Markers.md) and [Validation](Validation.md): optional external marker API and controlled validation workflow.
8. [Development](Development.md) and [Change Guide](Change-guide.md): build/ILRepack packaging, internal dependency cycles, fragile areas, and where to edit for each change goal.

## Document Map

| Document | Scope |
|---|---|
| [README](Overview.md) | Concise product summary, hotkey, toolbar actions, storage path, and issue-reporting guidance. |
| [Getting Started](Getting-started.md) | Step-by-step installation, first baseline capture, deep-probe comparison, and file verification. |
| [Operation](Operation.md) | PLib options table, window sizing/input blocking, failure symptoms, and manual recovery procedures. |
| [Measurements](Measurements.md) | PlayerLoop phases, `OnFrameEnd` order, 33 `TimingKey` targets, GC/census sensors, and attribution leads. |
| [Captures](Captures.md) | Schema-3 file inventory, column semantics, `CaptureDataQualityValidator` rules, and analysis thresholds. |
| [Markers](Markers.md) | Public `OniProfiler.CustomProfilerMarkers` static facade, capacity limits, and label formatting. |
| [Validation](Validation.md) | External `ProfilerValidationLoad` companion boundary, 32-check validation gate, and known ordering races. |
| [Development](Development.md) | MSBuild `.csproj` and `ILRepack.targets`, dependencies, 4 internal cycles, version history, and external test limits. |
| [Change Guide](Change-guide.md) | File-and-function edit map, coupled schema edits, fragile traps, and verification checklists. |
| [Architecture](Architecture.drawio) | 10 dark-mode interactive pages linked bidirectionally from `00 System Overview`, covering all 37 C# source files. |

## Architecture Diagram Coverage and Kind Justification

Every page in [Architecture](Architecture.drawio) uses a layout matched to its engineering subject rather than a repeated grid. Named layers separate boundaries, connections, components, and navigation; every code box and edge carries exact source file and line citations in its tooltip.

| Tab | Page | Diagram Kind | Why This Kind Explains the Subject Best |
|---|---|---|---|
| `00` | `00 System Overview` | Nested In-Process System Map | Shows the ONI host process boundary, optional external mods (PLib, FastTrack, `ProfilerValidationLoad`, external marker callers), 9 clickable internal subsystems, and local filesystem/PlayerPrefs persistence in one map. |
| `01` | `01 Frame & PlayerLoop Timeline` | Horizontal Timing Band + Vertical Sequence | Pairs the horizontal Unity `PlayerLoop` execution order (8 top-level phases, 3 `Update` sub-phases, `OniFrameEnd`) with the exact 10-step `OnFrameEnd` call sequence, early-return guards, and prior-frame `OniProfilerSelf` offset. |
| `02` | `02 Timing Probes & Attribution` | Three-Track Instrumentation Hub | Separates the 3 independent instrumentation pipelines (System Detail + FastTrack, Bulk Update + StartCoroutine, and Custom Markers) while showing their shared control from `TimingPatchManager` and convergence into `ModDetector`. |
| `03` | `03 Memory, GC & Entity Census` | Dual-Column Sensor Data Flow | Contrasts the two 0.5-second throttled sensor pipelines side by side (`GCMonitor` -> `GCData` vs `EntityCensus` + `NavTypeBreakdown` -> `EntityCensusData`) with every guard and `-1` sentinel path visible. |
| `04` | `04 Spike Detection & Residual Analysis` | Ring-Buffer Topology + Decision Tree | Shows the 50-slot pooled `SpikeEvent` ring and 4096-slot 60-second rate ring alongside the 3-gate `SpikeAnalysis.TryGetUnaccountedMs` residual decision cascade and `SpikePanel` rendering rules. |
| `05` | `05 Recording Lifecycle & Storage` | Lifecycle State Machine + Artifact Topology | Maps `RecordingLifecycleState` transitions (including transient `Failed` -> `Finalizing` -> `Degraded` and post-freeze `WriteSessionInfo`) above the Schema-3 CSV, session, report, dump, and `PlayerPrefs` storage tree. |
| `06` | `06 Analysis & Validation Decisions` | Parallel Grading Decision Trees | Places the `CaptureAnalysisReporter` PASS/WARN/FAIL cascade beside the 32-check `ControlledValidationReporter` gate so shared `CsvTable` / `CaptureDataQualityValidator` dependencies and distinct failure/skip rules are directly comparable. |
| `07` | `07 UI Layout, Alerts & Input Routing` | UI Wireframe Map + 4-Layer Input Funnel | Aligns the IMGUI window sections (`TimingBarRenderer`, `AlertPanel`, `SpikePanel`, resize grip) with the 4-layer Harmony + Canvas + IMGUI input interception funnel and `BackQuote` toggle path. |
| `08` | `08 Failure Modes & Threading` | Thread-Ownership Swimlanes + Fault Matrix | Isolates the 3 synchronization domains (Unity main thread, FastTrack `Interlocked` worker, external `lock (sync)` callers) above the 5 fault-isolation paths (`Game_OnPrefabInit_Patch`, `SchedulerHealth`, `FailClosed`, `TryGetRecorderIssue` blind spot, validation cleanup). |
| `09` | `09 Dependencies, Cycles & Build` | Layered Dependency Graph + Build Pipeline | Makes all 4 internal dependency cycles immediately visible in orange while pairing them with the staged `net48` MSBuild -> Release `ILRepack` -> `CleanSystemShims` -> mod-folder packaging flow and configuration history. |


## Build and data boundaries

The implementation at `1897b7e` has 37 C# files. The build uses `OniProfiler.csproj` and `ILRepack.targets`. The manifests are `mod.yaml` and `mod_info.yaml`. Version `8cf57cc` predates the optional support button. Both revisions use the same measurement code.

The profiler runs in the game process. The configuration and capture files are local. Opening a support link is a separate user action. A report contains timing observations and attribution leads. Reproduction under controlled conditions is necessary to distinguish a correlated mod from a cause.
