# Getting Started with OniProfiler

This guide provides a five-minute path from build and installation to taking a clean baseline capture and diagnosing a slowdown.

## 1. Prerequisites and Build

- Oxygen Not Included build `642695` or newer (`mod_info.yaml:1-2`).
- Windows .NET SDK with the `.NET Framework 4.8` targeting pack (for building from source).
- Environment variable `ONI_MANAGED` or MSBuild property `-p:GameManaged="..."` pointing to ONI's `OxygenNotIncluded_Data/Managed` directory (`OniProfiler.csproj:16-18`).

Build a Release assembly (runs `ILRepack` to merge `PLib` into `OniProfiler.dll` with `Internalize="true"` and runs `CleanSystemShims` to remove `System.*.dll`):

```powershell
dotnet build OniProfiler.csproj -c Release -p:GameManaged="<path-to-ONI-Managed>"
```

Copy `bin/Release/OniProfiler.dll`, `mod.yaml`, and `mod_info.yaml` into the local ONI mods directory, then enable **OniProfiler** in the ONI Mods menu.

## 2. Open the Overlay and Verify Health

1. Load a colony save. `Game_OnPrefabInit_Patch` attaches `ProfilerOverlay` to the `Game` object (`Core/Game_OnPrefabInit_Patch.cs:12-17`).
2. Press backquote (`` ` ``) to toggle the overlay (`Core/OniProfilerMod.cs:23-24`).
3. Confirm in the **Recorded Stats** section that `Scheduler: healthy` appears within 2 seconds (`UI/ProfilerOverlay.cs:1095-1112`). If it reads `unhealthy` or `stale`, hide and reopen the overlay, then inspect `Player.log`.

## 3. Baseline Capture First, Deep Probes Second

All five deep probes (`System Detail`, `Bulk Update`, `Coroutines`, `Allocations`, `Loop Dump`) default to off (`Config/OniProfilerOptions.cs:48-67`).

1. **Baseline capture**: Leave all deep probes unchecked and click **Capture 60s**. This records low-overhead frame intervals, `Game.Update`, `Game.LateUpdate`, `PlayerLoop` phases, GC collection-count deltas, and colony entity census counts.
2. **Focused follow-up**: Enable only the probe needed for the hypothesis (for example, `System Detail` for ONI simulation/AI/rendering breakdown, or `Bulk Update` for mod `MonoBehaviour.Update()` leads) and run another short **Capture 60s**.
3. Toggling a probe checkbox mid-session flushes the current CSV interval, hot-patches only the changed subsystem, rescans `ModDetector`, resets live histories, and discards one transition frame (`UI/ProfilerOverlay.cs:748-757`). Runtime checkbox toggles do **not** overwrite PLib JSON settings.
4. Disable deep probes or press `` ` `` to hide the overlay when finished so timing hooks are removed cleanly (`UI/ProfilerOverlay.cs:375-394`).

## 4. Inspect Output Artifacts

Open `<Personal>/Klei/OxygenNotIncluded/OniProfiler` (`Core/ProfilerPaths.cs:8-11`) and check:

1. `profiler_<CaptureId>.txt`: confirm `Capture_State: Completed` and `Degradation_Count: 0` (`Recording/DataRecorder.cs:545-601`). Do not rely solely on the overlay status bar, which currently misses recorder degradations (`UI/ProfilerOverlay.cs:1114-1135`).
2. `profiler_analysis_<timestamp>_<CaptureId>.txt`: check `Contract: PASS`, `Verdict: PASS/WARN/FAIL`, duration, `OniProfilerSelf` overhead, and top attribution leads (`Reporting/CaptureAnalysisReporter.cs:123-189`).
3. `profiler_report_<timestamp>_<CaptureId>.txt`: review active mods, Harmony patch owners, and last spike context (`Reporting/AttributionReporter.cs:43-201`).
4. `profiler_<CaptureId>.csv` (515 columns) and `profiler_<CaptureId>_spikes.csv` (251 columns): inspect raw per-second intervals and individual spike frames (`Recording/DataRecorder.cs:623-681`).

## Next Steps

- System map and clickable subsystem diagrams: [Architecture](Architecture.drawio) (`00 System Overview`)
- Full settings and failure recovery table: [Operation](Operation.md)
- Detailed CSV schema and validator rules: [Captures](Captures.md)
- Where to edit code safely: [Change Guide](Change-guide.md)
- Back to overview: [README](Overview.md) | [Documentation Index](index.md)
