using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using OniProfiler.Core;
using OniProfiler.Memory;
using OniProfiler.Recording;
using OniProfiler.Timing;
using StrictCsvTable = OniProfiler.Reporting.CsvTable;

namespace OniProfiler.Reporting
{
	public static class ControlledValidationReporter
	{
		private struct ValidationCheck
		{
			public string Name;

			public bool Passed;

			public bool Skipped;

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

			public int GameUpdatePatchFrames;

			public bool AllocationCounterSupported;

			public long TotalAllocatedBytes;

			public long MinAllocatedBytes;

			public long MaxAllocatedBytes;

			public double MaxComponentUpdateMs;

			public double MaxSpikeComponentUpdateMs;

			public double MaxGameUpdatePatchMs;

			public int ExpectedAllocationBytesPerFrame;

			public int ExpectedCoroutineBurstCount;

			public double ExpectedComponentUpdateMs;

			public double ExpectedSpikeComponentUpdateMs;

			public double ExpectedGameUpdatePatchMs;

			public bool PatchInstallVerified;

			public bool PatchRemovalVerified;

			public string LastArtifactPath;

			public string ArtifactWriteError;

			public string AllocationTelemetryState;

			public int IEnumeratorCoroutineStarts;

			public int StringCoroutineStarts;

			public int StringObjectCoroutineStarts;

			public static ControlledTelemetrySnapshot Unavailable(string error)
			{
				return new ControlledTelemetrySnapshot
				{
					Available = false,
					Error = (string.IsNullOrEmpty(error) ? "unknown error" : error)
				};
			}
		}

		private const int ExpectedTelemetrySchemaVersion = 4;

		private const string ExpectedCaptureSchemaVersion = "3";

		private const float MaximumValidationSpikeThresholdMs = 40f;

		private const string ControlledModId = "ProfilerValidationLoad";

		private const string ControlledComponent = "ProfilerValidationLoadComponent";

		private const string ControlledCoroutineTagPrefix = "ProfilerValidationLoad/ProfilerValidationLoad.Runtime.ProfilerValidationLoadComponent.Validation";

		public static string LastValidationReportPath { get; private set; }

		public static string WriteValidationReport(string profilerReportPath)
		{
			LastValidationReportPath = null;
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				string text2 = ReportFileWriter.Write(outputDirectory, "profiler_validation", DataRecorder.LastCaptureId,
					BuildValidationReport(profilerReportPath));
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
			List<ValidationCheck> checks = new List<ValidationCheck>();
			string profilerReport = ReadText(profilerReportPath);
			string lastCsvPath = DataRecorder.LastCsvPath;
			string lastSpikeCsvPath = DataRecorder.LastSpikeCsvPath;
			ControlledTelemetrySnapshot telemetry = ReadControlledTelemetry();
			CaptureDataQualityResult dataQuality = CaptureDataQualityValidator.Validate(lastCsvPath, lastSpikeCsvPath);
			bool schemaCompatible = telemetry.Available && telemetry.SchemaVersion == ExpectedTelemetrySchemaVersion;
			double expectedUpdateMs = telemetry.ExpectedComponentUpdateMs > 0.0 ? telemetry.ExpectedComponentUpdateMs : 5.0;
			double expectedSpikeUpdateMs = telemetry.ExpectedSpikeComponentUpdateMs > 0.0 ? telemetry.ExpectedSpikeComponentUpdateMs : 50.0;
			double expectedGamePatchMs = telemetry.ExpectedGameUpdatePatchMs > 0.0 ? telemetry.ExpectedGameUpdatePatchMs : 1.0;
			int expectedAllocationBytes = telemetry.ExpectedAllocationBytesPerFrame > 0 ? telemetry.ExpectedAllocationBytesPerFrame : 256 * 1024;
			int expectedCoroutineBurst = telemetry.ExpectedCoroutineBurstCount > 0 ? telemetry.ExpectedCoroutineBurstCount : 8;
			bool allocationValidationAvailable = schemaCompatible && telemetry.AllocationCounterSupported && GCMonitor.ThreadAllocationCounterSupported;
			string allocationCapabilityDetail = $"controlled={telemetry.AllocationCounterSupported}, profiler={GCMonitor.ThreadAllocationCounterSupported}, state={ValueOrNone(telemetry.AllocationTelemetryState)}";

			checks.Add(Check("Profiler report exists", !string.IsNullOrEmpty(profilerReportPath) && File.Exists(profilerReportPath), ValueOrNone(profilerReportPath)));
			checks.Add(Check("Capture data contract", dataQuality.Passed && dataQuality.SchemaVersion == ExpectedCaptureSchemaVersion,
				dataQuality.Passed ? $"schema={dataQuality.SchemaVersion}, mainRows={dataQuality.MainRows}, spikeRows={dataQuality.SpikeRows}, duration={dataQuality.DurationSeconds:F3}s" : string.Join("; ", dataQuality.Issues)));
			checks.Add(Check("Controlled validation reason", profilerReport.Contains("controlled validation capture complete"), "report reason must be controlled validation capture complete"));
			checks.Add(Check("Controlled mod listed", profilerReport.Contains(ControlledModId) || profilerReport.Contains("OniProfiler Validation Load"), "report must list OniProfiler Validation Load"));
			checks.Add(Check("Dynamic Harmony owner attribution", profilerReport.Contains("Game.Update: " + ControlledModId), "active validation patch must appear as Game.Update: ProfilerValidationLoad"));
			checks.Add(Check("Controlled telemetry available", telemetry.Available, telemetry.Available ? $"schema={telemetry.SchemaVersion}" : telemetry.Error));
			checks.Add(Check("Controlled telemetry schema", schemaCompatible, $"actual={telemetry.SchemaVersion}, expected={ExpectedTelemetrySchemaVersion}"));
			checks.Add(Check("Controlled Harmony patch installation", schemaCompatible && telemetry.PatchInstallVerified, $"verified={telemetry.PatchInstallVerified}"));
			checks.Add(Check("Controlled Harmony patch cleanup", schemaCompatible && telemetry.PatchRemovalVerified, $"verified={telemetry.PatchRemovalVerified}"));
			checks.Add(Check("Controlled cleanup artifact", schemaCompatible && !string.IsNullOrEmpty(telemetry.LastArtifactPath) && File.Exists(telemetry.LastArtifactPath) && string.IsNullOrEmpty(telemetry.ArtifactWriteError),
				$"path={ValueOrNone(telemetry.LastArtifactPath)}, error={ValueOrNone(telemetry.ArtifactWriteError)}"));
			checks.Add(Check("Controlled workload activity", schemaCompatible && telemetry.UpdateFrames > 0 && telemetry.BurstFrames > 0 && telemetry.GameUpdatePatchFrames > 0, $"updateFrames={telemetry.UpdateFrames}, burstFrames={telemetry.BurstFrames}, gamePatchFrames={telemetry.GameUpdatePatchFrames}"));
			int frameCountDelta = Math.Abs(telemetry.UpdateFrames - telemetry.GameUpdatePatchFrames);
			checks.Add(Check("Controlled frame-count agreement", schemaCompatible && frameCountDelta <= 2, $"Update={telemetry.UpdateFrames}, Game.Update patch={telemetry.GameUpdatePatchFrames}, delta={frameCountDelta}"));
			int expectedCoroutineTotal = telemetry.BurstFrames * expectedCoroutineBurst;
			checks.Add(Check("Controlled coroutine ground truth", schemaCompatible && telemetry.CoroutineStarts == expectedCoroutineTotal, $"actual={telemetry.CoroutineStarts}, expected={expectedCoroutineTotal}"));
			checks.Add(Check("All StartCoroutine overloads exercised", schemaCompatible
				&& telemetry.IEnumeratorCoroutineStarts > 0 && telemetry.StringCoroutineStarts > 0 && telemetry.StringObjectCoroutineStarts > 0,
				$"IEnumerator={telemetry.IEnumeratorCoroutineStarts}, String={telemetry.StringCoroutineStarts}, StringObject={telemetry.StringObjectCoroutineStarts}"));
			long minimumExpectedAllocation = (long)telemetry.GameUpdatePatchFrames * expectedAllocationBytes;
			long maximumExpectedAllocation = (long)telemetry.GameUpdatePatchFrames * (expectedAllocationBytes + 4096L);
			bool allocationTelemetryValid = schemaCompatible
				&& telemetry.GameUpdatePatchFrames > 0
				&& telemetry.MinAllocatedBytes >= expectedAllocationBytes
				&& telemetry.MaxAllocatedBytes <= expectedAllocationBytes + 4096L
				&& telemetry.TotalAllocatedBytes >= minimumExpectedAllocation
				&& telemetry.TotalAllocatedBytes <= maximumExpectedAllocation;
			if (schemaCompatible && !allocationValidationAvailable)
			{
				checks.Add(Skip("Controlled allocation ground truth", "allocation counter unavailable; " + allocationCapabilityDetail));
			}
			else
			{
				checks.Add(Check("Controlled allocation ground truth", allocationTelemetryValid, $"per-frame min/max={telemetry.MinAllocatedBytes}/{telemetry.MaxAllocatedBytes} bytes, total={telemetry.TotalAllocatedBytes} bytes"));
			}
			checks.Add(Check("Validation spike threshold override", SpikeTracker.Threshold <= MaximumValidationSpikeThresholdMs, $"active threshold={SpikeTracker.Threshold:F1}ms, required <= {MaximumValidationSpikeThresholdMs:F1}ms"));

			int mainRows = 0;
			double? mainDurationSeconds = null;
			double? maxGameUpdateAllocationKB = null;
			double? totalGameUpdateAllocationKB = null;
			double? maxGameUpdateMs = null;
			bool hasProfilerSelfColumns = false;
			double? maxProfilerSelfMs = null;
			if (!string.IsNullOrEmpty(lastCsvPath) && File.Exists(lastCsvPath))
			{
				StrictCsvTable mainCsv = StrictCsvTable.Load(lastCsvPath);
				mainRows = mainCsv.RowCount;
				mainDurationSeconds = mainCsv.SumDouble("IntervalSeconds");
				maxGameUpdateAllocationKB = mainCsv.MaxDouble("GameUpdate_alloc_kb_max");
				totalGameUpdateAllocationKB = mainCsv.SumDouble("GameUpdate_alloc_kb_total");
				maxGameUpdateMs = mainCsv.MaxDouble("GameUpdate_ms_max");
				hasProfilerSelfColumns = mainCsv.HasColumn("OniProfilerSelf_ms_avg") && mainCsv.HasColumn("OniProfilerSelf_ms_max");
				maxProfilerSelfMs = mainCsv.MaxDouble("OniProfilerSelf_ms_max");
			}
			double controlledAllocationKB = telemetry.TotalAllocatedBytes / 1024.0;
			double? allocationCoverage = controlledAllocationKB > 0.0 && totalGameUpdateAllocationKB.HasValue
				? totalGameUpdateAllocationKB.Value / controlledAllocationKB : (double?)null;
			checks.Add(Check("Main CSV duration coverage", mainDurationSeconds.HasValue && mainDurationSeconds.Value >= 58.0,
				$"duration={FormatNumber(mainDurationSeconds, "F3")}s across {mainRows} rows, expected at least 58s from a completed 60-second capture"));
			if (schemaCompatible && !allocationValidationAvailable)
			{
				checks.Add(Skip("Game.Update allocation frame signal", "allocation counter unavailable; " + allocationCapabilityDetail));
				checks.Add(Skip("Game.Update allocation lower-bound coverage", "allocation counter unavailable; " + allocationCapabilityDetail));
			}
			else
			{
				checks.Add(Check("Game.Update allocation frame signal", schemaCompatible && maxGameUpdateAllocationKB.HasValue && maxGameUpdateAllocationKB.Value >= expectedAllocationBytes / 1024.0 * 0.9,
					$"interval max={FormatNumber(maxGameUpdateAllocationKB, "F1")} KB, controlled per-frame allocation={expectedAllocationBytes / 1024.0:F1} KB"));
				checks.Add(Check("Game.Update allocation lower-bound coverage", schemaCompatible && allocationCoverage.HasValue && allocationCoverage.Value >= 0.9,
					$"profiler total={FormatNumber(totalGameUpdateAllocationKB, "F1")} KB, controlled total={controlledAllocationKB:F1} KB, ratio={FormatNumber(allocationCoverage, "P1")}"));
			}
			checks.Add(Check("Game.Update timing contains controlled patch", schemaCompatible && telemetry.MaxGameUpdatePatchMs > 0.0
				&& maxGameUpdateMs.HasValue && maxGameUpdateMs.Value >= telemetry.MaxGameUpdatePatchMs * 0.9,
				$"profiler max={FormatNumber(maxGameUpdateMs, "F3")}ms, controlled postfix max={telemetry.MaxGameUpdatePatchMs:F3}ms"));
			checks.Add(Check("Profiler self overhead columns", hasProfilerSelfColumns, "main CSV must include OniProfilerSelf_ms_avg and OniProfilerSelf_ms_max"));
			checks.Add(Check("Profiler self overhead signal", maxProfilerSelfMs.HasValue && maxProfilerSelfMs.Value > 0.0,
				$"max={FormatNumber(maxProfilerSelfMs, "F3")}ms, scope is frame-end bookkeeping and visible overlay drawing"));

			int spikeRows = 0;
			int? controlledMethodRows = null;
			int? controlledOwnerRows = null;
			int? controlledCoroutineRows = null;
			double? totalCoroutineStartsMax = null;
			double? controlledCoroutineStartsMax = null;
			double? totalObservedCoroutineCalls = null;
			double? totalControlledCoroutineCalls = null;
			bool hasSpikeProfilerSelfColumn = false;
			double? profilerControlledUpdateMax = null;
			double? profilerControlledOwnerMax = null;
			double? bulkDroppedMax = null;
			double? coroutineDroppedMax = null;
			if (!string.IsNullOrEmpty(lastSpikeCsvPath) && File.Exists(lastSpikeCsvPath))
			{
				StrictCsvTable spikeCsv = StrictCsvTable.Load(lastSpikeCsvPath);
				spikeRows = spikeCsv.RowCount;
				controlledMethodRows = spikeCsv.CountContains("BulkUpdateTop5", ControlledComponent);
				controlledOwnerRows = spikeCsv.CountContains("BulkUpdateOwners", ControlledModId);
				controlledCoroutineRows = spikeCsv.CountContains("CoroutineTop5", ControlledCoroutineTagPrefix);
				totalCoroutineStartsMax = spikeCsv.MaxDouble("ObservedStartCoroutineCalls");
				controlledCoroutineStartsMax = spikeCsv.MaxTaggedSum("CoroutineTop5", ControlledCoroutineTagPrefix);
				totalObservedCoroutineCalls = spikeCsv.SumDouble("ObservedStartCoroutineCalls");
				totalControlledCoroutineCalls = spikeCsv.SumTaggedDouble("CoroutineTop5", ControlledCoroutineTagPrefix);
				hasSpikeProfilerSelfColumn = spikeCsv.HasColumn("OniProfilerSelf_ms");
				profilerControlledUpdateMax = spikeCsv.MaxTaggedDouble("BulkUpdateTop5", ControlledComponent);
				profilerControlledOwnerMax = spikeCsv.MaxTaggedDouble("BulkUpdateOwners", ControlledModId);
				bulkDroppedMax = spikeCsv.MaxDouble("BulkUpdateDroppedCalls");
				coroutineDroppedMax = spikeCsv.MaxDouble("CoroutineDroppedStarts");
			}
			double minimumControlledSpikeMs = expectedSpikeUpdateMs * 0.8;
			checks.Add(Check("Spike CSV rows", spikeRows >= 1, $"rows={spikeRows}"));
			checks.Add(Check("Bulk Update method attribution", controlledMethodRows.HasValue && controlledMethodRows.Value >= 1,
				$"rows containing {ControlledComponent}={FormatNumber(controlledMethodRows)}"));
			checks.Add(Check("Bulk Update owner attribution", controlledOwnerRows.HasValue && controlledOwnerRows.Value >= 1,
				$"rows containing {ControlledModId} owner={FormatNumber(controlledOwnerRows)}"));
			checks.Add(Check("Controlled Update spike magnitude", schemaCompatible && profilerControlledUpdateMax.HasValue
				&& profilerControlledUpdateMax.Value >= minimumControlledSpikeMs,
				$"profiler max={FormatNumber(profilerControlledUpdateMax, "F1")}ms, expected at least {minimumControlledSpikeMs:F1}ms"));
			checks.Add(Check("Controlled owner spike magnitude", schemaCompatible && profilerControlledOwnerMax.HasValue
				&& profilerControlledOwnerMax.Value >= minimumControlledSpikeMs,
				$"profiler owner max={FormatNumber(profilerControlledOwnerMax, "F1")}ms, expected at least {minimumControlledSpikeMs:F1}ms"));
			double? updateSpikeDelta = telemetry.Available && profilerControlledUpdateMax.HasValue
				? Math.Abs(profilerControlledUpdateMax.Value - telemetry.MaxSpikeComponentUpdateMs) : (double?)null;
			double? updateSpikeTolerance = telemetry.Available ? Math.Max(5.0, telemetry.MaxSpikeComponentUpdateMs * 0.2) : (double?)null;
			checks.Add(Check("Measured-vs-ground-truth Update spike", schemaCompatible && profilerControlledUpdateMax.HasValue
				&& updateSpikeDelta.HasValue && updateSpikeTolerance.HasValue && updateSpikeDelta.Value <= updateSpikeTolerance.Value,
				schemaCompatible ? $"profiler={FormatNumber(profilerControlledUpdateMax, "F1")}ms, groundTruth={telemetry.MaxSpikeComponentUpdateMs:F1}ms, delta={FormatNumber(updateSpikeDelta, "F1")}ms, tolerance={FormatNumber(updateSpikeTolerance, "F1")}ms" : "controlled telemetry unavailable or incompatible"));
			checks.Add(Check("Controlled coroutine attribution", schemaCompatible && controlledCoroutineRows.HasValue && controlledCoroutineRows.Value >= 1
				&& controlledCoroutineStartsMax.HasValue && controlledCoroutineStartsMax.Value > 0.0,
				$"rows={FormatNumber(controlledCoroutineRows)}, controlled top-list burst sum={FormatNumber(controlledCoroutineStartsMax, "F0")}, expected starts={expectedCoroutineBurst}, all-coroutine max={FormatNumber(totalCoroutineStartsMax, "F0")}"));
			checks.Add(Check("Observed coroutine lower bound", schemaCompatible && totalObservedCoroutineCalls.HasValue
				&& totalObservedCoroutineCalls.Value + 0.5 >= telemetry.CoroutineStarts,
				$"all observed calls={FormatNumber(totalObservedCoroutineCalls, "F0")}, controlled ground truth={telemetry.CoroutineStarts}, controlled calls visible in top lists={FormatNumber(totalControlledCoroutineCalls, "F0")}"));
			checks.Add(Check("Attribution capture completeness", bulkDroppedMax.HasValue && bulkDroppedMax.Value == 0.0
				&& coroutineDroppedMax.HasValue && coroutineDroppedMax.Value == 0.0,
				$"bulk dropped max={FormatNumber(bulkDroppedMax, "F0")}, coroutine dropped max={FormatNumber(coroutineDroppedMax, "F0")}"));
			checks.Add(Check("Spike CSV profiler self overhead column", hasSpikeProfilerSelfColumn, "spike CSV must include OniProfilerSelf_ms"));

			bool allPassed = true;
			bool hasSkippedChecks = false;
			foreach (ValidationCheck check in checks)
			{
				if (check.Skipped)
				{
					hasSkippedChecks = true;
				}
				else
				{
					allPassed &= check.Passed;
				}
			}

			StringBuilder report = new StringBuilder(6144);
			report.AppendLine("OniProfiler Controlled Validation");
			report.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			report.AppendLine("Result: " + (allPassed ? (hasSkippedChecks ? "PASS WITH SKIPS" : "PASS") : "FAIL"));
			report.AppendLine();
			report.AppendLine("Artifacts");
			report.AppendLine("Profiler report: " + ValueOrNone(profilerReportPath));
			report.AppendLine("Main CSV: " + ValueOrNone(lastCsvPath));
			report.AppendLine("Spike CSV: " + ValueOrNone(lastSpikeCsvPath));
			report.AppendLine("Validation harness artifact: " + ValueOrNone(telemetry.LastArtifactPath));
			report.AppendLine();
			report.AppendLine("Expected controlled load");
			report.AppendLine($"- {ControlledComponent}.Update burns {expectedUpdateMs:F1}ms every frame and {expectedSpikeUpdateMs:F1}ms total on periodic burst frames.");
			if (allocationValidationAvailable)
			{
				report.AppendLine($"- {ControlledModId} dynamically patches Game.Update, burns {expectedGamePatchMs:F1}ms, and allocates {expectedAllocationBytes / 1024.0:F1} KB per frame only during Validate.");
			}
			else
			{
				report.AppendLine($"- {ControlledModId} dynamically patches Game.Update and burns {expectedGamePatchMs:F1}ms. Synthetic allocation is disabled because this runtime cannot measure it reliably.");
			}
			report.AppendLine($"- {ControlledModId} starts {expectedCoroutineBurst} coroutines per burst across all three StartCoroutine overloads.");
			report.AppendLine("- OniProfiler reports its frame-end bookkeeping and visible overlay drawing cost as OniProfilerSelf.");
			report.AppendLine();
			report.AppendLine("Accuracy calibration");
			if (telemetry.Available)
			{
				report.AppendLine($"Telemetry schema: {telemetry.SchemaVersion} (expected {ExpectedTelemetrySchemaVersion})");
				report.AppendLine($"Ground truth Update/Game.Update patch frames: {telemetry.UpdateFrames}/{telemetry.GameUpdatePatchFrames}");
				report.AppendLine($"Ground truth burst frames: {telemetry.BurstFrames}");
				report.AppendLine($"Ground truth component Update max: {telemetry.MaxComponentUpdateMs:F3}ms");
				report.AppendLine($"Ground truth spike component Update max: {telemetry.MaxSpikeComponentUpdateMs:F3}ms");
				report.AppendLine($"Ground truth Game.Update postfix max: {telemetry.MaxGameUpdatePatchMs:F3}ms");
				report.AppendLine($"Ground truth coroutine starts: {telemetry.CoroutineStarts}");
				report.AppendLine("Allocation counter support: " + allocationCapabilityDetail);
				if (allocationValidationAvailable)
				{
					report.AppendLine($"Ground truth allocation total: {telemetry.TotalAllocatedBytes} bytes ({controlledAllocationKB:F1} KB)");
					report.AppendLine($"Ground truth allocation per-frame min/max: {telemetry.MinAllocatedBytes}/{telemetry.MaxAllocatedBytes} bytes");
					report.AppendLine($"Profiler Game.Update allocation total: {FormatNumber(totalGameUpdateAllocationKB, "F1")} KB ({FormatNumber(allocationCoverage, "P1")} of controlled lower bound)");
				}
				else
				{
					report.AppendLine("Allocation validation skipped; no synthetic per-frame allocation workload was generated.");
				}
				report.AppendLine($"Profiler Game.Update max: {FormatNumber(maxGameUpdateMs, "F3")}ms");
				report.AppendLine($"Profiler controlled Update/owner max: {FormatNumber(profilerControlledUpdateMax, "F3")}/{FormatNumber(profilerControlledOwnerMax, "F3")}ms");
				report.AppendLine($"Measured-vs-ground-truth Update spike delta: {FormatNumber(updateSpikeDelta, "F3")}ms");
				report.AppendLine($"Profiler controlled coroutine top-list burst sum: {FormatNumber(controlledCoroutineStartsMax, "F0")}");
				report.AppendLine($"Profiler controlled coroutine calls visible in top lists: {FormatNumber(totalControlledCoroutineCalls, "F0")} (all observed: {FormatNumber(totalObservedCoroutineCalls, "F0")})");
				report.AppendLine($"Validation spike threshold: {SpikeTracker.Threshold:F1}ms");
			}
			else
			{
				report.AppendLine("Ground truth telemetry unavailable: " + telemetry.Error);
			}
			report.AppendLine();
			report.AppendLine("Profiler overhead summary");
			report.AppendLine($"OniProfilerSelf max: {FormatNumber(maxProfilerSelfMs, "F3")}ms");
			report.AppendLine("Scope: frame-end bookkeeping and visible overlay drawing, not every Harmony dispatch inside patched methods.");
			report.AppendLine();
			report.AppendLine("Checks");
			foreach (ValidationCheck check in checks)
			{
				string status = check.Skipped ? "SKIP" : (check.Passed ? "PASS" : "FAIL");
				report.AppendLine("[" + status + "] " + check.Name + ": " + check.Detail);
			}
			if (!allPassed)
			{
				report.AppendLine();
				report.AppendLine("A FAIL means this capture does not prove the corresponding profiler path. Do not treat partial signal as validation.");
			}
			else if (hasSkippedChecks)
			{
				report.AppendLine();
				report.AppendLine("Skipped checks are unsupported on this runtime and are not counted as proof. All supported validation paths passed.");
			}
			return report.ToString();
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

		private static ValidationCheck Skip(string name, string detail)
		{
			return new ValidationCheck
			{
				Name = name,
				Passed = false,
				Skipped = true,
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

		private static string FormatNumber(double? value, string format)
		{
			return value.HasValue ? value.Value.ToString(format, CultureInfo.InvariantCulture) : "unavailable";
		}

		private static string FormatNumber(int? value)
		{
			return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "unavailable";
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
					GameUpdatePatchFrames = GetStaticInt(type, "GameUpdatePatchFrames"),
					AllocationCounterSupported = GetStaticBool(type, "AllocationCounterSupported"),
					TotalAllocatedBytes = GetStaticLong(type, "TotalAllocatedBytes"),
					MinAllocatedBytes = GetStaticLong(type, "MinAllocatedBytes"),
					MaxAllocatedBytes = GetStaticLong(type, "MaxAllocatedBytes"),
					MaxComponentUpdateMs = GetStaticDouble(type, "MaxComponentUpdateMs"),
					MaxSpikeComponentUpdateMs = GetStaticDouble(type, "MaxSpikeComponentUpdateMs"),
					MaxGameUpdatePatchMs = GetStaticDouble(type, "MaxGameUpdatePatchMs"),
					ExpectedAllocationBytesPerFrame = GetStaticInt(type, "ExpectedAllocationBytesPerFrame"),
					ExpectedCoroutineBurstCount = GetStaticInt(type, "ExpectedCoroutineBurstCount"),
					ExpectedComponentUpdateMs = GetStaticDouble(type, "ExpectedComponentUpdateMs"),
					ExpectedSpikeComponentUpdateMs = GetStaticDouble(type, "ExpectedSpikeComponentUpdateMs"),
					ExpectedGameUpdatePatchMs = GetStaticDouble(type, "ExpectedGameUpdatePatchMs"),
					PatchInstallVerified = GetStaticBool(type, "PatchInstallVerified"),
					PatchRemovalVerified = GetStaticBool(type, "PatchRemovalVerified"),
					LastArtifactPath = GetStaticString(type, "LastArtifactPath"),
					ArtifactWriteError = GetStaticString(type, "ArtifactWriteError"),
					AllocationTelemetryState = GetStaticString(type, "AllocationTelemetryState"),
					IEnumeratorCoroutineStarts = GetStaticInt(type, "IEnumeratorCoroutineStarts"),
					StringCoroutineStarts = GetStaticInt(type, "StringCoroutineStarts"),
					StringObjectCoroutineStarts = GetStaticInt(type, "StringObjectCoroutineStarts")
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

		private static bool GetStaticBool(Type type, string name)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public);
			if (field != null)
			{
				return Convert.ToBoolean(field.GetValue(null), CultureInfo.InvariantCulture);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property != null)
			{
				return Convert.ToBoolean(property.GetValue(null, null), CultureInfo.InvariantCulture);
			}
			return false;
		}

		private static long GetStaticLong(Type type, string name)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public);
			if (field != null)
			{
				return Convert.ToInt64(field.GetValue(null), CultureInfo.InvariantCulture);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property != null)
			{
				return Convert.ToInt64(property.GetValue(null, null), CultureInfo.InvariantCulture);
			}
			return 0L;
		}

		private static string GetStaticString(Type type, string name)
		{
			FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public);
			if (field != null)
			{
				return Convert.ToString(field.GetValue(null), CultureInfo.InvariantCulture);
			}
			PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property != null)
			{
				return Convert.ToString(property.GetValue(null, null), CultureInfo.InvariantCulture);
			}
			return null;
		}
	}
}
