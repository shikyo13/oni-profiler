using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KMod;
using OniProfiler.Census;
using OniProfiler.Core;
using OniProfiler.Memory;
using OniProfiler.Recording;
using OniProfiler.Timing;
using UnityEngine;
using StrictCsvTable = OniProfiler.Reporting.CsvTable;

namespace OniProfiler.Reporting
{
	public static class AttributionReporter
	{
		public static string LastReportPath { get; private set; }

		public static string WriteReport(string reason = null)
		{
			LastReportPath = null;
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				string captureId = DataRecorder.LastCaptureId;
				string text2 = ReportFileWriter.Write(outputDirectory, "profiler_report", captureId,
					BuildReport(captureId, reason));
				LastReportPath = text2;
				Debug.Log((object)("[OniProfiler] Mod attribution report written: " + text2));
				return text2;
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to write mod attribution report: " + ex.Message));
				return null;
			}
		}

		private static string BuildReport(string captureId, string reason)
		{
			FrameTimings instance = FrameTimings.Instance;
			GCData current = GCMonitor.Current;
			EntityCensusData current2 = EntityCensus.Current;
			SpikeEvent? lastSpike = SpikeTracker.GetLastSpike();
			StringBuilder stringBuilder = new StringBuilder(4096);
			stringBuilder.AppendLine("OniProfiler Mod Attribution Report");
			stringBuilder.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			stringBuilder.AppendLine("Capture ID: " + ValueOrNone(captureId));
			if (!string.IsNullOrEmpty(reason))
			{
				stringBuilder.AppendLine("Reason: " + reason);
			}
			stringBuilder.AppendLine("Game: " + Application.version);
			GameClock instance2 = GameClock.Instance;
			stringBuilder.AppendLine($"Cycle: {((instance2 != null) ? instance2.GetCycle() : 0)}");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Capture artifacts");
			stringBuilder.AppendLine("Main CSV: " + ValueOrNone(DataRecorder.LastCsvPath));
			stringBuilder.AppendLine("Spike CSV: " + ValueOrNone(DataRecorder.LastSpikeCsvPath));
			stringBuilder.AppendLine("Session info: " + ValueOrNone(DataRecorder.LastSessionInfoPath));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Evidence scope");
			stringBuilder.AppendLine("This is not a full call-stack profiler. It reports live OniProfiler timings, Harmony patch owners on timed systems, GC state, and entity counts.");
			stringBuilder.AppendLine("Deep attribution disabled by default: detailed ONI systems, bulk MonoBehaviour.Update owners, observed StartCoroutine calls, and supported allocation estimates are collected only when their overlay checkboxes are enabled during the run.");
			stringBuilder.AppendLine("Harmony attribution means a mod patches that measured method. Bulk Update() attribution means an assembly spent measured time in Update() this frame. Treat both as leads, not final proof of whole-mod cost.");
			stringBuilder.AppendLine("Patched-method timings are inclusive. Parent and nested system rows can overlap and must not be summed as independent frame cost.");
			stringBuilder.AppendLine("Profiler self overhead measures OniProfiler frame-end bookkeeping and visible overlay drawing. It does not fully isolate Harmony dispatch overhead inside every patched game method.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Current frame");
			stringBuilder.AppendLine($"Frame cycle: {instance.GetCurrentFrameCycleMs():F1}ms");
			stringBuilder.AppendLine($"FPS: {instance.GetDisplayFps():F1}");
			stringBuilder.AppendLine($"Spikes/min: {SpikeTracker.SpikesPerMinute}");
			stringBuilder.AppendLine("Profiler self: " + FormatCurrentTiming(instance, TimingKey.OniProfilerSelf));
			stringBuilder.AppendLine($"Heap: {current.HeapSizeMB:F1} MB (sample age {current.HeapSampleAgeSeconds:F2}s)");
			stringBuilder.AppendLine("Main-thread alloc rate: " + (current.AllocationRateAvailable ? $"{current.AllocationRateKBps:F0} KB/s" : GCMonitor.AllocationCounterStatus));
			stringBuilder.AppendLine("GC collection-count deltas at the latest frame sample: " +
				(current.CollectionCountDeltasAvailable ? $"{current.Gen0CollectionCountDelta}/{current.Gen1CollectionCountDelta}/{current.Gen2CollectionCountDelta}" : "unavailable"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Current probe requests and verified installation");
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			stringBuilder.AppendLine($"System Detail: requested={currentProbeSettings.EnableSystemDetail}, verified methods={TimingPatchManager.SystemDetailPatchedMethodCount}");
			stringBuilder.AppendLine($"Bulk Update: requested={currentProbeSettings.EnableBulkUpdateAttribution}, verified methods={BulkUpdateTimings.PatchCount}, active={BulkUpdateTimings.IsEnabled}");
			stringBuilder.AppendLine($"Coroutines: requested={currentProbeSettings.EnableCoroutineAttribution}, verified overloads={CoroutineTimings.PatchCount}/3, active={CoroutineTimings.IsEnabled}");
			stringBuilder.AppendLine("Allocations: requested=" + currentProbeSettings.EnablePerSystemAllocationTracking + ", counter=" + GCMonitor.AllocationCounterStatus);
			stringBuilder.AppendLine("PlayerLoop dump: " + (currentProbeSettings.DumpPlayerLoopOnOpen ? "enabled" : "disabled"));
			stringBuilder.AppendLine($"All timed Harmony methods: {TimingPatchManager.PatchedMethodCount}");
			stringBuilder.AppendLine($"Available PlayerLoop phases: {PlayerLoopTimings.AvailablePhaseCount}/{(int)LoopPhase.COUNT}");
			stringBuilder.AppendLine();
			AppendProfilerOverheadSummary(stringBuilder);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Entity census");
			stringBuilder.AppendLine("Dupes: " + FormatOptionalCount(current2.DupeCount));
			stringBuilder.AppendLine("Non-dupe brains: " + FormatOptionalCount(current2.NonDupeBrainCount));
			stringBuilder.AppendLine("Pickupables: " + FormatOptionalCount(current2.PickupableCount));
			stringBuilder.AppendLine("Buildings: " + FormatOptionalCount(current2.BuildingCount));
			stringBuilder.AppendLine("Gas pipes: " + FormatOptionalCount(current2.GasPipeSegments));
			stringBuilder.AppendLine("Liquid pipes: " + FormatOptionalCount(current2.LiquidPipeSegments));
			stringBuilder.AppendLine("Conveyors: " + FormatOptionalCount(current2.ConveyorSegments));
			stringBuilder.AppendLine("Jet Suit flyers: " + FormatOptionalCount(current2.JetSuitCount));
			stringBuilder.AppendLine("Non-hover dupes: " + FormatOptionalCount(current2.NonHoverDupeCount));
			stringBuilder.AppendLine("Sim200ms subscribers: " + FormatOptionalCount(current2.Sim200msSubscribers));
			stringBuilder.AppendLine("Sim1000ms subscribers: " + FormatOptionalCount(current2.Sim1000msSubscribers));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Last spike");
			if (lastSpike.HasValue)
			{
				SpikeEvent value = lastSpike.Value;
				stringBuilder.AppendLine($"Total: {value.TotalMs:F1}ms");
				stringBuilder.AppendLine($"Unity-reported unscaled delta: {value.UnityUnscaledDeltaMs:F1}ms (may be clamped or frame-shifted; Total is the measured callback interval)");
				stringBuilder.AppendLine("GC collection-count deltas observed at frame sample: " +
					(value.CollectionCountDeltasAvailable ? $"{value.Gen0CollectionCountDelta}/{value.Gen1CollectionCountDelta}/{value.Gen2CollectionCountDelta}" : "unavailable"));
				stringBuilder.AppendLine("Gen2 count delta from Game.Update start to frame sample: " +
					(value.Gen2CollectionCountWindowAvailable ? value.Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample.ToString(CultureInfo.InvariantCulture) : "unavailable"));
				stringBuilder.AppendLine("Prior Game.LateUpdate end to Game.Update start: " + (value.GameUpdateGapAvailable ? $"{value.GameUpdateGapMs:F1}ms (not additive to frame cycle)" : "unavailable"));
				if (SpikeAnalysis.TryGetUnaccountedMs(value, out double unaccountedMs))
				{
					stringBuilder.AppendLine($"Frame interval outside measured top-level PlayerLoop phases: {unaccountedMs:F1}ms");
					stringBuilder.AppendLine("Residual scope includes waits, frame limiting, render/present, native work, OS scheduling, and unmeasured callbacks; it is not unexplained CPU time.");
				}
				else
				{
					stringBuilder.AppendLine("Outside measured top-level PlayerLoop phases: unavailable");
				}
				if (value.BulkAttributionAvailable)
				{
					stringBuilder.AppendLine($"Bulk Update() observed/dropped calls: {value.BulkObservedCalls}/{value.BulkDroppedCalls}");
					stringBuilder.AppendLine("Bulk Update() top 5: " + ValueOrNone(value.BulkTop5));
					stringBuilder.AppendLine("Bulk Update() owners: " + ValueOrNone(value.BulkOwners));
				}
				else
				{
					stringBuilder.AppendLine("Bulk Update() attribution: Deep attribution disabled");
				}
				if (value.CoroutineAttributionAvailable)
				{
					stringBuilder.AppendLine($"Observed/dropped StartCoroutine calls: {value.CoroutineTotal}/{value.CoroutineDroppedStarts}");
					stringBuilder.AppendLine("Coroutine top 5: " + ValueOrNone(value.CoroutineTop5));
				}
				else
				{
					stringBuilder.AppendLine("Coroutine attribution: Deep attribution disabled");
				}
				stringBuilder.AppendLine($"Custom timing markers observed/dropped: {value.CustomTimingObserved}/{value.CustomTimingDropped}; top={ValueOrNone(value.CustomTimingTop5)}");
				stringBuilder.AppendLine($"Custom counter markers observed/dropped: {value.CustomCounterObserved}/{value.CustomCounterDropped}; top={ValueOrNone(value.CustomCounterTop5)}");
				stringBuilder.AppendLine("Harmony patch owners on spike contributors: " + ValueOrNone(value.HarmonyPatchOwners));
			}
			else
			{
				stringBuilder.AppendLine("No spikes captured yet.");
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Harmony patch attribution");
			stringBuilder.AppendLine(ModDetector.GetAllModLabels());
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Bulk Update() attribution");
			if (BulkUpdateTimings.IsEnabled)
			{
				stringBuilder.AppendLine("Top Update() methods: " + ValueOrNone(BulkUpdateTimings.Top5));
				stringBuilder.AppendLine("Top Update() owners: " + ValueOrNone(BulkUpdateTimings.TopOwners));
			}
			else
			{
				stringBuilder.AppendLine("Deep attribution disabled. Enable the Bulk Update overlay checkbox before or during the capture for this data.");
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Active mods");
			AppendActiveMods(stringBuilder);
			return stringBuilder.ToString();
		}

		private static void AppendActiveMods(StringBuilder sb)
		{
			try
			{
				Manager val = Global.Instance?.modManager;
				if (val == null)
				{
					sb.AppendLine("(unavailable)");
					return;
				}
				List<Mod> list = (from m in val.mods
					where m != null && m.IsActive()
					orderby m.title
					select m).ToList();
				if (list.Count == 0)
				{
					sb.AppendLine("(none)");
					return;
				}
				foreach (Mod item in list)
				{
					string text = (string.IsNullOrEmpty(item.title) ? "(untitled)" : item.title);
					string text2 = (string.IsNullOrEmpty(item.staticID) ? "(no staticID)" : item.staticID);
					sb.AppendLine("- " + text + " [" + text2 + "]");
				}
			}
			catch (Exception ex)
			{
				sb.AppendLine("(unavailable: " + ex.Message + ")");
			}
		}

		private static string ValueOrNone(string value)
		{
			if (!string.IsNullOrEmpty(value))
			{
				return value;
			}
			return "(none)";
		}

		private static string FormatOptionalCount(int value)
		{
			return value >= 0 ? value.ToString() : "unavailable";
		}

		private static string FormatCurrentTiming(FrameTimings timings, TimingKey key)
		{
			if (!TimingPatchManager.IsTimingKeyAvailable(key))
			{
				return "unavailable";
			}
			if (!timings.WasObservedThisFrame(key))
			{
				return "installed, not observed in latest completed frame";
			}
			return timings.GetCurrentMs(key).ToString("F3", CultureInfo.InvariantCulture) + "ms";
		}

		private static void AppendProfilerOverheadSummary(StringBuilder sb)
		{
			sb.AppendLine("Profiler overhead summary");
			sb.AppendLine("Scope: OniProfiler frame-end bookkeeping and visible overlay drawing. This does not fully isolate Harmony dispatch overhead inside every patched game method.");
			string lastCsvPath = DataRecorder.LastCsvPath;
			if (string.IsNullOrEmpty(lastCsvPath) || !File.Exists(lastCsvPath))
			{
				sb.AppendLine("Recorded CSV: (none)");
				return;
			}
			try
			{
				StrictCsvTable csvTable = StrictCsvTable.Load(lastCsvPath);
				if (!csvTable.HasColumn("OniProfilerSelf_ms_avg") || !csvTable.HasColumn("OniProfilerSelf_ms_max"))
				{
					sb.AppendLine("OniProfilerSelf columns: missing from this capture");
					return;
				}
				double? num = csvTable.WeightedAverage("OniProfilerSelf_ms_avg", "OniProfilerSelf_samples");
				double? num2 = csvTable.MaxDouble("OniProfilerSelf_ms_max");
				sb.AppendLine($"Main CSV rows: {csvTable.RowCount}");
				sb.AppendLine("OniProfiler self avg: " + FormatMilliseconds(num));
				sb.AppendLine("OniProfiler self interval max: " + FormatMilliseconds(num2));
				if (num2.HasValue && num2.Value >= 8.0)
				{
					sb.AppendLine("Overhead warning: profiler self overhead crossed 8ms. Use deep probes only for short captures.");
				}
				else if (num2.HasValue && num2.Value >= 2.0)
				{
					sb.AppendLine("Overhead note: profiler self overhead crossed 2ms. Interpret deep-probe captures with care.");
				}
			}
			catch (Exception ex)
			{
				sb.AppendLine("Overhead summary unavailable: " + ex.Message);
			}
		}

		private static string FormatMilliseconds(double? value)
		{
			return value.HasValue ? value.Value.ToString("F3", CultureInfo.InvariantCulture) + "ms" : "unavailable";
		}
	}
}
