using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using OniProfiler.Core;
using OniProfiler.Recording;

namespace OniProfiler.Reporting
{
	public static class ControlledValidationReporter
	{
		private struct ValidationCheck
		{
			public string Name;

			public bool Passed;

			public string Detail;
		}

		private struct ControlledTelemetrySnapshot
		{
			public bool Available;

			public string Error;

			public int SchemaVersion;

			public int UpdateFrames;

			public int BurstFrames;

			public int CoroutineStarts;

			public int TotalAllocatedKB;

			public double MaxComponentUpdateMs;

			public double MaxSpikeComponentUpdateMs;

			public double MaxGameUpdatePatchMs;

			public static ControlledTelemetrySnapshot Unavailable(string error)
			{
				return new ControlledTelemetrySnapshot
				{
					Available = false,
					Error = (string.IsNullOrEmpty(error) ? "unknown error" : error)
				};
			}
		}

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

			public bool HasColumn(string columnName)
			{
				return columnIndexes.ContainsKey(columnName);
			}

			public double MaxTaggedDouble(string columnName, string tag)
			{
				if (!columnIndexes.TryGetValue(columnName, out var value))
				{
					return 0.0;
				}
				double num = 0.0;
				string text = tag + ":";
				for (int i = 0; i < rows.Length; i++)
				{
					string[] array = rows[i];
					if (value >= array.Length || string.IsNullOrEmpty(array[value]))
					{
						continue;
					}
					string[] array2 = array[value].Split('|');
					foreach (string text2 in array2)
					{
						if (text2.StartsWith(text, StringComparison.Ordinal) && double.TryParse(text2.Substring(text.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > num)
						{
							num = result;
						}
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
		}

		private const string ControlledModId = "ProfilerValidationLoad";

		private const string ControlledComponent = "ProfilerValidationLoadComponent";

		private const string ControlledCoroutine = "ValidationCoroutine";

		public static string LastValidationReportPath { get; private set; }

		public static string WriteValidationReport(string profilerReportPath)
		{
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				string text = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
				string text2 = Path.Combine(outputDirectory, "profiler_validation_" + text + ".txt");
				File.WriteAllText(text2, BuildValidationReport(profilerReportPath), Encoding.UTF8);
				LastValidationReportPath = text2;
				Debug.Log((object)("[OniProfiler] Controlled validation report written: " + text2));
				return text2;
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to write controlled validation report: " + ex.Message));
				return null;
			}
		}

		private static string BuildValidationReport(string profilerReportPath)
		{
			List<ValidationCheck> list = new List<ValidationCheck>();
			string text = ReadText(profilerReportPath);
			string lastCsvPath = DataRecorder.LastCsvPath;
			string lastSpikeCsvPath = DataRecorder.LastSpikeCsvPath;
			ControlledTelemetrySnapshot controlledTelemetrySnapshot = ReadControlledTelemetry();
			list.Add(Check("Profiler report exists", !string.IsNullOrEmpty(profilerReportPath) && File.Exists(profilerReportPath), ValueOrNone(profilerReportPath)));
			list.Add(Check("Controlled validation reason", text.Contains("controlled validation capture complete"), "report reason should be controlled validation capture complete"));
			list.Add(Check("Controlled mod active", text.Contains("ProfilerValidationLoad") || text.Contains("OniProfiler Validation Load"), "report should list OniProfiler Validation Load"));
			list.Add(Check("Harmony owner attribution", text.Contains("Game.Update: ProfilerValidationLoad"), "report should include Game.Update: ProfilerValidationLoad"));
			list.Add(Check("Controlled telemetry available", controlledTelemetrySnapshot.Available && controlledTelemetrySnapshot.UpdateFrames > 0 && controlledTelemetrySnapshot.BurstFrames > 0, controlledTelemetrySnapshot.Available ? $"schema={controlledTelemetrySnapshot.SchemaVersion}, updateFrames={controlledTelemetrySnapshot.UpdateFrames}, burstFrames={controlledTelemetrySnapshot.BurstFrames}" : controlledTelemetrySnapshot.Error));
			int num = 0;
			double num2 = 0.0;
			bool passed = false;
			double num3 = 0.0;
			if (!string.IsNullOrEmpty(lastCsvPath) && File.Exists(lastCsvPath))
			{
				CsvTable csvTable = CsvTable.Load(lastCsvPath);
				num = csvTable.RowCount;
				num2 = csvTable.MaxDouble("GameUpdate_alloc_kb");
				passed = csvTable.HasColumn("OniProfilerSelf_ms") && csvTable.HasColumn("OniProfilerSelf_max");
				num3 = csvTable.MaxDouble("OniProfilerSelf_max");
			}
			list.Add(Check("Main CSV rows", num >= 10, $"rows={num}"));
			list.Add(Check("GameUpdate_alloc_kb", num2 >= 128.0, $"max={num2:F1} KB, expected at least 128 KB from known 256 KB/frame allocation"));
			list.Add(Check("Profiler self overhead columns", passed, "main CSV should include OniProfilerSelf_ms and OniProfilerSelf_max"));
			list.Add(Check("Profiler self overhead signal", num3 > 0.0, $"max={num3:F3}ms, scope is frame-end bookkeeping and visible overlay drawing"));
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			int num7 = 0;
			double num8 = 0.0;
			bool passed2 = false;
			double num9 = 0.0;
			double num10 = 0.0;
			if (!string.IsNullOrEmpty(lastSpikeCsvPath) && File.Exists(lastSpikeCsvPath))
			{
				CsvTable csvTable2 = CsvTable.Load(lastSpikeCsvPath);
				num4 = csvTable2.RowCount;
				num5 = csvTable2.CountContains("BulkUpdateTop5", "ProfilerValidationLoadComponent");
				num6 = csvTable2.CountContains("BulkUpdateOwners", "ProfilerValidationLoad");
				num7 = csvTable2.CountContains("CoroutineTop5", "ValidationCoroutine");
				num8 = csvTable2.MaxDouble("CoroutineStarts");
				passed2 = csvTable2.HasColumn("OniProfilerSelf_ms");
				num9 = csvTable2.MaxTaggedDouble("BulkUpdateTop5", "ProfilerValidationLoadComponent");
				num10 = csvTable2.MaxTaggedDouble("BulkUpdateOwners", "ProfilerValidationLoad");
			}
			list.Add(Check("Spike CSV rows", num4 >= 1, $"rows={num4}"));
			list.Add(Check("Bulk Update method attribution", num5 >= 1, string.Format("rows with {0}={1}", "ProfilerValidationLoadComponent", num5)));
			list.Add(Check("Bulk Update owner attribution", num6 >= 1, string.Format("rows with {0} owner={1}", "ProfilerValidationLoad", num6)));
			list.Add(Check("Controlled Update spike magnitude", num9 >= 40.0, string.Format("max {0}={1:F1}ms, expected >=40ms from known 45ms spike", "ProfilerValidationLoadComponent", num9)));
			list.Add(Check("Controlled owner spike magnitude", num10 >= 40.0, string.Format("max {0} owner={1:F1}ms, expected >=40ms from known 45ms spike", "ProfilerValidationLoad", num10)));
			double num11 = (controlledTelemetrySnapshot.Available ? Math.Abs(num9 - controlledTelemetrySnapshot.MaxSpikeComponentUpdateMs) : 0.0);
			double num12 = (controlledTelemetrySnapshot.Available ? Math.Max(12.0, controlledTelemetrySnapshot.MaxSpikeComponentUpdateMs * 0.35) : 0.0);
			list.Add(Check("Measured-vs-ground-truth Update spike", controlledTelemetrySnapshot.Available && num9 > 0.0 && num11 <= num12, controlledTelemetrySnapshot.Available ? $"profiler={num9:F1}ms, groundTruth={controlledTelemetrySnapshot.MaxSpikeComponentUpdateMs:F1}ms, delta={num11:F1}ms, tolerance={num12:F1}ms" : "controlled telemetry unavailable"));
			list.Add(Check("Coroutine attribution", num7 >= 1 && num8 >= 8.0, string.Format("rows with {0}={1}, CoroutineStarts max={2:F0}", "ValidationCoroutine", num7, num8)));
			list.Add(Check("Spike CSV profiler self overhead column", passed2, "spike CSV should include OniProfilerSelf_ms"));
			bool flag = true;
			foreach (ValidationCheck item in list)
			{
				flag &= item.Passed;
			}
			StringBuilder stringBuilder = new StringBuilder(4096);
			stringBuilder.AppendLine("OniProfiler Controlled Validation");
			stringBuilder.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			stringBuilder.AppendLine("Result: " + (flag ? "PASS" : "FAIL"));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Artifacts");
			stringBuilder.AppendLine("Profiler report: " + ValueOrNone(profilerReportPath));
			stringBuilder.AppendLine("Main CSV: " + ValueOrNone(lastCsvPath));
			stringBuilder.AppendLine("Spike CSV: " + ValueOrNone(lastSpikeCsvPath));
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Expected controlled load");
			stringBuilder.AppendLine("- ProfilerValidationLoadComponent.Update burns 5ms every frame and 45ms periodically.");
			stringBuilder.AppendLine("- ProfilerValidationLoad patches Game.Update and allocates 256 KB/frame.");
			stringBuilder.AppendLine("- ProfilerValidationLoad starts 8 ValidationCoroutine coroutines per burst.");
			stringBuilder.AppendLine("- OniProfiler reports its own frame-end bookkeeping and visible overlay drawing cost as OniProfilerSelf.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Accuracy calibration");
			if (controlledTelemetrySnapshot.Available)
			{
				stringBuilder.AppendLine($"Ground truth Update frames: {controlledTelemetrySnapshot.UpdateFrames}");
				stringBuilder.AppendLine($"Ground truth burst frames: {controlledTelemetrySnapshot.BurstFrames}");
				stringBuilder.AppendLine($"Ground truth component Update max: {controlledTelemetrySnapshot.MaxComponentUpdateMs:F3}ms");
				stringBuilder.AppendLine($"Ground truth spike component Update max: {controlledTelemetrySnapshot.MaxSpikeComponentUpdateMs:F3}ms");
				stringBuilder.AppendLine($"Ground truth Game.Update postfix max: {controlledTelemetrySnapshot.MaxGameUpdatePatchMs:F3}ms");
				stringBuilder.AppendLine($"Ground truth coroutine starts: {controlledTelemetrySnapshot.CoroutineStarts}");
				stringBuilder.AppendLine($"Ground truth allocated: {controlledTelemetrySnapshot.TotalAllocatedKB} KB");
				stringBuilder.AppendLine($"Profiler measured controlled Update spike max: {num9:F3}ms");
				stringBuilder.AppendLine($"Profiler measured controlled owner spike max: {num10:F3}ms");
				stringBuilder.AppendLine($"Measured-vs-ground-truth Update spike delta: {num11:F3}ms");
			}
			else
			{
				stringBuilder.AppendLine("Ground truth telemetry unavailable: " + controlledTelemetrySnapshot.Error);
			}
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Profiler overhead summary");
			stringBuilder.AppendLine($"OniProfilerSelf max: {num3:F3}ms");
			stringBuilder.AppendLine("Scope: frame-end bookkeeping and visible overlay drawing, not every Harmony dispatch inside patched methods.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Checks");
			foreach (ValidationCheck item2 in list)
			{
				stringBuilder.AppendLine("[" + (item2.Passed ? "PASS" : "FAIL") + "] " + item2.Name + ": " + item2.Detail);
			}
			if (!flag)
			{
				stringBuilder.AppendLine();
				stringBuilder.AppendLine("If Bulk Update, Coroutine, or allocation checks failed, rerun using the overlay Validate button.");
				stringBuilder.AppendLine("Validate enables Bulk Update, Coroutines, and Allocations before starting the capture.");
			}
			return stringBuilder.ToString();
		}

		private static ValidationCheck Check(string name, bool passed, string detail)
		{
			return new ValidationCheck
			{
				Name = name,
				Passed = passed,
				Detail = detail
			};
		}

		private static string ReadText(string path)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return string.Empty;
			}
			try
			{
				return File.ReadAllText(path);
			}
			catch
			{
				return string.Empty;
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

		private static ControlledTelemetrySnapshot ReadControlledTelemetry()
		{
			try
			{
				Type type = null;
				Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
				foreach (Assembly assembly in assemblies)
				{
					if (!(assembly.GetName().Name != "ProfilerValidationLoad"))
					{
						type = assembly.GetType("ProfilerValidationLoad.Runtime.ValidationTelemetry");
						if (type != null)
						{
							break;
						}
					}
				}
				if (type == null)
				{
					return ControlledTelemetrySnapshot.Unavailable("ProfilerValidationLoad.Runtime.ValidationTelemetry not found");
				}
				return new ControlledTelemetrySnapshot
				{
					Available = true,
					SchemaVersion = GetStaticInt(type, "SchemaVersion"),
					UpdateFrames = GetStaticInt(type, "UpdateFrames"),
					BurstFrames = GetStaticInt(type, "BurstFrames"),
					CoroutineStarts = GetStaticInt(type, "CoroutineStarts"),
					TotalAllocatedKB = GetStaticInt(type, "TotalAllocatedKB"),
					MaxComponentUpdateMs = GetStaticDouble(type, "MaxComponentUpdateMs"),
					MaxSpikeComponentUpdateMs = GetStaticDouble(type, "MaxSpikeComponentUpdateMs"),
					MaxGameUpdatePatchMs = GetStaticDouble(type, "MaxGameUpdatePatchMs")
				};
			}
			catch (Exception ex)
			{
				return ControlledTelemetrySnapshot.Unavailable(ex.Message);
			}
		}

		private static int GetStaticInt(Type type, string name)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public);
			if (field != null)
			{
				return Convert.ToInt32(field.GetValue(null), CultureInfo.InvariantCulture);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property != null)
			{
				return Convert.ToInt32(property.GetValue(null, null), CultureInfo.InvariantCulture);
			}
			return 0;
		}

		private static double GetStaticDouble(Type type, string name)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public);
			if (field != null)
			{
				return Convert.ToDouble(field.GetValue(null), CultureInfo.InvariantCulture);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property != null)
			{
				return Convert.ToDouble(property.GetValue(null, null), CultureInfo.InvariantCulture);
			}
			return 0.0;
		}
	}
}
