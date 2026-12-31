# OniProfiler Custom Marker API

External mods can emit custom per-frame timings and numeric counters through the static facade `OniProfiler.CustomProfilerMarkers` (`CustomProfilerMarkers.cs:5-28`), forwarding under `lock (sync)` to `Timing/CustomMarkerTimings.cs:11-464`. See [Architecture](Architecture.drawio) Tabs `02 Timing Probes & Attribution` and `08 Failure Modes & Threading`.

External consumers (such as the separate `oni-duplicant-status-bar` mod) can bind these members via reflection so they continue operating when OniProfiler is absent.

## Public Surface

| Member | Behavior |
|---|---|
| `bool IsEnabled` | Returns `DataRecorder.IsRecording`. Opening the overlay without active recording does not enable custom markers (`CustomProfilerMarkers.cs:7`; `Timing/CustomMarkerTimings.cs:126`). |
| `long Begin(string owner, string marker)` | Returns an opaque positive token (`1..long.MaxValue`) or `0` when recording is inactive, arguments are blank, or the active-timing limit is reached (`Timing/CustomMarkerTimings.cs:164-186`). |
| `void End(string owner, string marker, long timingToken)` | Consumes `timingToken`, verifies recording generation and ordinal `(owner, marker)` match, and adds elapsed ms to the ending frame (`Timing/CustomMarkerTimings.cs:188-232`). |
| `void Increment(string owner, string marker, double amount = 1.0)` | Forwards directly to `AddValue(owner, marker, amount)` (`CustomProfilerMarkers.cs:19-22`). |
| `void AddValue(string owner, string marker, double value)` | Adds any finite signed double (including `0.0`) to the frame counter; rejects blank keys, `NaN`, and `Infinity` (`Timing/CustomMarkerTimings.cs:234-266`). |

## Thread Safety, Token Rules, and Capacity Caps

- **Double-checked recording lock**: `Begin`, `End`, and `AddValue` check `IsEnabled` before entering `lock (sync)` and re-check via `RefreshRecordingStateLocked()` inside the lock. `DataRecorder.RecordingStopped` clears `activeTimings` and `current`; starting a new recording increments `recordingGeneration`, preventing stale tokens from carrying over across sessions (`Timing/CustomMarkerTimings.cs:118-123,382-417`).
- **Early token removal trap**: `End()` removes `timingToken` from `activeTimings` **before** checking `token.Generation`, `token.Key`, and `IsValid(...)` (`Timing/CustomMarkerTimings.cs:198-206`). A mismatched `End` call consumes and discards the token permanently while incrementing `currentTimingDroppedCount`.
- **Hard capacity limits**:
  - `1024` concurrent active timings (`MaxActiveTimings`, `Timing/CustomMarkerTimings.cs:84`).
  - `128` distinct `(owner, marker)` keys per frame (`MaxMarkersPerFrame`, `Timing/CustomMarkerTimings.cs:82`).
  - `256` cached formatted labels (`MaxCachedLabels`, `Timing/CustomMarkerTimings.cs:86`). `labelCache` **survives `Reset()` and recording stops** (`Timing/CustomMarkerTimings.cs:288-305,405-417`). Keys exceeding the cache drop silently into `DroppedCount` even after a successful `Begin`.
- **Vocabulary guidance**: Keep `(owner, marker)` to a small fixed set of constant operation names. Embedding entity IDs or player names both exhausts the 256-label cache and leaks data into capture CSVs.

## Formatting and Export

`CommitFrame()` (`Timing/CustomMarkerTimings.cs:268-379`) publishes `TimingObservedCount`, `TimingDroppedCount`, `CounterObservedCount`, `CounterDroppedCount`, `TimingTop5`, and `CounterTop5`:

- Timings `<= 0.0001 ms` and counters with `|value| <= 0.0001` are omitted from top lists.
- Top 5 entries are ranked by `Math.Abs(value)` and formatted to 3 decimal places (`F3`, invariant culture) as `label:value|...`.
- Labels are capped at 128 characters (each readable part capped at 64 characters before total length limit), with delimiters (`, | : ; =` and control chars) replaced by `_`, followed by `~` and a 24-hex SHA-256 hash of the full `(owner, marker)` identity (`Timing/CustomMarkerTimings.cs:432-462`).
- Main CSV records observed and dropped totals per interval; Spike CSV records both counts and `CustomTimingTop5` / `CustomCounterTop5` for spike frames (`Recording/DataRecorder.cs:650-680,809-821`). Absence from a top-5 list does not prove an operation did not execute.

## Related Documentation

[Documentation Index](index.md) | [Architecture](Architecture.drawio) | [Measurements](Measurements.md) | [Captures](Captures.md)
