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

namespace OniProfiler.Reporting
{
	public static class AttributionReporter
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
		}

		public static string LastReportPath { get; private set; }

		public static string WriteReport(string reason = null)
		{
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				string text = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
				string text2 = Path.Combine(outputDirectory, "profiler_report_" + text + ".txt");
				File.WriteAllText(text2, BuildReport(text, reason), Encoding.UTF8);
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

		private static string BuildReport(string timestamp, string reason)
		{
			FrameTimings instance = FrameTimings.Instance;
			GCData current = GCMonitor.Current;
			EntityCensusData current2 = EntityCensus.Current;
			SpikeEvent? lastSpike = SpikeTracker.GetLastSpike();
			StringBuilder stringBuilder = new StringBuilder(4096);
			stringBuilder.AppendLine("OniProfiler Mod Attribution Report");
			stringBuilder.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			stringBuilder.AppendLine("Session: " + timestamp);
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
			stringBuilder.AppendLine("Deep attribution disabled by default: bulk MonoBehaviour.Update owner attribution, coroutine start attribution, and per-system allocation estimates are collected only when their overlay checkboxes are enabled during the run.");
			stringBuilder.AppendLine("Harmony attribution means a mod patches that measured method. Bulk Update() attribution means an assembly spent measured time in Update() this frame. Treat both as leads, not final proof of whole-mod cost.");
			stringBuilder.AppendLine("Profiler self overhead measures OniProfiler frame-end bookkeeping and visible overlay drawing. It does not fully isolate Harmony dispatch overhead inside every patched game method.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Current frame");
			stringBuilder.AppendLine($"Frame: {instance.GetDisplayCurrentMs(TimingKey.GameUpdate):F1}ms");
			stringBuilder.AppendLine($"FPS: {instance.GetDisplayFps():F1}");
			stringBuilder.AppendLine($"Spikes/min: {SpikeTracker.SpikesPerMinute}");
			stringBuilder.AppendLine($"Profiler self: {instance.GetCurrentMs(TimingKey.OniProfilerSelf):F3}ms");
			stringBuilder.AppendLine($"Heap: {current.HeapSizeMB:F1} MB");
			stringBuilder.AppendLine($"Alloc rate: {current.AllocationRateKBps:F0} KB/s");
			stringBuilder.AppendLine($"GC gen0/gen1/gen2 this frame: {current.Gen0Delta}/{current.Gen1Delta}/{current.Gen2Delta}");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Deep probes during report");
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			stringBuilder.AppendLine("Bulk Update: " + (currentProbeSettings.EnableBulkUpdateAttribution ? "enabled" : "disabled"));
			stringBuilder.AppendLine("Coroutines: " + (currentProbeSettings.EnableCoroutineAttribution ? "enabled" : "disabled"));
			stringBuilder.AppendLine("Allocations: " + (currentProbeSettings.EnablePerSystemAllocationTracking ? "enabled" : "disabled"));
			stringBuilder.AppendLine("PlayerLoop dump: " + (currentProbeSettings.DumpPlayerLoopOnOpen ? "enabled" : "disabled"));
			stringBuilder.AppendLine();
			AppendProfilerOverheadSummary(stringBuilder);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Entity census");
			stringBuilder.AppendLine($"Dupes: {current2.DupeCount}");
			stringBuilder.AppendLine($"Critters: {current2.CritterCount}");
			stringBuilder.AppendLine($"Debris: {current2.DebrisCount}");
			stringBuilder.AppendLine($"Buildings: {current2.BuildingCount}");
			stringBuilder.AppendLine($"Gas pipes: {current2.GasPipeSegments}");
			stringBuilder.AppendLine($"Liquid pipes: {current2.LiquidPipeSegments}");
			stringBuilder.AppendLine($"Conveyors: {current2.ConveyorSegments}");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Last spike");
			if (lastSpike.HasValue)
			{
				SpikeEvent value = lastSpike.Value;
				stringBuilder.AppendLine($"Total: {value.TotalMs:F1}ms");
				stringBuilder.AppendLine($"Wall clock cycle: {value.WallClockCycleMs:F1}ms");
				stringBuilder.AppendLine("Gen2 GC: " + (value.Gen2GC ? "yes" : "no"));
				stringBuilder.AppendLine("GC during game logic: " + (value.GCDuringGameLogic ? "yes" : "no"));
				stringBuilder.AppendLine($"Inter-frame gap: {value.InterFrameGapMs:F1}ms");
				if (BulkUpdateTimings.IsEnabled)
				{
					stringBuilder.AppendLine("Bulk Update() top 5: " + ValueOrNone(value.BulkTop5));
					stringBuilder.AppendLine("Bulk Update() owners: " + ValueOrNone(value.BulkOwners));
				}
				else
				{
					stringBuilder.AppendLine("Bulk Update() attribution: Deep attribution disabled");
				}
				if (CoroutineTimings.IsEnabled)
				{
					stringBuilder.AppendLine($"Coroutine starts: {value.CoroutineTotal}");
					stringBuilder.AppendLine("Coroutine top 5: " + ValueOrNone(value.CoroutineTop5));
				}
				else
				{
					stringBuilder.AppendLine("Coroutine attribution: Deep attribution disabled");
				}
				stringBuilder.AppendLine("Custom markers: timings=" + ValueOrNone(value.CustomTimingTop5) + " counters=" + ValueOrNone(value.CustomCounterTop5));
				stringBuilder.AppendLine("Harmony patch owners on spike contributors: " + ValueOrNone(ModDetector.GetSpikeAttribution(value)));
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
				CsvTable csvTable = CsvTable.Load(lastCsvPath);
				if (!csvTable.HasColumn("OniProfilerSelf_ms") || !csvTable.HasColumn("OniProfilerSelf_max"))
				{
					sb.AppendLine("OniProfilerSelf columns: missing from this capture");
					return;
				}
				double num = csvTable.AverageDouble("OniProfilerSelf_ms");
				double num2 = csvTable.MaxDouble("OniProfilerSelf_max");
				sb.AppendLine($"Main CSV rows: {csvTable.RowCount}");
				sb.AppendLine($"OniProfiler self avg: {num:F3}ms");
				sb.AppendLine($"OniProfiler self interval max: {num2:F3}ms");
				string lastSpikeCsvPath = DataRecorder.LastSpikeCsvPath;
				if (!string.IsNullOrEmpty(lastSpikeCsvPath) && File.Exists(lastSpikeCsvPath))
				{
					CsvTable csvTable2 = CsvTable.Load(lastSpikeCsvPath);
					if (csvTable2.HasColumn("OniProfilerSelf_ms"))
					{
						sb.AppendLine(string.Format("OniProfiler self spike max: {0:F3}ms", csvTable2.MaxDouble("OniProfilerSelf_ms")));
					}
				}
				if (num2 >= 8.0)
				{
					sb.AppendLine("Overhead warning: profiler self overhead crossed 8ms. Use deep probes only for short captures.");
				}
				else if (num2 >= 2.0)
				{
					sb.AppendLine("Overhead note: profiler self overhead crossed 2ms. Interpret deep-probe captures with care.");
				}
			}
			catch (Exception ex)
			{
				sb.AppendLine("Overhead summary unavailable: " + ex.Message);
			}
		}
	}
}
