# OniProfiler Operation

## Configuration

The PLib options class uses JSON properties. Limits and defaults come from `Config/OniProfilerOptions.cs:8-67`. Display history applies an additional runtime clamp at `Timing/FrameTimings.cs:337-354`.

| Setting | Default | Range and Behavior |
|---|---|---|
| `HistoryDepth` | `300` | `60` to `600` completed frames. Changing depth reallocates and clears live history (`Timing/FrameTimings.cs:339-353`). |
| `FrameTimeAlertMs` | `33 ms` | `16` to `100 ms`, compared against display frame cycle when display FPS `> 0` (`UI/AlertPanel.cs:45-55`). |
| `SimTickAlertMs` | `12 ms` | `5` to `50 ms`, evaluated only when `Sim200ms` is available and observed (`calls > 0`) (`UI/AlertPanel.cs:56-71`). |
| `DebrisCountAlert` (Pickupables) | `500` | `100` to `5000`, counts all `Pickupable` components including loose and stored items (`UI/AlertPanel.cs:72-81`). |
| `JetSuitAlert` | `8` | `1` to `50`, counts live duplicants with `Navigator.CurrentNavType == NavType.Hover` (`UI/AlertPanel.cs:82-91`). |
| `CritterCountAlert` (Non-Dupe Brains) | `200` | `50` to `1000`, counts `Brains - LiveMinionIdentities` (includes critters and other AI actors) (`UI/AlertPanel.cs:92-101`). |
| `Gen2GCAlert` | `true` | Alerts on positive `Gen2CollectionCountDelta` when collection-count deltas are available (`UI/AlertPanel.cs:102-112`). |
| `SpikeThresholdMs` | `33 ms` | `16` to `200 ms`. Individual measured frame intervals must strictly exceed this value (`Timing/SpikeTracker.cs:119`). Overridden to `35 ms` during `Validate`. |
| `EnableSystemDetail`, `EnableBulkUpdateAttribution`, `EnableCoroutineAttribution`, `EnablePerSystemAllocationTracking`, `DumpPlayerLoopOnOpen` | `false` | Optional deep probes or PlayerLoop dump. `TimingPatchManager.Normalize` forces `EnablePerSystemAllocationTracking = false` whenever `GCMonitor.ThreadAllocationCounterSupported` is false (`Timing/TimingPatchManager.cs:265-272`). |
| `OpenDiscord` (since `1897b7e`) | Action button | Opens the configured support destination with `Application.OpenURL` on demand (`Config/OniProfilerOptions.cs:69-73`). |

Frame bars use a fixed `16.667 ms` (60 FPS) budget independently of `FrameTimeAlertMs`. The display distinguishes `unavailable`, `installed, not observed`, `idle this frame`, and active measured values (`UI/TimingBarRenderer.cs:76-99,145-194`). In `UI/AlertPanel.cs:113-118`, any unavailable check suppresses the `No alerts` message.

Run a baseline capture with deep probes disabled to minimize measurement overhead, then run a second short capture with only the needed probes enabled. Toggling a probe checkbox in the overlay flushes the current CSV interval, hot-patches only the changed subsystem, rescans `ModDetector`, resets live histories, and discards one transition frame. Runtime probe switches do not persist to the PLib JSON file (`UI/ProfilerOverlay.cs:358-373,703-757`).

## Window and Input Controls

The overlay defaults to `720 x 900` pixels, clamped to screen bounds with a `560 x 420` minimum (`UI/ProfilerOverlay.cs:16-34,853-894`). The top 22-pixel title bar drags the window (position is in-memory only). The `18 x 18` lower-right resize grip persists dimensions to Unity `PlayerPrefs` keys `OniProfiler.WindowWidth` and `OniProfiler.WindowHeight` on mouse release or `CancelResize()` (`UI/ProfilerOverlay.cs:859-865,896-987`).

Input interception operates in four layers (`UI/ProfilerInputBlocker.cs:14-145`; `UI/ProfilerOverlay.cs:1231-1464`; see [Architecture](Architecture.drawio) Tab `07`):

1. **Canvas Raycast Blocker**: A transparent `Image` (`raycastTarget = true`) on a `ScreenSpaceOverlay` Canvas (`sortingOrder = 32767`) synced to `windowRect`.
2. **Physical Mouse Hook (`KInputController.QueueButtonEvent_Internal`, `Priority.First`)**: Marks `physicalMouseRoutingObserved = true`, consumes scrolls inside the window, captures mouse presses inside the window (canceling active game drags and resetting camera drag lock), keeps consuming the matching button release even if the cursor leaves the window, and syncs `key_def.mIsDown`.
3. **Action Handler Hooks (`KInputHandler.HandleKeyDown` / `HandleKeyUp`, `Priority.First`)**: Handles the `ToggleAction` keybind first; routes mouse actions only as a fallback when `!physicalMouseRoutingObserved`.
4. **Drag & IMGUI Consumption (`PointerInputModule.ProcessDrag` + `OnGUI`)**: Suppresses Unity UI drags whose original `pressPosition` was inside the visible window, and consumes IMGUI `MouseDown`, `MouseUp`, `MouseDrag`, and `ScrollWheel` events inside `windowRect`.

## Failure Modes and Manual Recovery

| Symptom | Detection and Program Action | Loss or Risk | Manual Recovery |
|---|---|---|---|
| No overlay appears | `Game_OnPrefabInit_Patch` catches attach errors, clears `frameEndCallback`, and calls `TimingPatchManager.RemovePatches()` (`Core/Game_OnPrefabInit_Patch.cs:19-30`). | No overlay for current colony session. | Verify toggle binding, game build `>= 642695`, and `Player.log` for attachment errors. |
| Scheduler `starting`, `stale`, or `unhealthy` | `RefreshLifecycleStatus()` warns when callback age exceeds `2.0 s` or injection fails (`UI/ProfilerOverlay.cs:1095-1112`). Missing `PostLateUpdate` or `SetPlayerLoop` throw sets `Faulted` (`Timing/PlayerLoopTimings.cs:672-692`). | Frame timings and recording do not advance. | Hide and reopen the overlay; check `Player.log` for conflicting mods modifying Unity `PlayerLoop`; confirm completed frames advance before recording. |
| Overlay disappears unexpectedly | `OnFrameEnd` queues exceptions via `QueueFailure()`; `Update()` or `OnGUI()` invokes `FailClosed()`, hiding the panel, cleaning input, stopping recording, deactivating validation load, and removing patches in four isolated `try/catch` blocks (`UI/ProfilerOverlay.cs:244-262,1157-1229`). | Active recording finalizes early. | Inspect `Player.log` for the failing stage and review saved capture files before reopening. |
| Recording stops early or report is missing | `StartRecording` IO errors set `LifecycleState = Failed`. `WriteRow` main-CSV/flush errors record a fatal degradation and stop recording (`Finalizing -> Degraded`). `WriteSpikeRow` errors close only `spikeWriter` (`Recording/DataRecorder.cs:370-377,825-832,982-991`). Report errors return `null` and log a non-fatal degradation (`Recording/DataRecorder.cs:406-425`). | Partial CSV or missing report; no resume path exists. | Preserve existing files; check free disk space, folder permissions, `profiler_<CaptureId>.txt` `Degradation_*` entries, and `Player.log`; start a fresh capture. |
| Overlay reports success despite capture error | Known defect: `DataRecorder` exposes `LifecycleState`, `IsDegraded`, and `Degradations`, but `UI/ProfilerOverlay.cs:1114-1135` (`TryGetRecorderIssue`) reflects four nonexistent property names (`RecorderHealth`, `HealthStatus`, `Health`, `State`) and always returns `false`. | Degraded or failed captures appear healthy in the overlay UI. | Always verify `profiler_<CaptureId>.txt` (`Capture_State` and `Degradation_Count`) and `Player.log` directly. |
| Validation cleanup warning | `StopControlledValidationWorkload()` logs a warning if `ControlledValidationBridge.SetActive(false)` fails, while still clearing `validationWorkloadActive` and the threshold override (`UI/ProfilerOverlay.cs:1069-1084`). | External validation patch may remain active in the game process. | Restart ONI without `ProfilerValidationLoad` enabled before taking ordinary baseline captures. |

A timed capture stopped early by the user still receives `Capture_State: Completed` if no write or report errors occurred; the early-stop reason is recorded in `profiler_report_*.txt` (`Recording/DataRecorder.cs:405-408,427`).

## Related Documentation

[Documentation Index](index.md) | [Getting Started](Getting-started.md) | [Architecture](Architecture.drawio) | [Measurements](Measurements.md) | [Captures](Captures.md) | [Change Guide](Change-guide.md)
