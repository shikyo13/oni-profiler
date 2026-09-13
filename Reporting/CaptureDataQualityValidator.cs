using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OniProfiler.Timing;

namespace OniProfiler.Reporting
{
	internal sealed class CaptureDataQualityResult
	{
		public readonly List<string> Issues = new List<string>();

		public string CaptureId;

		public string SchemaVersion;

		public double DurationSeconds;

		public int MainRows;

		public int SpikeRows;

		public long FirstFrameId;

		public long LastFrameId;

		public bool Passed => Issues.Count == 0;
	}

	internal static class CaptureDataQualityValidator
	{
		private const string ExpectedSchemaVersion = "3";

		private static readonly LoopPhase[] TopLevelPhases =
		{
			LoopPhase.TimeUpdate,
			LoopPhase.Initialization,
			LoopPhase.EarlyUpdate,
			LoopPhase.FixedUpdate,
			LoopPhase.PreUpdate,
			LoopPhase.Update,
			LoopPhase.PreLateUpdate,
			LoopPhase.PostLateUpdate
		};

		public static CaptureDataQualityResult Validate(string mainPath, string spikePath)
		{
			CaptureDataQualityResult result = new CaptureDataQualityResult();
			CsvTable main = Load(mainPath, "Main CSV", result);
			CsvTable spikes = Load(spikePath, "Spike CSV", result);
			if (main != null)
			{
				ValidateMain(main, result);
			}
			if (spikes != null)
			{
				ValidateSpikes(spikes, result);
			}
			return result;
		}

		private static CsvTable Load(string path, string label, CaptureDataQualityResult result)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				result.Issues.Add(label + " is missing");
				return null;
			}
			try
			{
				return CsvTable.Load(path);
			}
			catch (Exception ex)
			{
				result.Issues.Add(label + " contract failure: " + ex.Message);
				return null;
			}
		}

		private static void ValidateMain(CsvTable csv, CaptureDataQualityResult result)
		{
			result.MainRows = csv.RowCount;
			List<string> required = new List<string>
			{
				"SchemaVersion", "CaptureId", "RowId", "TimestampLocal", "CaptureElapsedSeconds", "IntervalSeconds",
				"FrameStartId", "FrameEndId", "Cycle", "FPS", "FrameSamples", "FrameMs_min", "FrameMs_max", "FrameMs_total", "SpikeThresholdMs",
				"Dupes", "NonDupeBrains", "Pickupables", "Buildings", "GasPipes", "LiquidPipes", "Conveyors", "JetSuitFlyers", "NonHoverDupes", "Sim200msSubs", "Sim1000msSubs",
				"HeapMB", "HeapSampleAgeSeconds", "MainThreadAllocKB_total", "MainThreadAllocRateKBps",
				"GC_Gen0_CountDelta", "GC_Gen1_CountDelta", "GC_Gen2_CountDelta",
				"BulkUpdateObservedCalls_total", "BulkUpdateDroppedCalls_total", "ObservedStartCoroutineCalls_total", "CoroutineDroppedStarts_total",
				"CustomTimingObserved_total", "CustomTimingDropped_total", "CustomCounterObserved_total", "CustomCounterDropped_total",
				"Probe_SystemDetail", "Probe_BulkUpdate", "Probe_Coroutines", "Probe_Allocations", "AllocationCounterAvailable",
				"TimingInstalledMethods", "BulkInstalledMethods", "CoroutineInstalledMethods", "AvailablePlayerLoopPhases", "TimingCountSource", "AllocationCountSource", "FrameIdSource"
			};
			for (int i = 0; i < (int)TimingKey.COUNT; i++)
			{
				string key = ((TimingKey)i).ToString();
				required.Add(key + "_timing_installed");
				required.Add(key + "_ms_avg");
				required.Add(key + "_ms_max");
				required.Add(key + "_ms_total");
				required.Add(key + "_samples");
				required.Add(key + "_active_frames");
				required.Add(key + "_calls");
				required.Add(key + "_allocation_available");
				required.Add(key + "_alloc_kb_avg");
				required.Add(key + "_alloc_kb_max");
				required.Add(key + "_alloc_kb_total");
				required.Add(key + "_alloc_samples");
				required.Add(key + "_alloc_active_frames");
				required.Add(key + "_alloc_observations");
			}
			if (!RequireColumns(csv, required, "Main CSV", result))
			{
				return;
			}
			if (csv.RowCount == 0)
			{
				result.Issues.Add("Main CSV has no data rows");
				return;
			}

			int schemaErrors = 0;
			int identityErrors = 0;
			int clockErrors = 0;
			int frameErrors = 0;
			int footprintErrors = 0;
			int censusErrors = 0;
			int timingErrors = 0;
			int allocationErrors = 0;
			int gcErrors = 0;
			string captureId = null;
			string observedSchemaVersion = null;
			double cumulativeDuration = 0.0;
			long previousRowId = 0L;
			long previousEndFrame = 0L;
			DateTimeOffset previousTimestamp = DateTimeOffset.MinValue;

			for (int rowIndex = 0; rowIndex < csv.Rows.Length; rowIndex++)
			{
				string[] row = csv.Rows[rowIndex];
				string rowSchemaVersion = csv.Get(row, "SchemaVersion");
				if (observedSchemaVersion == null)
				{
					observedSchemaVersion = rowSchemaVersion;
				}
				if (rowSchemaVersion != ExpectedSchemaVersion || rowSchemaVersion != observedSchemaVersion)
				{
					schemaErrors++;
				}
				string rowCaptureId = csv.Get(row, "CaptureId");
				if (string.IsNullOrEmpty(rowCaptureId))
				{
					identityErrors++;
				}
				else if (captureId == null)
				{
					captureId = rowCaptureId;
				}
				else if (!string.Equals(captureId, rowCaptureId, StringComparison.Ordinal))
				{
					identityErrors++;
				}

				long rowId = 0L;
				long startFrame = 0L;
				long endFrame = 0L;
				int frames = 0;
				double elapsed = 0.0;
				double interval = 0.0;
				double fps = 0.0;
				double frameMin = 0.0;
				double frameMax = 0.0;
				double frameTotal = 0.0;
				double threshold = 0.0;
				double heap = 0.0;
				double heapAge = 0.0;
				DateTimeOffset timestamp = DateTimeOffset.MinValue;
				bool coreValid = TryPositiveLong(csv.Get(row, "RowId"), out rowId)
					&& rowId == previousRowId + 1L
					&& DateTimeOffset.TryParse(csv.Get(row, "TimestampLocal"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out timestamp)
					&& timestamp >= previousTimestamp
					&& TryFinite(csv.Get(row, "CaptureElapsedSeconds"), out elapsed) && elapsed > 0.0
					&& TryFinite(csv.Get(row, "IntervalSeconds"), out interval) && interval > 0.0
					&& TryPositiveLong(csv.Get(row, "FrameStartId"), out startFrame)
					&& TryPositiveLong(csv.Get(row, "FrameEndId"), out endFrame) && endFrame >= startFrame
					&& TryPositiveInt(csv.Get(row, "FrameSamples"), out frames)
					&& endFrame - startFrame + 1L == frames
					&& (previousEndFrame == 0L || startFrame == previousEndFrame + 1L)
					&& TryFinite(csv.Get(row, "FPS"), out fps) && fps >= 0.0
					&& TryFinite(csv.Get(row, "FrameMs_min"), out frameMin) && frameMin > 0.0
					&& TryFinite(csv.Get(row, "FrameMs_max"), out frameMax) && frameMax >= frameMin
					&& TryFinite(csv.Get(row, "FrameMs_total"), out frameTotal) && frameTotal > 0.0
					&& TryFinite(csv.Get(row, "SpikeThresholdMs"), out threshold) && threshold > 0.0
					&& (IsBlank(csv.Get(row, "Cycle")) || TryNonNegativeInt(csv.Get(row, "Cycle"), out _))
					&& TryFinite(csv.Get(row, "HeapMB"), out heap) && heap >= 0.0
					&& TryFinite(csv.Get(row, "HeapSampleAgeSeconds"), out heapAge) && heapAge >= 0.0;
				if (!coreValid)
				{
					frameErrors++;
					continue;
				}

				previousRowId = rowId;
				previousTimestamp = timestamp;
				previousEndFrame = endFrame;
				if (result.FirstFrameId == 0L)
				{
					result.FirstFrameId = startFrame;
				}
				result.LastFrameId = endFrame;
				cumulativeDuration += interval;
				if (Math.Abs(elapsed - cumulativeDuration) > 0.025
					|| Math.Abs(fps - frames / interval) > 0.025
					|| Math.Abs(frameTotal - interval * 1000.0) > Math.Max(0.025, frames * 0.001 + 0.01)
					|| frameMin * frames > frameTotal + frames * 0.001 + 0.01
					|| frameMax * frames < frameTotal - frames * 0.001 - 0.01)
				{
					clockErrors++;
				}

				if (!ValidateCensus(csv, row))
				{
					censusErrors++;
				}
				if (!TryFlag(csv.Get(row, "Probe_SystemDetail"), out bool systemDetail)
					|| !TryFlag(csv.Get(row, "Probe_BulkUpdate"), out bool bulkEnabled)
					|| !TryFlag(csv.Get(row, "Probe_Coroutines"), out bool coroutinesEnabled)
					|| !TryFlag(csv.Get(row, "Probe_Allocations"), out bool allocationsEnabled)
					|| !TryFlag(csv.Get(row, "AllocationCounterAvailable"), out bool allocationCounterAvailable)
					|| !TryNonNegativeInt(csv.Get(row, "TimingInstalledMethods"), out int timingInstalledMethods) || timingInstalledMethods < 2
					|| !TryNonNegativeInt(csv.Get(row, "BulkInstalledMethods"), out int bulkInstalledMethods)
					|| !TryNonNegativeInt(csv.Get(row, "CoroutineInstalledMethods"), out int coroutineInstalledMethods)
					|| !TryNonNegativeInt(csv.Get(row, "AvailablePlayerLoopPhases"), out int availablePhases) || availablePhases < 1 || availablePhases > (int)LoopPhase.COUNT
					|| (!bulkEnabled && bulkInstalledMethods != 0)
					|| (bulkEnabled && bulkInstalledMethods <= 0)
					|| (!coroutinesEnabled && coroutineInstalledMethods != 0)
					|| (coroutinesEnabled && coroutineInstalledMethods <= 0)
					|| csv.Get(row, "TimingCountSource") != "core" || csv.Get(row, "AllocationCountSource") != "core" || csv.Get(row, "FrameIdSource") != "core")
				{
					footprintErrors++;
					continue;
				}

				for (int i = 0; i < (int)TimingKey.COUNT; i++)
				{
					TimingKey key = (TimingKey)i;
					if (!ValidateTimingGroup(csv, row, key, frames, out bool timingInstalled, out int activeFrames, out long calls))
					{
						timingErrors++;
					}
					bool basicKey = key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate || key == TimingKey.OniProfilerSelf;
					if (basicKey && !timingInstalled || !basicKey && !systemDetail && timingInstalled
						|| (key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate) && (activeFrames != frames || calls < frames))
					{
						timingErrors++;
					}
					if (!ValidateAllocationGroup(csv, row, key, frames, out bool allocationAvailable, out _, out _)
						|| allocationAvailable && (!allocationCounterAvailable || !allocationsEnabled || !timingInstalled || key == TimingKey.OniProfilerSelf || TimingKeyMetadata.IsAsyncWorker(key)))
					{
						allocationErrors++;
					}
				}

				double mainAllocatedKB = 0.0;
				double mainAllocationRate = 0.0;
				bool mainAllocationPresent = TryFinite(csv.Get(row, "MainThreadAllocKB_total"), out mainAllocatedKB)
					&& TryFinite(csv.Get(row, "MainThreadAllocRateKBps"), out mainAllocationRate);
				if (allocationCounterAvailable)
				{
					if (!mainAllocationPresent || mainAllocatedKB < 0.0 || mainAllocationRate < 0.0
						|| Math.Abs(mainAllocationRate - mainAllocatedKB / interval) > 0.002 + 0.0006 / interval)
					{
						allocationErrors++;
					}
				}
				else if (!IsBlank(csv.Get(row, "MainThreadAllocKB_total")) || !IsBlank(csv.Get(row, "MainThreadAllocRateKBps")))
				{
					allocationErrors++;
				}

				if (!ValidateOptionalCounterTriplet(csv.Get(row, "GC_Gen0_CountDelta"), csv.Get(row, "GC_Gen1_CountDelta"), csv.Get(row, "GC_Gen2_CountDelta")))
				{
					gcErrors++;
				}
				if ((!bulkEnabled && (!IsBlank(csv.Get(row, "BulkUpdateObservedCalls_total")) || !IsBlank(csv.Get(row, "BulkUpdateDroppedCalls_total"))))
					|| (bulkEnabled && (!TryNonNegativeLong(csv.Get(row, "BulkUpdateObservedCalls_total"), out _)
						|| !TryNonNegativeLong(csv.Get(row, "BulkUpdateDroppedCalls_total"), out _)))
					|| (!coroutinesEnabled && (!IsBlank(csv.Get(row, "ObservedStartCoroutineCalls_total")) || !IsBlank(csv.Get(row, "CoroutineDroppedStarts_total"))))
					|| (coroutinesEnabled && (!TryNonNegativeLong(csv.Get(row, "ObservedStartCoroutineCalls_total"), out _)
						|| !TryNonNegativeLong(csv.Get(row, "CoroutineDroppedStarts_total"), out _)))
					|| !TryNonNegativeLong(csv.Get(row, "CustomTimingObserved_total"), out _)
					|| !TryNonNegativeLong(csv.Get(row, "CustomTimingDropped_total"), out _)
					|| !TryNonNegativeLong(csv.Get(row, "CustomCounterObserved_total"), out _)
					|| !TryNonNegativeLong(csv.Get(row, "CustomCounterDropped_total"), out _))
				{
					footprintErrors++;
				}
			}

			result.CaptureId = captureId;
			result.SchemaVersion = observedSchemaVersion;
			result.DurationSeconds = cumulativeDuration;
			AddCount(result, "Main CSV schema version is not 3", schemaErrors);
			AddCount(result, "Main CSV capture or row identity is invalid", identityErrors);
			AddCount(result, "Main CSV interval clocks or FPS are inconsistent", clockErrors);
			AddCount(result, "Main CSV frame ranges or core values are invalid", frameErrors);
			AddCount(result, "Main CSV instrumentation footprint is inconsistent", footprintErrors);
			AddCount(result, "Entity census values or derived counts are inconsistent", censusErrors);
			AddCount(result, "Timing installed, observed, call, or aggregate fields are inconsistent", timingErrors);
			AddCount(result, "Allocation availability, observations, or aggregates are inconsistent", allocationErrors);
			AddCount(result, "GC collection-count delta fields are inconsistent", gcErrors);
		}

		private static void ValidateSpikes(CsvTable csv, CaptureDataQualityResult result)
		{
			result.SpikeRows = csv.RowCount;
			List<string> required = new List<string>
			{
				"SchemaVersion", "CaptureId", "RowId", "SpikeId", "FrameId", "TimestampLocal", "CaptureElapsedSeconds", "SpikeThresholdMs", "FrameMs",
				"GC_Gen0_CountDelta", "GC_Gen1_CountDelta", "GC_Gen2_CountDelta", "FrameIntervalOutsideMeasuredTopLevelPhases_ms",
				"GameUpdateStartMinusPriorGameLateUpdateEnd_ms", "Gen2CountDelta_GameUpdateStartToFrameSample",
				"BulkUpdateTop5", "BulkUpdateObservedCalls", "BulkUpdateDroppedCalls", "ObservedStartCoroutineCalls", "CoroutineDroppedStarts", "CoroutineTop5", "HarmonyPatchOwners", "BulkUpdateOwners",
				"CustomTimingTop5", "CustomTimingObserved", "CustomTimingDropped", "CustomCounterTop5", "CustomCounterObserved", "CustomCounterDropped", "UnityUnscaledDelta_ms",
				"Probe_SystemDetail", "Probe_BulkUpdate", "Probe_Coroutines", "Probe_Allocations", "AllocationCounterAvailable",
				"TimingInstalledMethods", "BulkInstalledMethods", "CoroutineInstalledMethods", "AvailablePlayerLoopPhases", "TimingCountSource", "AllocationCountSource", "FrameIdSource"
			};
			for (int i = 0; i < (int)TimingKey.COUNT; i++)
			{
				string key = ((TimingKey)i).ToString();
				required.Add(key + "_timing_installed");
				required.Add(key + "_ms");
				required.Add(key + "_calls");
				required.Add(key + "_allocation_available");
				required.Add(key + "_alloc_kb");
				required.Add(key + "_alloc_observations");
			}
			for (int i = 0; i < (int)LoopPhase.COUNT; i++)
			{
				required.Add("Phase_" + PlayerLoopTimings.GetPhaseName((LoopPhase)i) + "_ms");
			}
			if (!RequireColumns(csv, required, "Spike CSV", result))
			{
				return;
			}

			int schemaErrors = 0;
			int identityErrors = 0;
			int numericErrors = 0;
			int footprintErrors = 0;
			int availabilityErrors = 0;
			int phaseErrors = 0;
			int attributionErrors = 0;
			long previousRowId = 0L;
			long previousSpikeId = 0L;
			long previousFrameId = 0L;
			double previousElapsed = -1.0;
			DateTimeOffset previousTimestamp = DateTimeOffset.MinValue;

			for (int rowIndex = 0; rowIndex < csv.Rows.Length; rowIndex++)
			{
				string[] row = csv.Rows[rowIndex];
				if (csv.Get(row, "SchemaVersion") != ExpectedSchemaVersion)
				{
					schemaErrors++;
				}
				if (string.IsNullOrEmpty(result.CaptureId) || csv.Get(row, "CaptureId") != result.CaptureId)
				{
					identityErrors++;
				}
				long rowId = 0L;
				long spikeId = 0L;
				long frameId = 0L;
				DateTimeOffset timestamp = DateTimeOffset.MinValue;
				bool identityValid = TryPositiveLong(csv.Get(row, "RowId"), out rowId) && rowId == previousRowId + 1L
					&& TryPositiveLong(csv.Get(row, "SpikeId"), out spikeId) && spikeId == previousSpikeId + 1L
					&& TryPositiveLong(csv.Get(row, "FrameId"), out frameId) && frameId > previousFrameId
					&& frameId >= result.FirstFrameId && frameId <= result.LastFrameId
					&& DateTimeOffset.TryParse(csv.Get(row, "TimestampLocal"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out timestamp)
					&& timestamp >= previousTimestamp;
				if (!identityValid)
				{
					identityErrors++;
					continue;
				}
				previousRowId = rowId;
				previousSpikeId = spikeId;
				previousFrameId = frameId;
				previousTimestamp = timestamp;

				double elapsed = 0.0;
				double threshold = 0.0;
				double frameMs = 0.0;
				bool numericValid = TryFinite(csv.Get(row, "CaptureElapsedSeconds"), out elapsed) && elapsed >= 0.0 && elapsed + 0.001 >= previousElapsed && elapsed <= result.DurationSeconds + 0.1
					&& TryFinite(csv.Get(row, "SpikeThresholdMs"), out threshold) && threshold > 0.0
					&& TryFinite(csv.Get(row, "FrameMs"), out frameMs) && frameMs > threshold
					&& TryFinite(csv.Get(row, "UnityUnscaledDelta_ms"), out double unityDelta) && unityDelta >= 0.0
					&& (IsBlank(csv.Get(row, "GameUpdateStartMinusPriorGameLateUpdateEnd_ms")) || TryFinite(csv.Get(row, "GameUpdateStartMinusPriorGameLateUpdateEnd_ms"), out double gap) && gap >= 0.0)
					&& (IsBlank(csv.Get(row, "Gen2CountDelta_GameUpdateStartToFrameSample")) || TryNonNegativeInt(csv.Get(row, "Gen2CountDelta_GameUpdateStartToFrameSample"), out _))
					&& ValidateOptionalCounterTriplet(csv.Get(row, "GC_Gen0_CountDelta"), csv.Get(row, "GC_Gen1_CountDelta"), csv.Get(row, "GC_Gen2_CountDelta"));
				if (!numericValid)
				{
					numericErrors++;
					continue;
				}
				previousElapsed = elapsed;

				if (!TryFlag(csv.Get(row, "Probe_SystemDetail"), out bool systemDetail)
					|| !TryFlag(csv.Get(row, "Probe_BulkUpdate"), out bool bulkEnabled)
					|| !TryFlag(csv.Get(row, "Probe_Coroutines"), out bool coroutinesEnabled)
					|| !TryFlag(csv.Get(row, "Probe_Allocations"), out bool allocationsEnabled)
					|| !TryFlag(csv.Get(row, "AllocationCounterAvailable"), out bool allocationCounterAvailable)
					|| !TryNonNegativeInt(csv.Get(row, "TimingInstalledMethods"), out int timingInstalledMethods) || timingInstalledMethods < 2
					|| !TryNonNegativeInt(csv.Get(row, "BulkInstalledMethods"), out int bulkInstalledMethods)
					|| !TryNonNegativeInt(csv.Get(row, "CoroutineInstalledMethods"), out int coroutineInstalledMethods)
					|| !TryNonNegativeInt(csv.Get(row, "AvailablePlayerLoopPhases"), out int availablePhases) || availablePhases < 1 || availablePhases > (int)LoopPhase.COUNT
					|| (!bulkEnabled && bulkInstalledMethods != 0)
					|| (bulkEnabled && bulkInstalledMethods <= 0)
					|| (!coroutinesEnabled && coroutineInstalledMethods != 0)
					|| (coroutinesEnabled && coroutineInstalledMethods <= 0)
					|| csv.Get(row, "TimingCountSource") != "core" || csv.Get(row, "AllocationCountSource") != "core" || csv.Get(row, "FrameIdSource") != "core")
				{
					footprintErrors++;
					continue;
				}

				for (int i = 0; i < (int)TimingKey.COUNT; i++)
				{
					TimingKey key = (TimingKey)i;
					string prefix = key.ToString();
					if (!TryFlag(csv.Get(row, prefix + "_timing_installed"), out bool installed))
					{
						availabilityErrors++;
						continue;
					}
					string callsValue = csv.Get(row, prefix + "_calls");
					string timingValue = csv.Get(row, prefix + "_ms");
					if (!installed)
					{
						if (!IsBlank(callsValue) || !IsBlank(timingValue))
						{
							availabilityErrors++;
						}
					}
					else if (!TryNonNegativeLong(callsValue, out long calls) || calls == 0L && !IsBlank(timingValue)
						|| calls > 0L && (!TryFinite(timingValue, out double timingMs) || timingMs < 0.0))
					{
						availabilityErrors++;
					}
					bool basicKey = key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate || key == TimingKey.OniProfilerSelf;
					if (basicKey && !installed || !basicKey && !systemDetail && installed
						|| (key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate) && (!TryPositiveLong(callsValue, out _)))
					{
						availabilityErrors++;
					}

					if (!TryFlag(csv.Get(row, prefix + "_allocation_available"), out bool allocationAvailable))
					{
						availabilityErrors++;
						continue;
					}
					string observationsValue = csv.Get(row, prefix + "_alloc_observations");
					string allocationValue = csv.Get(row, prefix + "_alloc_kb");
					if (!allocationAvailable)
					{
						if (!IsBlank(observationsValue) || !IsBlank(allocationValue))
						{
							availabilityErrors++;
						}
					}
					else if (!allocationCounterAvailable || !allocationsEnabled || !installed || key == TimingKey.OniProfilerSelf || TimingKeyMetadata.IsAsyncWorker(key)
						|| !TryNonNegativeLong(observationsValue, out long observations) || observations == 0L && !IsBlank(allocationValue)
						|| observations > 0L && (!TryFinite(allocationValue, out double allocationKB) || allocationKB < 0.0))
					{
						availabilityErrors++;
					}
				}

				if ((!bulkEnabled && (!IsBlank(csv.Get(row, "BulkUpdateTop5")) || !IsBlank(csv.Get(row, "BulkUpdateOwners"))
						|| !IsBlank(csv.Get(row, "BulkUpdateObservedCalls")) || !IsBlank(csv.Get(row, "BulkUpdateDroppedCalls"))))
					|| (bulkEnabled && (!TryNonNegativeInt(csv.Get(row, "BulkUpdateObservedCalls"), out _)
						|| !TryNonNegativeInt(csv.Get(row, "BulkUpdateDroppedCalls"), out _)))
					|| (!coroutinesEnabled && (!IsBlank(csv.Get(row, "ObservedStartCoroutineCalls")) || !IsBlank(csv.Get(row, "CoroutineDroppedStarts"))
						|| !IsBlank(csv.Get(row, "CoroutineTop5"))))
					|| (coroutinesEnabled && (!TryNonNegativeInt(csv.Get(row, "ObservedStartCoroutineCalls"), out _)
						|| !TryNonNegativeInt(csv.Get(row, "CoroutineDroppedStarts"), out _)))
					|| !TryNonNegativeInt(csv.Get(row, "CustomTimingObserved"), out _)
					|| !TryNonNegativeInt(csv.Get(row, "CustomTimingDropped"), out _)
					|| !TryNonNegativeInt(csv.Get(row, "CustomCounterObserved"), out _)
					|| !TryNonNegativeInt(csv.Get(row, "CustomCounterDropped"), out _))
				{
					availabilityErrors++;
				}

				double phaseSum = 0.0;
				int observedPhaseCount = 0;
				bool allTopLevelObserved = true;
				for (int i = 0; i < (int)LoopPhase.COUNT; i++)
				{
					string value = csv.Get(row, "Phase_" + PlayerLoopTimings.GetPhaseName((LoopPhase)i) + "_ms");
					if (!IsBlank(value))
					{
						observedPhaseCount++;
						if (!TryFinite(value, out double phaseMs) || phaseMs < 0.0)
						{
							phaseErrors++;
						}
					}
				}
				if (observedPhaseCount > availablePhases)
				{
					phaseErrors++;
				}
				for (int i = 0; i < TopLevelPhases.Length; i++)
				{
					string value = csv.Get(row, "Phase_" + PlayerLoopTimings.GetPhaseName(TopLevelPhases[i]) + "_ms");
					if (!TryFinite(value, out double phaseMs) || phaseMs < 0.0)
					{
						allTopLevelObserved = false;
						break;
					}
					phaseSum += phaseMs;
				}
				string outsideValue = csv.Get(row, "FrameIntervalOutsideMeasuredTopLevelPhases_ms");
				if (allTopLevelObserved && phaseSum <= frameMs + Math.Max(1.0, frameMs * 0.05))
				{
					double expectedOutside = Math.Max(0.0, frameMs - phaseSum);
					if (!TryFinite(outsideValue, out double outsideMs) || Math.Abs(outsideMs - expectedOutside) > 0.02)
					{
						phaseErrors++;
					}
				}
				else if (!IsBlank(outsideValue))
				{
					phaseErrors++;
				}

				try
				{
					csv.TaggedMax("BulkUpdateTop5", 5);
					csv.TaggedMax("BulkUpdateOwners", 5);
					csv.TaggedMax("CoroutineTop5", 5);
					csv.TaggedMax("CustomTimingTop5", 5);
					csv.TaggedMax("CustomCounterTop5", 5);
				}
				catch
				{
					attributionErrors++;
				}
			}

			AddCount(result, "Spike CSV schema version is not 3", schemaErrors);
			AddCount(result, "Spike CSV capture, row, spike, frame, or timestamp identity is invalid", identityErrors);
			AddCount(result, "Spike CSV clocks, threshold, or collection-count fields are invalid", numericErrors);
			AddCount(result, "Spike CSV instrumentation footprint is inconsistent", footprintErrors);
			AddCount(result, "Spike installed, observed, timing, allocation, or optional-probe fields are inconsistent", availabilityErrors);
			AddCount(result, "Spike phase freshness or frame residual is inconsistent", phaseErrors);
			AddCount(result, "Spike attribution payload grammar is invalid", attributionErrors);
		}

		private static bool ValidateTimingGroup(CsvTable csv, string[] row, TimingKey key, int frames, out bool installed, out int activeFrames, out long calls)
		{
			string prefix = key.ToString();
			activeFrames = 0;
			calls = 0L;
			if (!TryFlag(csv.Get(row, prefix + "_timing_installed"), out installed))
			{
				return false;
			}
			string average = csv.Get(row, prefix + "_ms_avg");
			string maximum = csv.Get(row, prefix + "_ms_max");
			string total = csv.Get(row, prefix + "_ms_total");
			string samples = csv.Get(row, prefix + "_samples");
			string active = csv.Get(row, prefix + "_active_frames");
			string callValue = csv.Get(row, prefix + "_calls");
			if (!installed)
			{
				return IsBlank(average) && IsBlank(maximum) && IsBlank(total) && IsBlank(samples) && IsBlank(active) && IsBlank(callValue);
			}
			if (!TryNonNegativeInt(samples, out int sampleCount) || !TryNonNegativeInt(active, out activeFrames)
				|| sampleCount != activeFrames || activeFrames > frames || !TryNonNegativeLong(callValue, out calls) || calls < activeFrames)
			{
				return false;
			}
			if (calls == 0L)
			{
				return activeFrames == 0 && IsBlank(average) && IsBlank(maximum) && IsBlank(total);
			}
			if (activeFrames <= 0 || !TryFinite(average, out double averageMs) || averageMs < 0.0
				|| !TryFinite(maximum, out double maximumMs) || maximumMs < averageMs
				|| !TryFinite(total, out double totalMs) || totalMs < maximumMs)
			{
				return false;
			}
			double tolerance = activeFrames * 0.0006 + 0.0011;
			return Math.Abs(averageMs * activeFrames - totalMs) <= tolerance;
		}

		private static bool ValidateAllocationGroup(CsvTable csv, string[] row, TimingKey key, int frames, out bool available, out int activeFrames, out long observations)
		{
			string prefix = key.ToString();
			activeFrames = 0;
			observations = 0L;
			if (!TryFlag(csv.Get(row, prefix + "_allocation_available"), out available))
			{
				return false;
			}
			string average = csv.Get(row, prefix + "_alloc_kb_avg");
			string maximum = csv.Get(row, prefix + "_alloc_kb_max");
			string total = csv.Get(row, prefix + "_alloc_kb_total");
			string samples = csv.Get(row, prefix + "_alloc_samples");
			string active = csv.Get(row, prefix + "_alloc_active_frames");
			string observationValue = csv.Get(row, prefix + "_alloc_observations");
			if (!available)
			{
				return IsBlank(average) && IsBlank(maximum) && IsBlank(total) && IsBlank(samples) && IsBlank(active) && IsBlank(observationValue);
			}
			if (!TryNonNegativeInt(samples, out int sampleCount) || !TryNonNegativeInt(active, out activeFrames)
				|| sampleCount != activeFrames || activeFrames > frames || !TryNonNegativeLong(observationValue, out observations) || observations < activeFrames)
			{
				return false;
			}
			if (observations == 0L)
			{
				return activeFrames == 0 && IsBlank(average) && IsBlank(maximum) && IsBlank(total);
			}
			if (activeFrames <= 0 || !TryFinite(average, out double averageKB) || averageKB < 0.0
				|| !TryFinite(maximum, out double maximumKB) || maximumKB < averageKB
				|| !TryFinite(total, out double totalKB) || totalKB < maximumKB)
			{
				return false;
			}
			double tolerance = activeFrames * 0.0006 + 0.0011;
			return Math.Abs(averageKB * activeFrames - totalKB) <= tolerance;
		}

		private static bool ValidateCensus(CsvTable csv, string[] row)
		{
			string[] counts = { "Dupes", "NonDupeBrains", "Pickupables", "Buildings", "GasPipes", "LiquidPipes", "Conveyors", "JetSuitFlyers", "NonHoverDupes", "Sim200msSubs", "Sim1000msSubs" };
			for (int i = 0; i < counts.Length; i++)
			{
				if (!ValidateOptionalCount(csv.Get(row, counts[i])))
				{
					return false;
				}
			}
			bool hasDupes = TryNonNegativeInt(csv.Get(row, "Dupes"), out int dupes);
			bool hasFlyers = TryNonNegativeInt(csv.Get(row, "JetSuitFlyers"), out int flyers);
			bool hasNonHover = TryNonNegativeInt(csv.Get(row, "NonHoverDupes"), out int nonHover);
			return !hasDupes || !hasFlyers || !hasNonHover || flyers + nonHover == dupes;
		}

		private static bool ValidateOptionalCounterTriplet(string gen0, string gen1, string gen2)
		{
			bool allBlank = IsBlank(gen0) && IsBlank(gen1) && IsBlank(gen2);
			return allBlank || TryNonNegativeInt(gen0, out _) && TryNonNegativeInt(gen1, out _) && TryNonNegativeInt(gen2, out _);
		}

		private static bool RequireColumns(CsvTable csv, List<string> required, string label, CaptureDataQualityResult result)
		{
			List<string> missing = new List<string>();
			for (int i = 0; i < required.Count; i++)
			{
				if (!csv.HasColumn(required[i]))
				{
					missing.Add(required[i]);
				}
			}
			if (missing.Count == 0)
			{
				return true;
			}
			result.Issues.Add(label + " is missing required columns: " + string.Join(", ", missing));
			return false;
		}

		private static bool TryFinite(string value, out double result)
		{
			return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && !double.IsNaN(result) && !double.IsInfinity(result);
		}

		private static bool TryPositiveInt(string value, out int result)
		{
			return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result > 0;
		}

		private static bool TryNonNegativeInt(string value, out int result)
		{
			return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0;
		}

		private static bool TryPositiveLong(string value, out long result)
		{
			return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result > 0L;
		}

		private static bool TryNonNegativeLong(string value, out long result)
		{
			return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) && result >= 0L;
		}

		private static bool TryFlag(string value, out bool result)
		{
			if (value == "0")
			{
				result = false;
				return true;
			}
			if (value == "1")
			{
				result = true;
				return true;
			}
			result = false;
			return false;
		}

		private static bool ValidateOptionalCount(string value)
		{
			return IsBlank(value) || TryNonNegativeInt(value, out _);
		}

		private static bool IsBlank(string value)
		{
			return string.IsNullOrEmpty(value);
		}

		private static void AddCount(CaptureDataQualityResult result, string message, int count)
		{
			if (count > 0)
			{
				result.Issues.Add(message + $" ({count} violations)");
			}
		}
	}
}
