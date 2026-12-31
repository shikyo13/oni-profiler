# OniProfiler Measurement Architecture

See [Architecture](Architecture.drawio) Tabs `01 Frame & PlayerLoop Timeline`, `02 Timing Probes & Attribution`, `03 Memory, GC & Entity Census`, `04 Spike Detection & Residual Analysis`, and `08 Failure Modes & Threading` for visual diagrams of these pipelines.

## Frame Boundaries and Harmony Targets

`Game_OnPrefabInit_Patch` attaches `ProfilerOverlay` to the `Game` prefab (`Core/Game_OnPrefabInit_Patch.cs:12-17`). Opening the overlay registers `OnFrameEnd`, applies Harmony patches under instance ID `"OniProfiler.Timing"`, injects Unity `PlayerLoop` markers, and scans other Harmony patch owners (`UI/ProfilerOverlay.cs:325-355`).

`TimingPatchManager` manages 33 `TimingKey` entries (`Timing/TimingKey.cs:9-45`; `Timing/TimingPatchManager.cs:88-127,224-311,467-534`):

- **2 always-on targets**: `Game.Update` (`TimingPrefix_GameUpdate` at priority 800 + `Finalizer_GameUpdate`) and `Game.LateUpdate` (prefix 800 + finalizer 0).
- **26 base System Detail methods covering 27 keys** (when `EnableSystemDetail` is enabled): `ConduitFlow.Sim200ms` is patched once and dispatched to `GasConduit` vs `LiquidConduit` by instance comparison in `SystemPatches.Postfix_Conduit` (`Timing/SystemPatches.cs:191-211`). `TryPatchPathProber` prefers `PathProber.Run(Navigator, List<int>)` and falls back to `PathProber.UpdateProbe()` (`Timing/TimingPatchManager.cs:467-485`). All `Postfix_*` endpoints are installed as Harmony **finalizers** so timing completes even if a patched game method throws (`Timing/SystemPatches.cs:37`).
- **2 optional FastTrack targets**: when `PeterHan.FastTrack.FastTrackMod` is present, `ApplyAsyncPatches` patches `AsyncPathProber+WorkOrder.Execute` (`PathProbe_Async`) and `PeterHan.FastTrack.SensorPatches.FastGroupProber.Update` (`GroupProberRebuild`) (`Timing/TimingPatchManager.cs:487-496`).
- **1 self-timed key**: `OniProfilerSelf`, recorded directly via `FrameTimings.StopTiming` without Harmony.
- **1 unsupported key**: `PathfindingUpdate` always reports `"No verified ONI method target"` (`Timing/TimingPatchManager.cs:234-239`).

## Unity PlayerLoop Injection and `OnFrameEnd` Order

`PlayerLoopTimings.Inject` wraps 8 top-level Unity phases (`TimeUpdate`, `Initialization`, `EarlyUpdate`, `FixedUpdate`, `PreUpdate`, `Update`, `PreLateUpdate`, `PostLateUpdate`) and 3 `Update` sub-phases (`ScriptRunBehaviourUpdate`, `DirectorUpdate`, `ScriptRunDelayedTasks`) with begin/end marker structs, and appends `OniFrameEnd` at the tail of `PostLateUpdate` (23 marker structs total, `Timing/PlayerLoopTimings.cs:135-248,471-697`). Only phases observed in `currentPhaseEpoch` enter the committed snapshot; repeated runs of a phase within one epoch overwrite its previous duration. An unhandled exception inside the callback sets `Faulted` and clears `frameEndCallback`; `finally` always calls `AdvancePhaseEpoch()` (`Timing/PlayerLoopTimings.cs:386-423`). Removal strips only OniProfiler's 23 marker types (`Timing/PlayerLoopTimings.cs:708-760`).

`UI/ProfilerOverlay.cs:264-322` executes per frame end in this exact order:

1. **Visibility & transition guards**: Returns early if `Instance == null || !IsVisible`. If `suppressNextFrameAfterReset` is set, clears the flag, resets runtime counters while preserving `lastLateUpdateEndTs`, records `lastFrameEndTs`, and returns to discard the mixed transition frame.
2. **Elapsed frame interval**: Computes `Stopwatch` delta since `lastFrameEndTs` (falling back to `Time.unscaledDeltaTime * 1000` on the first frame), while keeping `UnityUnscaledDeltaMs` separately.
3. **GC & Gen2 window**: `GCMonitor.Update()` samples heap/GC counters and calls `FrameTimings.Instance.RecordGen2CollectionCountWindowEnd(gen2)`.
4. **Atomic timing drain**: `FrameTimings.Instance.RecordFrameEnd(elapsedMs)` drains `currentTicks`, `currentCallCounts`, `currentAllocBytes`, and `currentAllocationObservationCounts` via `Interlocked.Exchange`, advances `currentFrameId`, and refreshes display statistics every `0.25 s`.
5. **Attribution & phase commits**: Calls `BulkUpdateTimings.CommitFrame()`, `CoroutineTimings.CommitFrame()`, `CustomMarkerTimings.CommitFrame()`, and `PlayerLoopTimings.CommitFrame()` (which returns immediately because `InvokeFrameEndCallback` already committed the current epoch).
6. **Spike detection, census, and recording**: Calls `SpikeTracker.CheckFrame(...)`, then `EntityCensus.Update()` (0.5 s throttle), then `DataRecorder.RecordFrame(deltaTime)`. If a timed capture has `RemainingSeconds <= 0f`, marks `recordingStopExpected = true`, invokes `OnRecordingFinalizing(true)` for validation captures, and calls `DataRecorder.Tick()`.
7. **Error queue & self-overhead `finally`**: Catches exceptions into `QueueFailure` (drained on the next `Update()` via `FailClosed`). In `finally`, `RecordSelfOverhead(startTs)` charges `TimingKey.OniProfilerSelf`. Because this runs after step 4 drained `currentTicks` (and `OnGUI` also charges in its `finally`), `OniProfilerSelf` always lands in the **next** frame's snapshot and does not isolate per-call Harmony dispatch overhead.

## Measurement Semantics and Caveats

- **Atomic counters & worker threads (`Timing/FrameTimings.cs:146-179,226-290`)**: `StopTiming` uses separate `Interlocked.Add` and `Interlocked.Increment` calls; a concurrent `PathProbe_Async` worker call can split ticks and call count across a frame-end drain boundary. An idle key records zero calls and adds no average/min/max sample; an active zero-ms measurement retains its call count.
- **Additive vs overlapping keys (`Timing/TimingKey.cs:47-64`; `Timing/SystemPatches.cs:138-184`)**: `PathProbe_Async` is marked `AsyncWorkerNonAdditive` and excluded from main-thread contributor sums and per-system allocations. Patched method timings are inclusive, so nested targets overlap and must not be summed. `GameUpdateGapMs` (prior `Game.LateUpdate` end to current `Game.Update` start) overlaps the frame cycle and is non-additive.
- **Spike ring & residual (`Timing/SpikeTracker.cs:81-265`; `Timing/SpikeAnalysis.cs:7-70`)**: `SpikeTracker` reuses 50 pre-allocated array slots (holding a `SpikeEvent` copy across 50 later spikes mutates its arrays in place) and tracks spike rate in a 4096-slot 60-second ring. `TryGetUnaccountedMs` requires all 8 top-level `LoopPhase` values to be observed and rejects sums exceeding `TotalMs + max(1.0 ms, TotalMs * 0.05)`; otherwise it floors `TotalMs - measuredMs` at `0.0`. Residual time includes waits, VSync/frame limiting, render/present, native work, OS scheduling, and unmeasured callbacks.
- **Memory & GC (`Memory/GCMonitor.cs:77-257`; `Memory/GCData.cs:3-55`)**: Startup probes `GC.GetAllocatedBytesForCurrentThread()` using a 4096-byte sink (`delta >= 4096` required). Managed heap is sampled at most once per `0.5 s` (`HeapSizeMB` divides by `1048576`). `gen2Intervals` is a 10-slot ring averaging intervals between observations with positive Gen2 delta; multiple collections in one frame count as one observation, and collection counts cannot measure GC pause duration.
- **Entity census (`Census/EntityCensus.cs:32-109`; `Census/EntityCensusData.cs:5-40`; `Census/NavTypeBreakdown.cs:8-36`)**: Updates at most every `0.5 s`. Unavailable counts use `-1`. Any null `MinionIdentity` or missing `Navigator` causes `TryCountFlyers` to return `false`, leaving both `JetSuitCount` and `NonHoverDupeCount` at `-1`. `GetSolidConduitCount` returns `-1` if `flow` or `solidSoaField` is null, but returns `0` when the reflected `soaInfo` value is null.

## Attribution Leads

- **Bulk `MonoBehaviour.Update()` (`Timing/BulkUpdateTimings.cs:46,96-260,614-630`)**: Scans loaded non-engine assemblies (skipping self, `Assembly-CSharp*`, `mscorlib`, `PLib`, `System*`, `Unity*`, `Mono*`, `0Harmony*`, `Newtonsoft*`, `Microsoft*`) for declared parameterless `Update()` methods, brackets each with verified `Priority.First` prefix + `Priority.Last` postfix/finalizer, and ranks the top 5 methods and owners over `0.01 ms` using SHA-256 `~24HEX` stable labels. Equal-priority patches and work outside `Update()` may fall outside the bracket.
- **Coroutines (`Timing/CoroutineTimings.cs:62-79,127-314`)**: Installs verified `Priority.Last` postfixes on the 3 `MonoBehaviour.StartCoroutine` overloads (`IEnumerator`, `string`, `string, object`) and records successful starts (`__result != null`). A shared `512`-entry routine cache survives `Reset()`; entries beyond capacity or null results increment `FrameDroppedCount`.
- **Harmony owners (`Timing/ModDetector.cs:25-185,360-367`)**: Scans prefixes, postfixes, transpilers, and finalizers on all timed methods, filters out `SystemPatches`, `BulkUpdateTimings`, and `CoroutineTimings`, sorts labels ordinally, maps `LiquidConduit` to `GasConduit`, and ranks top-5 spike targets (`>= 0.01 ms`) while excluding wrapper keys (`GameUpdate`, `GameLateUpdate`, `BrainAdvance`, `SMRender`, `SMRenderEveryTick`, `GlobalLateUpdate`, `KCompSpawnUpdate`). Presence shows a mod patches the target, not per-owner execution time.

## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Operation](Operation.md) | [Captures](Captures.md) | [Markers](Markers.md)


## Timing and memory interpretation

A valid `StopTiming` adds the nonnegative elapsed ticks to one key and increments the call count. It does not compute general self time by subtracting children. Nested keys may include the same interval, and worker activity can overlap the main thread. Frame samples and end-of-window counter reads are observations at boundaries. They do not provide a complete call tree. See `Timing/FrameTimings.cs:151-160,226-290`.

A heap change measures the difference between sampled sizes. Collection counters measure how many collections occurred in the observed window. Neither value is cumulative allocation or time spent paused. When supported, the allocation metric uses the reading thread's allocated-byte counter and clamps negative deltas to zero. Other threads and work between differently placed probes can produce a different picture. See `Memory/GCMonitor.cs:77-257`.
