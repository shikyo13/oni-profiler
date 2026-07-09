using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OniProfiler.Core;
using OniProfiler.Recording;
using OniProfiler.Timing;

namespace OniProfiler.Reporting
{
	public static class CaptureAnalysisReporter
	{
		private sealed class CsvTable
		{
			private readonly Dictionary<string, int> columnIndexes;

			private readonly string[][] rows;

			public int RowCount => rows.Length;

			private CsvTable(Dictionary<string, int> columnIndexes, string[][] rows)
			{
				this.columnIndexes = columnIndexes;
				this.rows = rows;
			}

			public static CsvTable Load(string path)
			{
				string[] array = File.ReadAllLines(path);
				if (array.Length == 0)
				{
					return new CsvTable(new Dictionary<string, int>(), new string[0][]);
				}
				string[] array2 = array[0].Split(',');
				Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
				for (int i = 0; i < array2.Length; i++)
				{
					dictionary[array2[i]] = i;
				}
				List<string[]> list = new List<string[]>();
				for (int j = 1; j < array.Length; j++)
				{
					if (!string.IsNullOrEmpty(array[j]))
					{
						list.Add(array[j].Split(','));
					}
				}
				return new CsvTable(dictionary, list.ToArray());
			}

			public bool HasColumn(string columnName)
			{
				return columnIndexes.ContainsKey(columnName);
			}

			public double AverageDouble(string columnName)
			{
				if (!columnIndexes.TryGetValue(columnName, out var value))
				{
					return 0.0;
				}
				double num = 0.0;
				int num2 = 0;
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value < array.Length && double.TryParse(array[value], NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
					{
						num += result;
						num2++;
					}
				}
				if (num2 <= 0)
				{
					return 0.0;
				}
				return num / (double)num2;
			}

			public double MaxDouble(string columnName)
			{
				if (!columnIndexes.TryGetValue(columnName, out var value))
				{
					return 0.0;
				}
				double num = 0.0;
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value < array.Length && double.TryParse(array[value], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > num)
					{
						num = result;
					}
				}
				return num;
			}

			public int CountContains(string columnName, string value)
			{
				if (!columnIndexes.TryGetValue(columnName, out var value2))
				{
					return 0;
				}
				int num = 0;
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value2 < array.Length && array[value2].IndexOf(value, StringComparison.Ordinal) >= 0)
					{
						num++;
					}
				}
				return num;
			}

			public List<TagLead> TaggedMax(string columnName, int maxCount)
			{
				Dictionary<string, TagLead> dictionary = new Dictionary<string, TagLead>(StringComparer.Ordinal);
				if (!columnIndexes.TryGetValue(columnName, out var value))
				{
					return new List<TagLead>();
				}
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value >= array.Length || string.IsNullOrEmpty(array[value]))
					{
						continue;
					}
					string[] array2 = array[value].Split('|');
					foreach (string text in array2)
					{
						int num = text.LastIndexOf(':');
						if (num <= 0 || num >= text.Length - 1)
						{
							continue;
						}
						string text2 = text.Substring(0, num);
						if (double.TryParse(text.Substring(num + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
						{
							if (!dictionary.TryGetValue(text2, out var value2))
							{
								value2 = new TagLead
								{
									Tag = text2
								};
							}
							value2.Count++;
							if (result > value2.MaxValue)
							{
								value2.MaxValue = result;
							}
							dictionary[text2] = value2;
						}
					}
				}
				List<TagLead> list = new List<TagLead>(dictionary.Values);
				list.Sort((TagLead a, TagLead b) => b.MaxValue.CompareTo(a.MaxValue));
				if (list.Count > maxCount)
				{
					list.RemoveRange(maxCount, list.Count - maxCount);
				}
				return list;
			}

			public List<TagLead> TextCounts(string columnName, int maxCount)
			{
				Dictionary<string, TagLead> dictionary = new Dictionary<string, TagLead>(StringComparer.Ordinal);
				if (!columnIndexes.TryGetValue(columnName, out var value))
				{
					return new List<TagLead>();
				}
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value >= array.Length || string.IsNullOrEmpty(array[value]))
					{
						continue;
					}
					string[] array2 = array[value].Split('|');
					for (int j = 0; j < array2.Length; j++)
					{
						string text = array2[j];
						int num = text.IndexOf('=');
						if (num >= 0 && num < text.Length - 1)
						{
							text = text.Substring(num + 1);
						}
						text = text.Trim();
						if (!string.IsNullOrEmpty(text))
						{
							if (!dictionary.TryGetValue(text, out var value2))
							{
								value2 = new TagLead
								{
									Tag = text
								};
							}
							value2.Count++;
							dictionary[text] = value2;
						}
					}
				}
				List<TagLead> list = new List<TagLead>(dictionary.Values);
				list.Sort((TagLead a, TagLead b) => b.Count.CompareTo(a.Count));
				if (list.Count > maxCount)
				{
					list.RemoveRange(maxCount, list.Count - maxCount);
				}
				return list;
			}
		}

		private struct TagLead
		{
			public string Tag;

			public int Count;

			public double MaxValue;
		}

		public static string WriteAnalysisReport(string profilerReportPath, bool wasValidationCapture)
		{
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				string text = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
				string text2 = Path.Combine(outputDirectory, "profiler_analysis_" + text + ".txt");
				File.WriteAllText(text2, BuildAnalysisReport(profilerReportPath, wasValidationCapture), Encoding.UTF8);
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
			CsvTable csvTable = LoadCsv(lastCsvPath, list, "Main CSV");
			CsvTable csvTable2 = LoadCsv(lastSpikeCsvPath, list, "Spike CSV");
			int num = csvTable?.RowCount ?? 0;
			int num2 = csvTable2?.RowCount ?? 0;
			double num3 = Math.Max(1.0, num);
			double num4 = (double)num2 / (num3 / 60.0);
			double num5 = csvTable?.MaxDouble("FrameMs_max") ?? 0.0;
			double num6 = csvTable?.AverageDouble("OniProfilerSelf_ms") ?? 0.0;
			double num7 = csvTable?.MaxDouble("OniProfilerSelf_max") ?? 0.0;
			double num8 = csvTable2?.MaxDouble("OniProfilerSelf_ms") ?? 0.0;
			if (num < 10)
			{
				list.Add($"Main CSV has too few rows for analysis: {num}");
			}
			if (num7 >= 8.0)
			{
				list.Add($"OniProfiler self overhead is too high: {num7:F3}ms max");
			}
			else if (num7 >= 2.0)
			{
				list2.Add($"OniProfiler self overhead is elevated: {num7:F3}ms max");
			}
			if (num4 >= 180.0)
			{
				list.Add($"Spike rate is extremely high: {num4:F1}/min");
			}
			else if (num4 >= 60.0)
			{
				list2.Add($"Spike rate is high: {num4:F1}/min");
			}
			bool flag = (csvTable2?.CountContains("BulkUpdateOwners", "ProfilerValidationLoad") ?? 0) > 0 || (csvTable2?.CountContains("BulkUpdateTop5", "ProfilerValidationLoadComponent") ?? 0) > 0 || ReportContains(profilerReportPath, "OniProfiler Validation Load");
			if (flag && !wasValidationCapture)
			{
				list.Add("ProfilerValidationLoad appeared in a non-validation capture. Disable it for normal gameplay.");
			}
			else if (flag)
			{
				list3.Add("ProfilerValidationLoad appeared because this was a validation capture.");
			}
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			if (currentProbeSettings.EnableBulkUpdateAttribution || currentProbeSettings.EnableCoroutineAttribution || currentProbeSettings.EnablePerSystemAllocationTracking)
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
			stringBuilder.AppendLine("Deep probe state");
			stringBuilder.AppendLine("Bulk Update: " + (currentProbeSettings.EnableBulkUpdateAttribution ? "enabled" : "disabled"));
			stringBuilder.AppendLine("Coroutines: " + (currentProbeSettings.EnableCoroutineAttribution ? "enabled" : "disabled"));
			stringBuilder.AppendLine("Allocations: " + (currentProbeSettings.EnablePerSystemAllocationTracking ? "enabled" : "disabled"));
			stringBuilder.AppendLine("PlayerLoop dump: " + (currentProbeSettings.DumpPlayerLoopOnOpen ? "enabled" : "disabled"));
			stringBuilder.AppendLine("Validation capture: " + (wasValidationCapture ? "yes" : "no"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Performance summary");
			stringBuilder.AppendLine($"Main CSV rows: {num}");
			stringBuilder.AppendLine($"Spike rows: {num2}");
			stringBuilder.AppendLine($"Spike rate: {num4:F1}/min");
			stringBuilder.AppendLine($"Frame max: {num5:F3}ms");
			stringBuilder.AppendLine($"OniProfiler self avg: {num6:F3}ms");
			stringBuilder.AppendLine($"OniProfiler self max: {num7:F3}ms");
			stringBuilder.AppendLine($"OniProfiler self spike max: {num8:F3}ms");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Top attribution leads");
			AppendTaggedLeads(stringBuilder, csvTable2, "BulkUpdateOwners", "Bulk Update owners");
			AppendTaggedLeads(stringBuilder, csvTable2, "BulkUpdateTop5", "Bulk Update methods");
			AppendTaggedLeads(stringBuilder, csvTable2, "CustomTimingTop5", "Custom timing markers");
			AppendTaggedLeads(stringBuilder, csvTable2, "CustomCounterTop5", "Custom counter markers");
			AppendTextLeads(stringBuilder, csvTable2, "HarmonyPatchMods", "Harmony patch owners");
			AppendTextLeads(stringBuilder, csvTable2, "CoroutineTop5", "Coroutine starts");
			stringBuilder.AppendLine();
			AppendList(stringBuilder, "Issues", list);
			AppendList(stringBuilder, "Warnings", list2);
			AppendList(stringBuilder, "Notes", list3);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Interpretation");
			stringBuilder.AppendLine("- PASS means this capture did not show analyzer-defined profiler overhead or spike-rate red flags.");
			stringBuilder.AppendLine("- WARN/FAIL means I should inspect the listed leads and compare with follow-up captures.");
			stringBuilder.AppendLine("- This analysis uses recorded artifacts; it is not a replacement for an external CPU call-stack profiler.");
			return stringBuilder.ToString();
		}

		private static CsvTable LoadCsv(string path, List<string> issues, string label)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				issues.Add(label + " missing: " + ValueOrNone(path));
				return null;
			}
			try
			{
				return CsvTable.Load(path);
			}
			catch (Exception ex)
			{
				issues.Add(label + " could not be parsed: " + ex.Message);
				return null;
			}
		}

		private static void AppendTaggedLeads(StringBuilder sb, CsvTable csv, string columnName, string label)
		{
			sb.AppendLine(label + ":");
			if (csv == null || !csv.HasColumn(columnName))
			{
				sb.AppendLine("  (unavailable)");
				return;
			}
			List<TagLead> list = csv.TaggedMax(columnName, 5);
			if (list.Count == 0)
			{
				sb.AppendLine("  (none)");
				return;
			}
			foreach (TagLead item in list)
			{
				sb.AppendLine($"  {item.Tag}: max {item.MaxValue:F3}, rows {item.Count}");
			}
		}

		private static void AppendTextLeads(StringBuilder sb, CsvTable csv, string columnName, string label)
		{
			sb.AppendLine(label + ":");
			if (csv == null || !csv.HasColumn(columnName))
			{
				sb.AppendLine("  (unavailable)");
				return;
			}
			List<TagLead> list = csv.TextCounts(columnName, 5);
			if (list.Count == 0)
			{
				sb.AppendLine("  (none)");
				return;
			}
			foreach (TagLead item in list)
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

		private static bool ReportContains(string path, string value)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return false;
			}
			try
			{
				return File.ReadAllText(path).IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
			}
			catch
			{
				return false;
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
	}
}
