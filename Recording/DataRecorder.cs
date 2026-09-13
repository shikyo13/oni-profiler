using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using KMod;
using OniProfiler.Census;
using OniProfiler.Core;
using OniProfiler.Memory;
using OniProfiler.Reporting;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.Recording
{
	public enum RecordingLifecycleState
	{
		Idle,
		Recording,
		Finalizing,
		Completed,
		Degraded,
		Failed
	}

	public sealed class RecordingDegradation
	{
		internal RecordingDegradation(string stage, string artifactPath, Exception exception, bool fatal)
		{
			Stage = stage;
			ArtifactPath = artifactPath;
			Message = exception?.Message ?? "unknown error";
			ExceptionType = exception?.GetType().FullName ?? "unknown";
			Fatal = fatal;
			TimestampUtc = DateTimeOffset.UtcNow;
		}

		public string Stage { get; }

		public string ArtifactPath { get; }

		public string Message { get; }

		public string ExceptionType { get; }

		public bool Fatal { get; }

		public DateTimeOffset TimestampUtc { get; }
	}

	public static class DataRecorder
	{
		private delegate long TimingCountGetter(FrameTimings timings, TimingKey key);

		private const int CaptureSchemaVersion = 3;

		private const float Interval = 1f;

		private const double WriterFlushIntervalSeconds = 5.0;

		private static readonly int KeyCount = (int)TimingKey.COUNT;

		private static readonly int PhaseCount = (int)LoopPhase.COUNT;

		private static readonly TimingCountGetter CurrentCallCountGetter = ResolveCountGetter("GetCurrentCallCount");

		private static readonly TimingCountGetter CurrentAllocationObservationCountGetter = ResolveCountGetter("GetCurrentAllocationObservationCount");

		private static readonly PropertyInfo CurrentFrameIdProperty = typeof(FrameTimings).GetProperty("CurrentFrameId", BindingFlags.Instance | BindingFlags.Public);

		private static readonly FieldInfo SpikeFrameIdField = FindSpikeField("FrameId", "FrameSequenceId");

		private static readonly FieldInfo SpikeCallCountsField = FindSpikeField("CallCounts", "TimingCallCounts", "SystemCallCounts");

		private static readonly FieldInfo SpikeAllocationObservationCountsField = FindSpikeField("AllocationObservationCounts", "AllocObservationCounts");

		private static readonly FieldInfo SpikeThresholdField = FindSpikeField("ThresholdMs", "SpikeThresholdMs");

		private static readonly List<RecordingDegradation> degradationList = new List<RecordingDegradation>();

		private static readonly ReadOnlyCollection<RecordingDegradation> degradationView = degradationList.AsReadOnly();

		private static StreamWriter writer;

		private static StreamWriter spikeWriter;

		private static float accumulator;

		private static bool isTimedCapture;

		private static bool isValidationCapture;

		private static bool isFinalizing;

		private static float timedCaptureDurationSeconds;

		private static float timedCaptureElapsedSeconds;

		private static string captureId;

		private static double captureElapsedSeconds;

		private static double nextWriterFlushSeconds;

		private static long nextMainRowId;

		private static long nextSpikeRowId;

		private static long fallbackFrameId;

		private static long lastRecordedFrameId;

		private static long intervalStartFrameId;

		private static long intervalEndFrameId;

		private static double intervalMinFrameMs = double.MaxValue;

		private static double intervalMaxFrameMs;

		private static double intervalTotalFrameMs;

		private static readonly double[] intervalTotalMs = new double[KeyCount];

		private static readonly double[] intervalMax = new double[KeyCount];

		private static readonly int[] intervalTimingSamples = new int[KeyCount];

		private static readonly long[] intervalTimingCalls = new long[KeyCount];

		private static readonly double[] intervalAllocKB = new double[KeyCount];

		private static readonly double[] intervalAllocMaxKB = new double[KeyCount];

		private static readonly int[] intervalAllocationSamples = new int[KeyCount];

		private static readonly long[] intervalAllocationObservations = new long[KeyCount];

		private static int intervalFrameCount;

		private static int intervalGen0;

		private static int intervalGen1;

		private static int intervalGen2;

		private static int intervalCollectionCountSamples;

		private static long intervalMainThreadAllocatedBytes;

		private static long intervalBulkObservedCalls;

		private static long intervalBulkDroppedCalls;

		private static long intervalCoroutineObservedStarts;

		private static long intervalCoroutineDroppedStarts;

		private static long intervalCustomTimingObserved;

		private static long intervalCustomTimingDropped;

		private static long intervalCustomCounterObserved;

		private static long intervalCustomCounterDropped;

		private static ProbeFootprintSnapshot intervalFootprint;

		private static bool intervalFootprintSet;

		private sealed class ProbeFootprintSnapshot
		{
			public bool SystemDetail;

			public bool BulkUpdate;

			public bool Coroutines;

			public bool Allocations;

			public bool AllocationCounterAvailable;

			public int TimingInstalledMethods;

			public int BulkInstalledMethods;

			public int CoroutineInstalledMethods;

			public int AvailablePlayerLoopPhases;

			public float SpikeThresholdMs;

			public bool SpikeThresholdAvailable;

			public bool[] TimingInstalled;

			public bool[] AllocationAvailable;

			public string TimingCountSource;

			public string AllocationCountSource;

			public string FrameIdSource;

			public static ProbeFootprintSnapshot Capture()
			{
				TimingPatchManager.ProbeSettings probes = TimingPatchManager.CurrentProbeSettings;
				bool allocationCounter = GCMonitor.ThreadAllocationCounterSupported;
				ProbeFootprintSnapshot result = new ProbeFootprintSnapshot
				{
					SystemDetail = probes.EnableSystemDetail && TimingPatchManager.SystemDetailPatchedMethodCount > 0,
					BulkUpdate = probes.EnableBulkUpdateAttribution && BulkUpdateTimings.IsEnabled && BulkUpdateTimings.PatchCount > 0,
					Coroutines = probes.EnableCoroutineAttribution && CoroutineTimings.IsEnabled && CoroutineTimings.PatchCount > 0,
					Allocations = probes.EnablePerSystemAllocationTracking,
					AllocationCounterAvailable = allocationCounter,
					TimingInstalledMethods = TimingPatchManager.PatchedMethodCount,
					BulkInstalledMethods = BulkUpdateTimings.PatchCount,
					CoroutineInstalledMethods = CoroutineTimings.PatchCount,
					AvailablePlayerLoopPhases = PlayerLoopTimings.AvailablePhaseCount,
					TimingInstalled = new bool[KeyCount],
					AllocationAvailable = new bool[KeyCount],
					TimingCountSource = CurrentCallCountGetter == null ? "inferred" : "core",
					AllocationCountSource = CurrentAllocationObservationCountGetter == null ? "inferred" : "core",
					FrameIdSource = CurrentFrameIdProperty == null ? "capture-local" : "core"
				};
				try
				{
					result.SpikeThresholdMs = SpikeTracker.Threshold;
					result.SpikeThresholdAvailable = true;
				}
				catch
				{
					result.SpikeThresholdMs = 0f;
					result.SpikeThresholdAvailable = false;
				}
				for (int i = 0; i < KeyCount; i++)
				{
					TimingKey key = (TimingKey)i;
					result.TimingInstalled[i] = TimingPatchManager.IsTimingKeyPatched(key);
					result.AllocationAvailable[i] = allocationCounter && probes.EnablePerSystemAllocationTracking
						&& TimingPatchManager.IsAllocationKeySupported(key);
				}
				return result;
			}

			public bool MatchesCurrent()
			{
				TimingPatchManager.ProbeSettings probes = TimingPatchManager.CurrentProbeSettings;
				bool systemDetailActive = probes.EnableSystemDetail && TimingPatchManager.SystemDetailPatchedMethodCount > 0;
				bool bulkActive = probes.EnableBulkUpdateAttribution && BulkUpdateTimings.IsEnabled && BulkUpdateTimings.PatchCount > 0;
				bool coroutinesActive = probes.EnableCoroutineAttribution && CoroutineTimings.IsEnabled && CoroutineTimings.PatchCount > 0;
				if (SystemDetail != systemDetailActive || BulkUpdate != bulkActive
					|| Coroutines != coroutinesActive || Allocations != probes.EnablePerSystemAllocationTracking
					|| AllocationCounterAvailable != GCMonitor.ThreadAllocationCounterSupported
					|| TimingInstalledMethods != TimingPatchManager.PatchedMethodCount
					|| BulkInstalledMethods != BulkUpdateTimings.PatchCount
					|| CoroutineInstalledMethods != CoroutineTimings.PatchCount
					|| AvailablePlayerLoopPhases != PlayerLoopTimings.AvailablePhaseCount)
				{
					return false;
				}
				for (int i = 0; i < KeyCount; i++)
				{
					TimingKey key = (TimingKey)i;
					if (TimingInstalled[i] != TimingPatchManager.IsTimingKeyPatched(key)
						|| AllocationAvailable[i] != (AllocationCounterAvailable && Allocations && TimingPatchManager.IsAllocationKeySupported(key)))
					{
						return false;
					}
				}
				return true;
			}
		}

		public static bool IsRecording { get; private set; }

		public static RecordingLifecycleState LifecycleState { get; private set; } = RecordingLifecycleState.Idle;

		public static IReadOnlyList<RecordingDegradation> Degradations => degradationView;

		public static bool IsDegraded => LifecycleState == RecordingLifecycleState.Degraded || LifecycleState == RecordingLifecycleState.Failed;

		public static string LastCaptureId { get; private set; }

		public static string CurrentCaptureId => IsRecording || isFinalizing ? captureId : null;

		public static bool IsTimedCapture => IsRecording && isTimedCapture;

		public static bool IsValidationCapture => IsRecording && isValidationCapture;

		public static float TimedCaptureRemainingSeconds => IsTimedCapture ? Mathf.Max(0f, timedCaptureDurationSeconds - timedCaptureElapsedSeconds) : 0f;

		public static string LastCsvPath { get; private set; }

		public static string LastSpikeCsvPath { get; private set; }

		public static string LastSessionInfoPath { get; private set; }

		public static string LastAnalysisPath { get; private set; }

		public static event Action<bool> RecordingFinalizing;

		public static event Action<bool> RecordingStopped;

		public static void StartTimedCapture(float durationSeconds = 60f)
		{
			StartTimedCaptureInternal(durationSeconds, false);
		}

		public static void StartValidationCapture(float durationSeconds = 60f)
		{
			StartTimedCaptureInternal(durationSeconds, true);
		}

		private static void StartTimedCaptureInternal(float durationSeconds, bool validationCapture)
		{
			if (IsRecording || isFinalizing)
			{
				return;
			}
			isTimedCapture = true;
			isValidationCapture = validationCapture;
			timedCaptureDurationSeconds = Mathf.Max(1f, durationSeconds);
			timedCaptureElapsedSeconds = 0f;
			StartRecording();
			if (!IsRecording)
			{
				ResetCaptureMode();
			}
		}

		public static void StartRecording()
		{
			if (IsRecording || isFinalizing)
			{
				return;
			}
			degradationList.Clear();
			LastCsvPath = null;
			LastSpikeCsvPath = null;
			LastSessionInfoPath = null;
			LastAnalysisPath = null;
			captureId = CreateCaptureId();
			LastCaptureId = captureId;
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				string artifactStem = "profiler_" + captureId;
				LastCsvPath = Path.Combine(outputDirectory, artifactStem + ".csv");
				LastSessionInfoPath = Path.Combine(outputDirectory, artifactStem + ".txt");
				LastSpikeCsvPath = Path.Combine(outputDirectory, artifactStem + "_spikes.csv");
				writer = new StreamWriter(new FileStream(LastCsvPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
				WriteColumnHeader();
				writer.Flush();
				spikeWriter = new StreamWriter(new FileStream(LastSpikeCsvPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
				WriteSpikeHeader();
				spikeWriter.Flush();
				ResetCaptureCounters();
				SpikeTracker.Reset();
				LifecycleState = RecordingLifecycleState.Recording;
				IsRecording = true;
				WriteSessionInfo(false);
				Debug.Log((object)("[OniProfiler] Recording started: " + LastCsvPath));
			}
			catch (Exception ex)
			{
				RecordDegradation("start", LastCsvPath, ex, true);
				DisposeWriter(ref writer, "main CSV close", LastCsvPath);
				DisposeWriter(ref spikeWriter, "spike CSV close", LastSpikeCsvPath);
				LifecycleState = RecordingLifecycleState.Failed;
				IsRecording = false;
				Debug.LogWarning((object)("[OniProfiler] Failed to start recording: " + ex.Message));
			}
		}

		public static void StopRecording()
		{
			StopRecordingInternal(IsTimedCapture, timedCaptureElapsedSeconds >= timedCaptureDurationSeconds);
		}

		private static void StopRecordingInternal(bool wasTimedCapture, bool completedTimedCapture)
		{
			if (!IsRecording || isFinalizing)
			{
				return;
			}
			bool wasValidationCapture = isValidationCapture;
			IsRecording = false;
			isFinalizing = true;
			LifecycleState = RecordingLifecycleState.Finalizing;
			if (writer != null && intervalFrameCount > 0 && accumulator > 0.0001f)
			{
				WriteRow(accumulator);
				accumulator = 0f;
			}
			DisposeWriter(ref writer, "main CSV finalize", LastCsvPath);
			DisposeWriter(ref spikeWriter, "spike CSV finalize", LastSpikeCsvPath);
			InvokeLifecycleEvent(RecordingFinalizing, wasValidationCapture, "RecordingFinalizing listener");

			if (wasTimedCapture)
			{
				string reason = completedTimedCapture
					? (wasValidationCapture ? "controlled validation capture complete" : "timed capture complete")
					: (wasValidationCapture ? "controlled validation capture stopped early" : "timed capture stopped early");
				string reportPath = AttributionReporter.WriteReport(reason);
				if (string.IsNullOrEmpty(reportPath))
				{
					RecordDegradation("attribution report", null, new IOException("report was not written"), false);
				}
				if (wasValidationCapture && !string.IsNullOrEmpty(reportPath)
					&& string.IsNullOrEmpty(ControlledValidationReporter.WriteValidationReport(reportPath)))
				{
					RecordDegradation("controlled validation report", null, new IOException("report was not written"), false);
				}
				if (!string.IsNullOrEmpty(reportPath))
				{
					LastAnalysisPath = CaptureAnalysisReporter.WriteAnalysisReport(reportPath, wasValidationCapture);
					if (string.IsNullOrEmpty(LastAnalysisPath))
					{
						RecordDegradation("capture analysis report", null, new IOException("report was not written"), false);
					}
				}
			}

			LifecycleState = degradationList.Count == 0 ? RecordingLifecycleState.Completed : RecordingLifecycleState.Degraded;
			WriteSessionInfo(true);
			ResetCaptureMode();
			isFinalizing = false;
			Debug.Log((object)("[OniProfiler] Recording stopped with state " + LifecycleState + "."));
			InvokeLifecycleEvent(RecordingStopped, wasValidationCapture, "RecordingStopped listener");
		}

		public static void RecordFrame(float deltaTime)
		{
			if (!IsRecording)
			{
				return;
			}
			if (intervalFrameCount > 0 && intervalFootprintSet && !intervalFootprint.MatchesCurrent())
			{
				FlushInterval();
			}
			if (!intervalFootprintSet)
			{
				intervalFootprint = ProbeFootprintSnapshot.Capture();
				intervalFootprintSet = true;
			}

			FrameTimings timings = FrameTimings.Instance;
			long frameId = GetCurrentFrameId(timings);
			lastRecordedFrameId = frameId;
			if (intervalFrameCount == 0)
			{
				intervalStartFrameId = frameId;
			}
			intervalEndFrameId = frameId;
			captureElapsedSeconds += deltaTime;
			accumulator += deltaTime;
			if (isTimedCapture)
			{
				timedCaptureElapsedSeconds += deltaTime;
			}
			intervalFrameCount++;

			for (int i = 0; i < KeyCount; i++)
			{
				if (!intervalFootprint.TimingInstalled[i])
				{
					continue;
				}
				TimingKey key = (TimingKey)i;
				double currentMs = timings.GetCurrentMs(key);
				long calls = GetCurrentCount(CurrentCallCountGetter, timings, key, currentMs);
				if (calls > 0)
				{
					intervalTotalMs[i] += currentMs;
					intervalMax[i] = Math.Max(intervalMax[i], currentMs);
					intervalTimingSamples[i]++;
					intervalTimingCalls[i] += calls;
				}
				if (intervalFootprint.AllocationAvailable[i])
				{
					double allocationKB = timings.GetCurrentAllocKB(key);
					long observations = GetCurrentCount(CurrentAllocationObservationCountGetter, timings, key, allocationKB);
					if (observations > 0)
					{
						intervalAllocKB[i] += allocationKB;
						intervalAllocMaxKB[i] = Math.Max(intervalAllocMaxKB[i], allocationKB);
						intervalAllocationSamples[i]++;
						intervalAllocationObservations[i] += observations;
					}
				}
			}

			double frameMs = deltaTime * 1000.0;
			intervalTotalFrameMs += frameMs;
			intervalMinFrameMs = Math.Min(intervalMinFrameMs, frameMs);
			intervalMaxFrameMs = Math.Max(intervalMaxFrameMs, frameMs);
			GCData gc = GCMonitor.Current;
			if (gc.CollectionCountDeltasAvailable)
			{
				intervalGen0 += gc.Gen0CollectionCountDelta;
				intervalGen1 += gc.Gen1CollectionCountDelta;
				intervalGen2 += gc.Gen2CollectionCountDelta;
				intervalCollectionCountSamples++;
			}
			if (gc.AllocationRateAvailable)
			{
				intervalMainThreadAllocatedBytes += gc.AllocatedBytesDelta;
			}
			intervalBulkObservedCalls += BulkUpdateTimings.FrameObservedCount;
			intervalBulkDroppedCalls += BulkUpdateTimings.FrameDroppedCount;
			intervalCoroutineObservedStarts += CoroutineTimings.FrameObservedCount;
			intervalCoroutineDroppedStarts += CoroutineTimings.FrameDroppedCount;
			intervalCustomTimingObserved += CustomMarkerTimings.TimingObservedCount;
			intervalCustomTimingDropped += CustomMarkerTimings.TimingDroppedCount;
			intervalCustomCounterObserved += CustomMarkerTimings.CounterObservedCount;
			intervalCustomCounterDropped += CustomMarkerTimings.CounterDroppedCount;
			if (SpikeTracker.HasNewSpike)
			{
				WriteSpikeRow();
			}
		}

		public static void Tick()
		{
			if (!IsRecording)
			{
				return;
			}
			if (accumulator >= Interval)
			{
				FlushInterval();
			}
			if (IsTimedCapture && timedCaptureElapsedSeconds >= timedCaptureDurationSeconds)
			{
				StopRecordingInternal(true, true);
			}
		}

		private static void WriteSessionInfo(bool final)
		{
			if (string.IsNullOrEmpty(LastSessionInfoPath))
			{
				return;
			}
			try
			{
				StringBuilder text = new StringBuilder(1024);
				text.AppendLine("OniProfiler Recording");
				text.AppendLine($"Capture_Schema: {CaptureSchemaVersion}");
				text.AppendLine("Capture_ID: " + captureId);
				text.AppendLine("Capture_State: " + LifecycleState);
				text.AppendLine("Updated_UTC: " + DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture));
				text.AppendLine("Game: " + Application.version);
				GameClock clock = GameClock.Instance;
				text.AppendLine("Cycle: " + (clock == null ? "" : clock.GetCycle().ToString(CultureInfo.InvariantCulture)));
				text.AppendLine("Mods: " + GetActiveModList());
				text.AppendLine("GC_Incremental_Enabled: " + (GCMonitor.IncrementalGCEnabledAvailable
					? GCMonitor.IsIncrementalAvailable.ToString(CultureInfo.InvariantCulture) : "unavailable"));
				text.AppendLine("GC_Mode: " + GCMonitor.GetCurrentGCMode());
				text.AppendLine("Configured_GC_Incremental_SliceMs: " + (GCMonitor.IncrementalTimeSliceAvailable
					? GCMonitor.ConfiguredIncrementalTimeSliceMs.ToString("F3", CultureInfo.InvariantCulture) : "unavailable"));
				text.AppendLine("Allocation_Counter: " + GCMonitor.AllocationCounterStatus);
				ProbeFootprintSnapshot footprint = intervalFootprintSet ? intervalFootprint : ProbeFootprintSnapshot.Capture();
				text.AppendLine($"Probe_SystemDetail: {footprint.SystemDetail}");
				text.AppendLine($"Probe_BulkUpdate: {footprint.BulkUpdate}");
				text.AppendLine($"Probe_Coroutines: {footprint.Coroutines}");
				text.AppendLine($"Probe_Allocations: {footprint.Allocations}");
				text.AppendLine($"Timing_Installed_Methods: {footprint.TimingInstalledMethods}");
				text.AppendLine($"Bulk_Installed_Methods: {footprint.BulkInstalledMethods}");
				text.AppendLine($"Coroutine_Installed_Methods: {footprint.CoroutineInstalledMethods}");
				text.AppendLine($"PlayerLoop_Available_Phases: {footprint.AvailablePlayerLoopPhases}");
				text.AppendLine("Timing_Count_Source: " + footprint.TimingCountSource);
				text.AppendLine("Allocation_Count_Source: " + footprint.AllocationCountSource);
				text.AppendLine("Frame_ID_Source: " + footprint.FrameIdSource);
				if (final)
				{
					text.AppendLine("Main_CSV: " + (LastCsvPath ?? string.Empty));
					text.AppendLine("Spike_CSV: " + (LastSpikeCsvPath ?? string.Empty));
					text.AppendLine("Attribution_Report: " + (isTimedCapture ? AttributionReporter.LastReportPath ?? string.Empty : string.Empty));
					text.AppendLine("Controlled_Validation_Report: " + (isValidationCapture ? ControlledValidationReporter.LastValidationReportPath ?? string.Empty : string.Empty));
					text.AppendLine("Analysis_Report: " + (LastAnalysisPath ?? string.Empty));
					text.AppendLine("Degradation_Count: " + degradationList.Count.ToString(CultureInfo.InvariantCulture));
					for (int i = 0; i < degradationList.Count; i++)
					{
						RecordingDegradation issue = degradationList[i];
						text.AppendLine($"Degradation_{i + 1}: stage={issue.Stage}; fatal={issue.Fatal}; type={issue.ExceptionType}; message={issue.Message}");
					}
				}
				File.WriteAllText(LastSessionInfoPath, text.ToString(), new UTF8Encoding(false));
			}
			catch (Exception ex)
			{
				RecordDegradation("session info", LastSessionInfoPath, ex, false);
				Debug.LogWarning((object)("[OniProfiler] Failed to write session info: " + ex.Message));
			}
		}

		private static string GetActiveModList()
		{
			try
			{
				Manager manager = Global.Instance?.modManager;
				if (manager == null)
				{
					return "(unavailable)";
				}
				IEnumerable<string> values = manager.mods.Where(m => m.IsActive()).Select(m => m.title).Where(t => t != "OniProfiler");
				string result = string.Join(", ", values);
				return string.IsNullOrEmpty(result) ? "(none)" : result;
			}
			catch
			{
				return "(unavailable)";
			}
		}

		private static void WriteColumnHeader()
		{
			StringBuilder header = new StringBuilder(8192);
			header.Append("SchemaVersion,CaptureId,RowId,TimestampLocal,CaptureElapsedSeconds,IntervalSeconds,FrameStartId,FrameEndId,Cycle,FPS,FrameSamples,FrameMs_min,FrameMs_max,FrameMs_total,SpikeThresholdMs");
			for (int i = 0; i < KeyCount; i++)
			{
				string key = ((TimingKey)i).ToString();
				header.Append(',').Append(key).Append("_timing_installed");
				header.Append(',').Append(key).Append("_ms_avg");
				header.Append(',').Append(key).Append("_ms_max");
				header.Append(',').Append(key).Append("_ms_total");
				header.Append(',').Append(key).Append("_samples");
				header.Append(',').Append(key).Append("_active_frames");
				header.Append(',').Append(key).Append("_calls");
			}
			header.Append(",Dupes,NonDupeBrains,Pickupables,Buildings,GasPipes,LiquidPipes,Conveyors,JetSuitFlyers,NonHoverDupes,Sim200msSubs,Sim1000msSubs");
			for (int i = 0; i < KeyCount; i++)
			{
				string key = ((TimingKey)i).ToString();
				header.Append(',').Append(key).Append("_allocation_available");
				header.Append(',').Append(key).Append("_alloc_kb_avg");
				header.Append(',').Append(key).Append("_alloc_kb_max");
				header.Append(',').Append(key).Append("_alloc_kb_total");
				header.Append(',').Append(key).Append("_alloc_samples");
				header.Append(',').Append(key).Append("_alloc_active_frames");
				header.Append(',').Append(key).Append("_alloc_observations");
			}
			header.Append(",HeapMB,HeapSampleAgeSeconds,MainThreadAllocKB_total,MainThreadAllocRateKBps,GC_Gen0_CountDelta,GC_Gen1_CountDelta,GC_Gen2_CountDelta");
			header.Append(",BulkUpdateObservedCalls_total,BulkUpdateDroppedCalls_total,ObservedStartCoroutineCalls_total,CoroutineDroppedStarts_total,CustomTimingObserved_total,CustomTimingDropped_total,CustomCounterObserved_total,CustomCounterDropped_total");
			AppendProbeStateHeader(header);
			writer.WriteLine(header.ToString());
		}

		private static void WriteSpikeHeader()
		{
			StringBuilder header = new StringBuilder(8192);
			header.Append("SchemaVersion,CaptureId,RowId,SpikeId,FrameId,TimestampLocal,CaptureElapsedSeconds,SpikeThresholdMs,FrameMs,GC_Gen0_CountDelta,GC_Gen1_CountDelta,GC_Gen2_CountDelta,FrameIntervalOutsideMeasuredTopLevelPhases_ms,GameUpdateStartMinusPriorGameLateUpdateEnd_ms,Gen2CountDelta_GameUpdateStartToFrameSample");
			for (int i = 0; i < KeyCount; i++)
			{
				string key = ((TimingKey)i).ToString();
				header.Append(',').Append(key).Append("_timing_installed");
				header.Append(',').Append(key).Append("_ms");
				header.Append(',').Append(key).Append("_calls");
			}
			for (int i = 0; i < KeyCount; i++)
			{
				string key = ((TimingKey)i).ToString();
				header.Append(',').Append(key).Append("_allocation_available");
				header.Append(',').Append(key).Append("_alloc_kb");
				header.Append(',').Append(key).Append("_alloc_observations");
			}
			for (int i = 0; i < PhaseCount; i++)
			{
				header.Append(",Phase_").Append(PlayerLoopTimings.GetPhaseName((LoopPhase)i)).Append("_ms");
			}
			header.Append(",BulkUpdateTop5,BulkUpdateObservedCalls,BulkUpdateDroppedCalls,ObservedStartCoroutineCalls,CoroutineDroppedStarts,CoroutineTop5,HarmonyPatchOwners,BulkUpdateOwners,CustomTimingTop5,CustomTimingObserved,CustomTimingDropped,CustomCounterTop5,CustomCounterObserved,CustomCounterDropped,UnityUnscaledDelta_ms");
			AppendProbeStateHeader(header);
			spikeWriter.WriteLine(header.ToString());
		}

		private static void WriteSpikeRow()
		{
			SpikeEvent? lastSpike = SpikeTracker.GetLastSpike();
			if (!lastSpike.HasValue || spikeWriter == null)
			{
				return;
			}
			SpikeEvent spike = lastSpike.Value;
			ProbeFootprintSnapshot footprint = ProbeFootprintSnapshot.Capture();
			long spikeRowId = ++nextSpikeRowId;
			long frameId = GetSpikeLong(spike, SpikeFrameIdField, lastRecordedFrameId);
			long[] callCounts = GetSpikeLongArray(spike, SpikeCallCountsField);
			long[] allocationObservations = GetSpikeLongArray(spike, SpikeAllocationObservationCountsField);
			float threshold = GetSpikeFloat(spike, SpikeThresholdField, footprint.SpikeThresholdMs);
			bool thresholdAvailable = SpikeThresholdField != null || footprint.SpikeThresholdAvailable;
			StringBuilder row = new StringBuilder(8192);
			row.Append(CaptureSchemaVersion).Append(',').Append(captureId).Append(',').Append(spikeRowId).Append(',').Append(spikeRowId).Append(',').Append(frameId);
			row.Append(',').Append(DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture));
			row.Append(',').Append(captureElapsedSeconds.ToString("F6", CultureInfo.InvariantCulture)).Append(',');
			if (thresholdAvailable)
			{
				row.Append(threshold.ToString("F3", CultureInfo.InvariantCulture));
			}
			row.Append(',').Append(spike.TotalMs.ToString("F3", CultureInfo.InvariantCulture));
			if (spike.CollectionCountDeltasAvailable)
			{
				row.Append(',').Append(spike.Gen0CollectionCountDelta).Append(',').Append(spike.Gen1CollectionCountDelta).Append(',').Append(spike.Gen2CollectionCountDelta);
			}
			else
			{
				row.Append(",,,");
			}
			row.Append(',');
			if (SpikeAnalysis.TryGetUnaccountedMs(spike, out double unaccountedMs))
			{
				row.Append(unaccountedMs.ToString("F3", CultureInfo.InvariantCulture));
			}
			row.Append(',');
			if (spike.GameUpdateGapAvailable)
			{
				row.Append(spike.GameUpdateGapMs.ToString("F3", CultureInfo.InvariantCulture));
			}
			row.Append(',');
			if (spike.Gen2CollectionCountWindowAvailable)
			{
				row.Append(spike.Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample);
			}

			for (int i = 0; i < KeyCount; i++)
			{
				bool installed = spike.TimingAvailable != null && i < spike.TimingAvailable.Length && spike.TimingAvailable[i];
				long calls = installed ? GetSpikeCount(callCounts, i, spike.SystemMs, i) : 0L;
				row.Append(',').Append(installed ? 1 : 0).Append(',');
				if (installed && calls > 0 && spike.SystemMs != null && i < spike.SystemMs.Length)
				{
					row.Append(spike.SystemMs[i].ToString("F3", CultureInfo.InvariantCulture));
				}
				row.Append(',');
				if (installed)
				{
					row.Append(calls);
				}
			}

			for (int i = 0; i < KeyCount; i++)
			{
				bool available = spike.AllocationAvailable && spike.AllocationKeyAvailable != null
					&& i < spike.AllocationKeyAvailable.Length && spike.AllocationKeyAvailable[i];
				long observations = available ? GetSpikeCount(allocationObservations, i, spike.AllocKB, i) : 0L;
				row.Append(',').Append(available ? 1 : 0).Append(',');
				if (available && observations > 0 && spike.AllocKB != null && i < spike.AllocKB.Length)
				{
					row.Append(spike.AllocKB[i].ToString("F3", CultureInfo.InvariantCulture));
				}
				row.Append(',');
				if (available)
				{
					row.Append(observations);
				}
			}

			for (int i = 0; i < PhaseCount; i++)
			{
				row.Append(',');
				if (spike.PhaseMs != null && spike.PhaseObserved != null && i < spike.PhaseMs.Length
					&& i < spike.PhaseObserved.Length && spike.PhaseObserved[i])
				{
					row.Append(spike.PhaseMs[i].ToString("F3", CultureInfo.InvariantCulture));
				}
			}

			row.Append(',');
			if (spike.BulkAttributionAvailable)
			{
				AppendCsvText(row, spike.BulkTop5);
			}
			row.Append(',');
			if (spike.BulkAttributionAvailable)
			{
				row.Append(spike.BulkObservedCalls);
			}
			row.Append(',');
			if (spike.BulkAttributionAvailable)
			{
				row.Append(spike.BulkDroppedCalls);
			}
			row.Append(',');
			if (spike.CoroutineAttributionAvailable)
			{
				row.Append(spike.CoroutineTotal);
			}
			row.Append(',');
			if (spike.CoroutineAttributionAvailable)
			{
				row.Append(spike.CoroutineDroppedStarts);
			}
			row.Append(',');
			if (spike.CoroutineAttributionAvailable)
			{
				AppendCsvText(row, spike.CoroutineTop5);
			}
			row.Append(',');
			AppendCsvText(row, spike.HarmonyPatchOwners);
			row.Append(',');
			if (spike.BulkAttributionAvailable)
			{
				AppendCsvText(row, spike.BulkOwners);
			}
			row.Append(',');
			AppendCsvText(row, spike.CustomTimingTop5);
			row.Append(',');
			row.Append(spike.CustomTimingObserved);
			row.Append(',').Append(spike.CustomTimingDropped);
			row.Append(',');
			AppendCsvText(row, spike.CustomCounterTop5);
			row.Append(',').Append(spike.CustomCounterObserved);
			row.Append(',').Append(spike.CustomCounterDropped);
			row.Append(',').Append(spike.UnityUnscaledDeltaMs.ToString("F3", CultureInfo.InvariantCulture));
			ApplySpikeAvailabilityToFootprint(footprint, spike);
			AppendProbeState(row, footprint);
			try
			{
				spikeWriter.WriteLine(row.ToString());
			}
			catch (Exception ex)
			{
				RecordDegradation("spike CSV write", LastSpikeCsvPath, ex, false);
				DisposeWriter(ref spikeWriter, "spike CSV close after write failure", LastSpikeCsvPath);
				Debug.LogWarning((object)("[OniProfiler] Spike write failed: " + ex.Message));
			}
		}

		private static void WriteRow(float intervalSeconds)
		{
			if (writer == null || intervalFrameCount <= 0)
			{
				return;
			}
			ProbeFootprintSnapshot footprint = intervalFootprintSet ? intervalFootprint : ProbeFootprintSnapshot.Capture();
			EntityCensusData census = EntityCensus.Current;
			GCData gc = GCMonitor.Current;
			long rowId = ++nextMainRowId;
			long startFrame = intervalStartFrameId > 0 ? intervalStartFrameId : Math.Max(1L, intervalEndFrameId - intervalFrameCount + 1L);
			long endFrame = intervalEndFrameId > 0 ? intervalEndFrameId : startFrame + intervalFrameCount - 1L;
			StringBuilder row = new StringBuilder(16384);
			row.Append(CaptureSchemaVersion).Append(',').Append(captureId).Append(',').Append(rowId);
			row.Append(',').Append(DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture));
			row.Append(',').Append(captureElapsedSeconds.ToString("F6", CultureInfo.InvariantCulture));
			row.Append(',').Append(intervalSeconds.ToString("F6", CultureInfo.InvariantCulture));
			row.Append(',').Append(startFrame).Append(',').Append(endFrame).Append(',');
			GameClock clock = GameClock.Instance;
			if (clock != null)
			{
				row.Append(clock.GetCycle());
			}
			double fps = intervalFrameCount / (double)intervalSeconds;
			row.Append(',').Append(fps.ToString("F3", CultureInfo.InvariantCulture));
			row.Append(',').Append(intervalFrameCount);
			row.Append(',').Append(intervalMinFrameMs.ToString("F3", CultureInfo.InvariantCulture));
			row.Append(',').Append(intervalMaxFrameMs.ToString("F3", CultureInfo.InvariantCulture));
			row.Append(',').Append(intervalTotalFrameMs.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
			if (footprint.SpikeThresholdAvailable)
			{
				row.Append(footprint.SpikeThresholdMs.ToString("F3", CultureInfo.InvariantCulture));
			}

			for (int i = 0; i < KeyCount; i++)
			{
				bool installed = footprint.TimingInstalled[i];
				row.Append(',').Append(installed ? 1 : 0).Append(',');
				if (installed && intervalTimingCalls[i] > 0 && intervalTimingSamples[i] > 0)
				{
					row.Append((intervalTotalMs[i] / intervalTimingSamples[i]).ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalMax[i].ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalTotalMs[i].ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalTimingSamples[i]);
					row.Append(',').Append(intervalTimingSamples[i]);
					row.Append(',').Append(intervalTimingCalls[i]);
				}
				else if (installed)
				{
					row.Append(",,,0,0,0");
				}
				else
				{
					row.Append(",,,,,");
				}
			}

			AppendOptionalCount(row, census.DupeCount);
			AppendOptionalCount(row, census.NonDupeBrainCount);
			AppendOptionalCount(row, census.PickupableCount);
			AppendOptionalCount(row, census.BuildingCount);
			AppendOptionalCount(row, census.GasPipeSegments);
			AppendOptionalCount(row, census.LiquidPipeSegments);
			AppendOptionalCount(row, census.ConveyorSegments);
			AppendOptionalCount(row, census.JetSuitCount);
			AppendOptionalCount(row, census.NonHoverDupeCount);
			AppendOptionalCount(row, census.Sim200msSubscribers);
			AppendOptionalCount(row, census.Sim1000msSubscribers);

			for (int i = 0; i < KeyCount; i++)
			{
				bool available = footprint.AllocationAvailable[i];
				row.Append(',').Append(available ? 1 : 0).Append(',');
				if (available && intervalAllocationObservations[i] > 0 && intervalAllocationSamples[i] > 0)
				{
					row.Append((intervalAllocKB[i] / intervalAllocationSamples[i]).ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalAllocMaxKB[i].ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalAllocKB[i].ToString("F3", CultureInfo.InvariantCulture));
					row.Append(',').Append(intervalAllocationSamples[i]);
					row.Append(',').Append(intervalAllocationSamples[i]);
					row.Append(',').Append(intervalAllocationObservations[i]);
				}
				else if (available)
				{
					row.Append(",,,0,0,0");
				}
				else
				{
					row.Append(",,,,,");
				}
			}

			row.Append(',').Append(gc.HeapSizeMB.ToString("F3", CultureInfo.InvariantCulture));
			row.Append(',').Append(gc.HeapSampleAgeSeconds.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
			if (gc.AllocationRateAvailable)
			{
				double allocatedKB = intervalMainThreadAllocatedBytes / 1024.0;
				row.Append(allocatedKB.ToString("F3", CultureInfo.InvariantCulture));
				row.Append(',').Append((allocatedKB / intervalSeconds).ToString("F3", CultureInfo.InvariantCulture));
			}
			else
			{
				row.Append(',');
			}
			if (intervalCollectionCountSamples > 0)
			{
				row.Append(',').Append(intervalGen0).Append(',').Append(intervalGen1).Append(',').Append(intervalGen2);
			}
			else
			{
				row.Append(",,,");
			}
			row.Append(',');
			if (footprint.BulkUpdate)
			{
				row.Append(intervalBulkObservedCalls);
			}
			row.Append(',');
			if (footprint.BulkUpdate)
			{
				row.Append(intervalBulkDroppedCalls);
			}
			row.Append(',');
			if (footprint.Coroutines)
			{
				row.Append(intervalCoroutineObservedStarts);
			}
			row.Append(',');
			if (footprint.Coroutines)
			{
				row.Append(intervalCoroutineDroppedStarts);
			}
			row.Append(',').Append(intervalCustomTimingObserved);
			row.Append(',').Append(intervalCustomTimingDropped);
			row.Append(',').Append(intervalCustomCounterObserved);
			row.Append(',').Append(intervalCustomCounterDropped);
			AppendProbeState(row, footprint);
			ResetInterval();
			try
			{
				writer.WriteLine(row.ToString());
				if (captureElapsedSeconds >= nextWriterFlushSeconds)
				{
					writer.Flush();
					spikeWriter?.Flush();
					nextWriterFlushSeconds = captureElapsedSeconds + WriterFlushIntervalSeconds;
				}
			}
			catch (Exception ex)
			{
				RecordDegradation("main CSV write", LastCsvPath, ex, true);
				Debug.LogWarning((object)("[OniProfiler] Main CSV write failed: " + ex.Message));
				if (!isFinalizing)
				{
					StopRecordingInternal(isTimedCapture, false);
				}
			}
		}

		public static void FlushInterval()
		{
			if (IsRecording && writer != null && intervalFrameCount > 0 && accumulator > 0.0001f)
			{
				float intervalSeconds = accumulator;
				accumulator = 0f;
				WriteRow(intervalSeconds);
			}
		}

		private static void AppendCsvText(StringBuilder builder, string value)
		{
			if (string.IsNullOrEmpty(value))
			{
				return;
			}
			bool quoted = value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
			if (quoted)
			{
				builder.Append('"');
			}
			for (int i = 0; i < value.Length; i++)
			{
				char current = value[i];
				if (current == '"')
				{
					builder.Append("\"\"");
				}
				else if (current == '\0' || char.IsControl(current) && current != '\r' && current != '\n' && current != '\t')
				{
					builder.Append(' ');
				}
				else
				{
					builder.Append(current);
				}
			}
			if (quoted)
			{
				builder.Append('"');
			}
		}

		private static void AppendOptionalCount(StringBuilder builder, int value)
		{
			builder.Append(',');
			if (value >= 0)
			{
				builder.Append(value);
			}
		}

		private static void AppendProbeStateHeader(StringBuilder builder)
		{
			builder.Append(",Probe_SystemDetail,Probe_BulkUpdate,Probe_Coroutines,Probe_Allocations,AllocationCounterAvailable,TimingInstalledMethods,BulkInstalledMethods,CoroutineInstalledMethods,AvailablePlayerLoopPhases,TimingCountSource,AllocationCountSource,FrameIdSource");
		}

		private static void AppendProbeState(StringBuilder builder, ProbeFootprintSnapshot footprint)
		{
			builder.Append(',').Append(footprint.SystemDetail ? 1 : 0);
			builder.Append(',').Append(footprint.BulkUpdate ? 1 : 0);
			builder.Append(',').Append(footprint.Coroutines ? 1 : 0);
			builder.Append(',').Append(footprint.Allocations ? 1 : 0);
			builder.Append(',').Append(footprint.AllocationCounterAvailable ? 1 : 0);
			builder.Append(',').Append(footprint.TimingInstalledMethods);
			builder.Append(',').Append(footprint.BulkInstalledMethods);
			builder.Append(',').Append(footprint.CoroutineInstalledMethods);
			builder.Append(',').Append(footprint.AvailablePlayerLoopPhases).Append(',');
			AppendCsvText(builder, footprint.TimingCountSource);
			builder.Append(',');
			AppendCsvText(builder, footprint.AllocationCountSource);
			builder.Append(',');
			AppendCsvText(builder, footprint.FrameIdSource);
		}

		private static void ApplySpikeAvailabilityToFootprint(ProbeFootprintSnapshot footprint, SpikeEvent spike)
		{
			footprint.BulkUpdate = spike.BulkAttributionAvailable;
			footprint.Coroutines = spike.CoroutineAttributionAvailable;
			footprint.AllocationCounterAvailable = spike.AllocationAvailable;
			int availablePhases = 0;
			for (int i = 0; i < KeyCount; i++)
			{
				footprint.TimingInstalled[i] = spike.TimingAvailable != null && i < spike.TimingAvailable.Length && spike.TimingAvailable[i];
				footprint.AllocationAvailable[i] = spike.AllocationKeyAvailable != null && i < spike.AllocationKeyAvailable.Length && spike.AllocationKeyAvailable[i];
			}
			if (spike.PhaseAvailable != null)
			{
				for (int i = 0; i < spike.PhaseAvailable.Length; i++)
				{
					if (spike.PhaseAvailable[i])
					{
						availablePhases++;
					}
				}
			}
			footprint.AvailablePlayerLoopPhases = availablePhases;
		}

		private static void ResetCaptureCounters()
		{
			captureElapsedSeconds = 0.0;
			nextWriterFlushSeconds = WriterFlushIntervalSeconds;
			nextMainRowId = 0L;
			nextSpikeRowId = 0L;
			fallbackFrameId = 0L;
			lastRecordedFrameId = 0L;
			accumulator = 0f;
			ResetInterval();
		}

		private static void ResetInterval()
		{
			intervalMinFrameMs = double.MaxValue;
			intervalMaxFrameMs = 0.0;
			intervalTotalFrameMs = 0.0;
			intervalFrameCount = 0;
			intervalStartFrameId = 0L;
			intervalEndFrameId = 0L;
			intervalGen0 = 0;
			intervalGen1 = 0;
			intervalGen2 = 0;
			intervalCollectionCountSamples = 0;
			intervalMainThreadAllocatedBytes = 0L;
			intervalBulkObservedCalls = 0L;
			intervalBulkDroppedCalls = 0L;
			intervalCoroutineObservedStarts = 0L;
			intervalCoroutineDroppedStarts = 0L;
			intervalCustomTimingObserved = 0L;
			intervalCustomTimingDropped = 0L;
			intervalCustomCounterObserved = 0L;
			intervalCustomCounterDropped = 0L;
			intervalFootprint = null;
			intervalFootprintSet = false;
			Array.Clear(intervalTotalMs, 0, intervalTotalMs.Length);
			Array.Clear(intervalMax, 0, intervalMax.Length);
			Array.Clear(intervalTimingSamples, 0, intervalTimingSamples.Length);
			Array.Clear(intervalTimingCalls, 0, intervalTimingCalls.Length);
			Array.Clear(intervalAllocKB, 0, intervalAllocKB.Length);
			Array.Clear(intervalAllocMaxKB, 0, intervalAllocMaxKB.Length);
			Array.Clear(intervalAllocationSamples, 0, intervalAllocationSamples.Length);
			Array.Clear(intervalAllocationObservations, 0, intervalAllocationObservations.Length);
		}

		private static void ResetCaptureMode()
		{
			isTimedCapture = false;
			isValidationCapture = false;
			timedCaptureDurationSeconds = 0f;
			timedCaptureElapsedSeconds = 0f;
		}

		private static string CreateCaptureId()
		{
			return DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N");
		}

		private static TimingCountGetter ResolveCountGetter(string name)
		{
			MethodInfo method = typeof(FrameTimings).GetMethod(name, BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(TimingKey) }, null);
			if (method == null || method.ReturnType != typeof(long))
			{
				return null;
			}
			return (TimingCountGetter)Delegate.CreateDelegate(typeof(TimingCountGetter), method);
		}

		private static long GetCurrentCount(TimingCountGetter getter, FrameTimings timings, TimingKey key, double observedValue)
		{
			if (getter != null)
			{
				return Math.Max(0L, getter(timings, key));
			}
			return observedValue > 0.0 ? 1 : 0;
		}

		private static long GetCurrentFrameId(FrameTimings timings)
		{
			if (CurrentFrameIdProperty != null)
			{
				try
				{
					return Convert.ToInt64(CurrentFrameIdProperty.GetValue(timings, null), CultureInfo.InvariantCulture);
				}
				catch (Exception ex)
				{
					RecordDegradation("frame identity", null, ex, false);
				}
			}
			return ++fallbackFrameId;
		}

		private static FieldInfo FindSpikeField(params string[] names)
		{
			for (int i = 0; i < names.Length; i++)
			{
				FieldInfo field = typeof(SpikeEvent).GetField(names[i], BindingFlags.Instance | BindingFlags.Public);
				if (field != null)
				{
					return field;
				}
			}
			return null;
		}

		private static long[] GetSpikeLongArray(SpikeEvent spike, FieldInfo field)
		{
			return field?.GetValue(spike) as long[];
		}

		private static long GetSpikeLong(SpikeEvent spike, FieldInfo field, long fallback)
		{
			if (field == null)
			{
				return fallback;
			}
			try
			{
				return Convert.ToInt64(field.GetValue(spike), CultureInfo.InvariantCulture);
			}
			catch
			{
				return fallback;
			}
		}

		private static float GetSpikeFloat(SpikeEvent spike, FieldInfo field, float fallback)
		{
			if (field == null)
			{
				return fallback;
			}
			try
			{
				return Convert.ToSingle(field.GetValue(spike), CultureInfo.InvariantCulture);
			}
			catch
			{
				return fallback;
			}
		}

		private static long GetSpikeCount(long[] counts, int index, double[] values, int valueIndex)
		{
			if (counts != null && index < counts.Length)
			{
				return Math.Max(0L, counts[index]);
			}
			return values != null && valueIndex < values.Length && values[valueIndex] > 0.0 ? 1 : 0;
		}

		private static void DisposeWriter(ref StreamWriter target, string stage, string path)
		{
			StreamWriter value = target;
			target = null;
			if (value == null)
			{
				return;
			}
			try
			{
				value.Flush();
				value.Dispose();
			}
			catch (Exception ex)
			{
				RecordDegradation(stage, path, ex, false);
			}
		}

		private static void RecordDegradation(string stage, string artifactPath, Exception exception, bool fatal)
		{
			degradationList.Add(new RecordingDegradation(stage, artifactPath, exception, fatal));
			if (fatal && LifecycleState != RecordingLifecycleState.Finalizing)
			{
				LifecycleState = RecordingLifecycleState.Failed;
			}
		}

		private static void InvokeLifecycleEvent(Action<bool> handlers, bool wasValidationCapture, string stage)
		{
			if (handlers == null)
			{
				return;
			}
			foreach (Action<bool> handler in handlers.GetInvocationList())
			{
				try
				{
					handler(wasValidationCapture);
				}
				catch (Exception ex)
				{
					RecordDegradation(stage, null, ex, false);
					Debug.LogWarning((object)("[OniProfiler] " + stage + " failed: " + ex.Message));
				}
			}
		}
	}
}
