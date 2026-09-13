using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OniProfiler.Core;
using OniProfiler.Memory;
using OniProfiler.Recording;
using OniProfiler.Timing;
using StrictCsvTable = OniProfiler.Reporting.CsvTable;

namespace OniProfiler.Reporting
{
	public static class CaptureAnalysisReporter
	{
		public static string WriteAnalysisReport(string profilerReportPath, bool wasValidationCapture)
		{
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				string text2 = ReportFileWriter.Write(outputDirectory, "profiler_analysis", DataRecorder.LastCaptureId,
					BuildAnalysisReport(profilerReportPath, wasValidationCapture));
				Debug.Log((object)("[OniProfiler] Capture analysis report written: " + text2));
				return text2;
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to write capture analysis report: " + ex.Message));
				return null;
			}
		}

		private static string BuildAnalysisReport(string profilerReportPath, bool wasValidationCapture)
		{
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			List<string> list3 = new List<string>();
			string lastCsvPath = DataRecorder.LastCsvPath;
			string lastSpikeCsvPath = DataRecorder.LastSpikeCsvPath;
			CaptureDataQualityResult dataQuality = CaptureDataQualityValidator.Validate(lastCsvPath, lastSpikeCsvPath);
			for (int i = 0; i < dataQuality.Issues.Count; i++)
			{
				list.Add("Data quality: " + dataQuality.Issues[i]);
			}
			StrictCsvTable csvTable = LoadCsv(lastCsvPath, list, "Main CSV");
			StrictCsvTable csvTable2 = LoadCsv(lastSpikeCsvPath, list, "Spike CSV");
			int? mainRows = csvTable?.RowCount;
			int? spikeRows = csvTable2?.RowCount;
			double? durationSeconds = csvTable?.SumDouble("IntervalSeconds");
			double? spikeRate = durationSeconds.HasValue && durationSeconds.Value > 0.0 && spikeRows.HasValue
				? spikeRows.Value / (durationSeconds.Value / 60.0) : (double?)null;
			double? frameMaxMs = csvTable?.MaxDouble("FrameMs_max");
			double? profilerSelfAverageMs = csvTable?.WeightedAverage("OniProfilerSelf_ms_avg", "OniProfilerSelf_samples");
			double? profilerSelfMaxMs = csvTable?.MaxDouble("OniProfilerSelf_ms_max");
			double? maxOutsideMeasuredPhasesMs = csvTable2?.MaxDouble("FrameIntervalOutsideMeasuredTopLevelPhases_ms");
			int? gen2SpikeRows = csvTable2?.CountGreaterThan("GC_Gen2_CountDelta", 0.0);
			double? bulkDroppedTotal = csvTable?.SumDouble("BulkUpdateDroppedCalls_total");
			double? coroutineDroppedTotal = csvTable?.SumDouble("CoroutineDroppedStarts_total");
			double? customTimingDroppedTotal = csvTable?.SumDouble("CustomTimingDropped_total");
			double? customCounterDroppedTotal = csvTable?.SumDouble("CustomCounterDropped_total");
			double? customDroppedTotal = customTimingDroppedTotal.HasValue && customCounterDroppedTotal.HasValue
				? customTimingDroppedTotal.Value + customCounterDroppedTotal.Value : (double?)null;
			if (durationSeconds.HasValue && durationSeconds.Value < 10.0)
			{
				list.Add($"Main CSV has too little duration for analysis: {durationSeconds.Value:F3}s");
			}
			if (profilerSelfMaxMs.HasValue && profilerSelfMaxMs.Value >= 8.0)
			{
				list.Add($"OniProfiler self overhead is too high: {profilerSelfMaxMs.Value:F3}ms max");
			}
			else if (profilerSelfMaxMs.HasValue && profilerSelfMaxMs.Value >= 2.0)
			{
				list2.Add($"OniProfiler self overhead is elevated: {profilerSelfMaxMs.Value:F3}ms max");
			}
			if (frameMaxMs.HasValue && frameMaxMs.Value >= 250.0)
			{
				list.Add($"Severe frame stall detected: {frameMaxMs.Value:F3}ms max");
			}
			else if (frameMaxMs.HasValue && frameMaxMs.Value >= 100.0)
			{
				list2.Add($"Large frame stall detected: {frameMaxMs.Value:F3}ms max");
			}
			if (maxOutsideMeasuredPhasesMs.HasValue && maxOutsideMeasuredPhasesMs.Value >= 250.0)
			{
				list.Add($"Severe time outside measured top-level PlayerLoop phases: {maxOutsideMeasuredPhasesMs.Value:F3}ms max");
			}
			else if (maxOutsideMeasuredPhasesMs.HasValue && maxOutsideMeasuredPhasesMs.Value >= 100.0)
			{
				list2.Add($"Large time outside measured top-level PlayerLoop phases: {maxOutsideMeasuredPhasesMs.Value:F3}ms max");
			}
			if (gen2SpikeRows.HasValue && gen2SpikeRows.Value >= 2)
			{
				list2.Add($"Repeated spike rows with a positive Gen2 collection-count delta: {gen2SpikeRows.Value}");
			}
			if (bulkDroppedTotal.GetValueOrDefault() > 0.0 || coroutineDroppedTotal.GetValueOrDefault() > 0.0 || customDroppedTotal.GetValueOrDefault() > 0.0)
			{
				list2.Add($"Attribution records were dropped during the capture: bulk={FormatNumber(bulkDroppedTotal, "F0")}, coroutines={FormatNumber(coroutineDroppedTotal, "F0")}, custom={FormatNumber(customDroppedTotal, "F0")}. Top lists may be incomplete.");
			}
			if (spikeRate.HasValue && spikeRate.Value >= 180.0)
			{
				list.Add($"Spike rate is extremely high: {spikeRate.Value:F1}/min");
			}
			else if (spikeRate.HasValue && spikeRate.Value >= 60.0)
			{
				list2.Add($"Spike rate is high: {spikeRate.Value:F1}/min");
			}
			bool flag = ControlledValidationBridge.IsActive
				|| (csvTable2?.CountContains("BulkUpdateOwners", "ProfilerValidationLoad") ?? 0) > 0
				|| (csvTable2?.CountContains("BulkUpdateTop5", "ProfilerValidationLoadComponent") ?? 0) > 0;
			if (flag && !wasValidationCapture)
			{
				list.Add("ProfilerValidationLoad appeared in a non-validation capture. Disable it for normal gameplay.");
			}
			else if (flag)
			{
				list3.Add("ProfilerValidationLoad appeared because this was a validation capture.");
			}
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			if (currentProbeSettings.EnableSystemDetail || currentProbeSettings.EnableBulkUpdateAttribution || currentProbeSettings.EnableCoroutineAttribution || currentProbeSettings.EnablePerSystemAllocationTracking)
			{
				list3.Add("Deep probes were enabled during this report. Use them for short captures, then turn them off.");
			}
			string text = ((list.Count > 0) ? "FAIL" : ((list2.Count > 0) ? "WARN" : "PASS"));
			StringBuilder stringBuilder = new StringBuilder(4096);
			stringBuilder.AppendLine("OniProfiler Capture Analysis");
			stringBuilder.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			stringBuilder.AppendLine("Verdict: " + text);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Artifacts");
			stringBuilder.AppendLine("Profiler report: " + ValueOrNone(profilerReportPath));
			stringBuilder.AppendLine("Main CSV: " + ValueOrNone(lastCsvPath));
			stringBuilder.AppendLine("Spike CSV: " + ValueOrNone(lastSpikeCsvPath));
			stringBuilder.AppendLine("Session info: " + ValueOrNone(DataRecorder.LastSessionInfoPath));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Current probe requests and verified installation");
			stringBuilder.AppendLine($"System Detail: requested={currentProbeSettings.EnableSystemDetail}, verified methods={TimingPatchManager.SystemDetailPatchedMethodCount}");
			stringBuilder.AppendLine($"Bulk Update: requested={currentProbeSettings.EnableBulkUpdateAttribution}, verified methods={BulkUpdateTimings.PatchCount}, active={BulkUpdateTimings.IsEnabled}");
			stringBuilder.AppendLine($"Coroutines: requested={currentProbeSettings.EnableCoroutineAttribution}, verified overloads={CoroutineTimings.PatchCount}/3, active={CoroutineTimings.IsEnabled}");
			stringBuilder.AppendLine("Allocations: requested=" + currentProbeSettings.EnablePerSystemAllocationTracking + ", counter=" + GCMonitor.AllocationCounterStatus);
			stringBuilder.AppendLine("PlayerLoop dump: " + (currentProbeSettings.DumpPlayerLoopOnOpen ? "enabled" : "disabled"));
			stringBuilder.AppendLine($"Timed Harmony methods now: {TimingPatchManager.PatchedMethodCount}");
			stringBuilder.AppendLine($"Bulk Update patched methods now: {BulkUpdateTimings.PatchCount}");
			stringBuilder.AppendLine($"Available PlayerLoop phases now: {PlayerLoopTimings.AvailablePhaseCount}/{(int)LoopPhase.COUNT}");
			stringBuilder.AppendLine("Validation capture: " + (wasValidationCapture ? "yes" : "no"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Data quality");
			stringBuilder.AppendLine("Contract: " + (dataQuality.Passed ? "PASS" : "FAIL"));
			stringBuilder.AppendLine("Schema: " + ValueOrNone(dataQuality.SchemaVersion));
			stringBuilder.AppendLine("Capture ID: " + ValueOrNone(dataQuality.CaptureId));
			stringBuilder.AppendLine($"Validated rows: main={dataQuality.MainRows}, spikes={dataQuality.SpikeRows}");
			stringBuilder.AppendLine("Validated duration: " + FormatNumber(durationSeconds, "F3") + "s");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Performance summary");
			stringBuilder.AppendLine("Main CSV rows: " + FormatNumber(mainRows));
			stringBuilder.AppendLine("Capture duration: " + FormatNumber(durationSeconds, "F3") + "s");
			stringBuilder.AppendLine("Spike rows: " + FormatNumber(spikeRows));
			stringBuilder.AppendLine("Spike rate: " + FormatNumber(spikeRate, "F1") + "/min");
			stringBuilder.AppendLine("Frame max: " + FormatNumber(frameMaxMs, "F3") + "ms");
			stringBuilder.AppendLine("Outside measured top-level phases max: " + FormatNumber(maxOutsideMeasuredPhasesMs, "F3") + "ms");
			stringBuilder.AppendLine("Residual scope: includes waits, frame limiting, render/present, native work, OS scheduling, and unmeasured callbacks; it is not unexplained CPU time.");
			stringBuilder.AppendLine("Spike rows with positive Gen2 collection-count delta: " + FormatNumber(gen2SpikeRows));
			stringBuilder.AppendLine($"Dropped attribution totals: bulk={FormatNumber(bulkDroppedTotal, "F0")}, coroutines={FormatNumber(coroutineDroppedTotal, "F0")}, custom={FormatNumber(customDroppedTotal, "F0")}");
			stringBuilder.AppendLine("OniProfiler self avg: " + FormatNumber(profilerSelfAverageMs, "F3") + "ms");
			stringBuilder.AppendLine("OniProfiler self max: " + FormatNumber(profilerSelfMaxMs, "F3") + "ms");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Top attribution leads");
			AppendTaggedLeads(stringBuilder, csvTable2, "BulkUpdateOwners", "Bulk Update owners (milliseconds)");
			AppendTaggedLeads(stringBuilder, csvTable2, "BulkUpdateTop5", "Bulk Update methods (milliseconds)");
			AppendTaggedLeads(stringBuilder, csvTable2, "CustomTimingTop5", "Custom timing markers (milliseconds)");
			AppendTaggedLeads(stringBuilder, csvTable2, "CustomCounterTop5", "Custom counter markers (counts)");
			AppendTextLeads(stringBuilder, csvTable2, "HarmonyPatchOwners", "Harmony patch owners");
			AppendTaggedLeads(stringBuilder, csvTable2, "CoroutineTop5", "Observed StartCoroutine calls (counts)");
			stringBuilder.AppendLine();
			AppendList(stringBuilder, "Issues", list);
			AppendList(stringBuilder, "Warnings", list2);
			AppendList(stringBuilder, "Notes", list3);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Interpretation");
			stringBuilder.AppendLine("- PASS means this capture did not show analyzer-defined profiler overhead or spike-rate red flags.");
			stringBuilder.AppendLine("- WARN/FAIL means I should inspect the listed leads and compare with follow-up captures.");
			stringBuilder.AppendLine("- This analysis uses recorded artifacts; it is not a replacement for an external CPU call-stack profiler.");
			stringBuilder.AppendLine("- Patched-method timings are inclusive; nested timing rows can overlap and must not be summed.");
			return stringBuilder.ToString();
		}

		private static StrictCsvTable LoadCsv(string path, List<string> issues, string label)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				issues.Add(label + " missing: " + ValueOrNone(path));
				return null;
			}
			try
			{
				return StrictCsvTable.Load(path);
			}
			catch (Exception ex)
			{
				issues.Add(label + " could not be parsed: " + ex.Message);
				return null;
			}
		}

		private static void AppendTaggedLeads(StringBuilder sb, StrictCsvTable csv, string columnName, string label)
		{
			sb.AppendLine(label + ":");
			if (csv == null || !csv.HasColumn(columnName))
			{
				sb.AppendLine("  (unavailable)");
				return;
			}
			List<CsvTagAggregate> list = csv.TaggedMax(columnName, 5);
			if (list.Count == 0)
			{
				sb.AppendLine("  (none)");
				return;
			}
			foreach (CsvTagAggregate item in list)
			{
				sb.AppendLine($"  {item.Tag}: peak {item.MaxValue:F3}, rows {item.Count}");
			}
		}

		private static void AppendTextLeads(StringBuilder sb, StrictCsvTable csv, string columnName, string label)
		{
			sb.AppendLine(label + ":");
			if (csv == null || !csv.HasColumn(columnName))
			{
				sb.AppendLine("  (unavailable)");
				return;
			}
			List<CsvTagAggregate> list = csv.TextCounts(columnName, 5);
			if (list.Count == 0)
			{
				sb.AppendLine("  (none)");
				return;
			}
			foreach (CsvTagAggregate item in list)
			{
				sb.AppendLine($"  {item.Tag}: rows {item.Count}");
			}
		}

		private static void AppendList(StringBuilder sb, string title, List<string> items)
		{
			sb.AppendLine(title);
			if (items.Count == 0)
			{
				sb.AppendLine("- (none)");
				return;
			}
			for (int i = 0; i < items.Count; i++)
			{
				sb.AppendLine("- " + items[i]);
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

		private static string FormatNumber(double? value, string format)
		{
			return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "unavailable";
		}

		private static string FormatNumber(int? value)
		{
			return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "unavailable";
		}
	}
}
