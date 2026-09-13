using OniProfiler.Config;
using OniProfiler.Memory;
using PeterHan.PLib.Options;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class SpikeTracker
	{
		private const int BUFFER_SIZE = 50;

		private const int MINUTE_BUFFER_SIZE = 4096;

		private static readonly int keyCount;

		private static readonly int phaseCount;

		private static readonly SpikeEvent[] buffer;

		private static readonly double[][] systemMsPool;

		private static readonly double[][] allocKBPool;

		private static readonly bool[][] timingAvailablePool;

		private static readonly long[][] timingCallCountPool;

		private static readonly bool[][] allocationKeyAvailablePool;

		private static readonly long[][] allocationObservationCountPool;

		private static readonly double[][] phaseMsPool;

		private static readonly bool[][] phaseAvailablePool;

		private static readonly bool[][] phaseObservedPool;

		private static int writeIndex;

		private static int count;

		private static bool hasNewSpike;

		private static readonly bool[] topContribUsed;

		private static readonly float[] spikeTimestamps;

		private static int tsWriteIndex;

		private static int tsReadIndex;

		private static int tsCount;

		private static float cachedThreshold;

		private static bool thresholdLoaded;

		private static float thresholdOverride;

		private static bool hasThresholdOverride;

		public static bool HasNewSpike => hasNewSpike;

		public static int SpikeCount => count;

		public static float Threshold => GetThreshold();

		public static int SpikesPerMinute
		{
			get
			{
				if (tsCount == 0)
				{
					return 0;
				}
				PruneExpiredSpikes(Time.realtimeSinceStartup - 60f);
				return tsCount;
			}
		}

		static SpikeTracker()
		{
			keyCount = (int)TimingKey.COUNT;
			phaseCount = (int)LoopPhase.COUNT;
			buffer = new SpikeEvent[50];
			topContribUsed = new bool[keyCount];
			spikeTimestamps = new float[MINUTE_BUFFER_SIZE];
			cachedThreshold = 33f;
			systemMsPool = new double[50][];
			allocKBPool = new double[50][];
			timingAvailablePool = new bool[50][];
			timingCallCountPool = new long[50][];
			allocationKeyAvailablePool = new bool[50][];
			allocationObservationCountPool = new long[50][];
			phaseMsPool = new double[50][];
			phaseAvailablePool = new bool[50][];
			phaseObservedPool = new bool[50][];
			for (int i = 0; i < 50; i++)
			{
				systemMsPool[i] = new double[keyCount];
				allocKBPool[i] = new double[keyCount];
				timingAvailablePool[i] = new bool[keyCount];
				timingCallCountPool[i] = new long[keyCount];
				allocationKeyAvailablePool[i] = new bool[keyCount];
				allocationObservationCountPool[i] = new long[keyCount];
				phaseMsPool[i] = new double[phaseCount];
				phaseAvailablePool[i] = new bool[phaseCount];
				phaseObservedPool[i] = new bool[phaseCount];
			}
		}

		public static void CheckFrame(double frameDeltaMs, double unityUnscaledDeltaMs)
		{
			hasNewSpike = false;
			float threshold = GetThreshold();
			if (!(frameDeltaMs <= (double)threshold))
			{
				FrameTimings instance = FrameTimings.Instance;
				TimingPatchManager.ProbeSettings probes = TimingPatchManager.CurrentProbeSettings;
				GCData gc = GCMonitor.Current;
				double[] array = systemMsPool[writeIndex];
				double[] array2 = allocKBPool[writeIndex];
				bool[] timingAvailability = timingAvailablePool[writeIndex];
				long[] timingCallCounts = timingCallCountPool[writeIndex];
				bool[] allocationKeyAvailability = allocationKeyAvailablePool[writeIndex];
				long[] allocationObservationCounts = allocationObservationCountPool[writeIndex];
				bool allocationAvailable = GCMonitor.ThreadAllocationCounterSupported && probes.EnablePerSystemAllocationTracking;
				for (int i = 0; i < keyCount; i++)
				{
					TimingKey key = (TimingKey)i;
					timingAvailability[i] = TimingPatchManager.IsTimingKeyInstalled(key);
					timingCallCounts[i] = instance.GetCurrentCallCount(key);
					allocationKeyAvailability[i] = allocationAvailable && TimingPatchManager.IsAllocationKeySupported(key);
					allocationObservationCounts[i] = instance.GetCurrentAllocationObservationCount(key);
					array[i] = timingAvailability[i] ? instance.GetCurrentMs(key) : 0.0;
					array2[i] = allocationKeyAvailability[i] ? instance.GetCurrentAllocKB(key) : 0.0;
				}
				double[] array3 = phaseMsPool[writeIndex];
				bool[] phaseAvailability = phaseAvailablePool[writeIndex];
				bool[] phaseObservations = phaseObservedPool[writeIndex];
				for (int j = 0; j < phaseCount; j++)
				{
					LoopPhase phase = (LoopPhase)j;
					phaseAvailability[j] = PlayerLoopTimings.IsPhaseAvailable(phase);
					phaseObservations[j] = PlayerLoopTimings.IsPhaseObserved(phase);
					array3[j] = phaseObservations[j] ? PlayerLoopTimings.GetPhaseMs(phase) : 0.0;
				}
				SpikeEvent spikeEvent = new SpikeEvent
				{
					FrameId = instance.CurrentFrameId,
					ThresholdMs = threshold,
					WallTime = Time.realtimeSinceStartup,
					TotalMs = frameDeltaMs,
					UnityUnscaledDeltaMs = unityUnscaledDeltaMs,
					SystemMs = array,
					TimingAvailable = timingAvailability,
					TimingInstalled = timingAvailability,
					TimingCallCounts = timingCallCounts,
					AllocKB = array2,
					AllocationAvailable = allocationAvailable,
					AllocationKeyAvailable = allocationKeyAvailability,
					AllocationObservationCounts = allocationObservationCounts,
					CollectionCountDeltasAvailable = gc.CollectionCountDeltasAvailable,
					Gen0CollectionCountDelta = gc.Gen0CollectionCountDelta,
					Gen1CollectionCountDelta = gc.Gen1CollectionCountDelta,
					Gen2CollectionCountDelta = gc.Gen2CollectionCountDelta,
					GameUpdateGapMs = instance.GameUpdateGapMs,
					GameUpdateGapAvailable = instance.GameUpdateGapAvailable,
					Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample = instance.Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample,
					Gen2CollectionCountWindowAvailable = instance.Gen2CollectionCountWindowAvailable,
					PhaseMs = array3,
					PhaseAvailable = phaseAvailability,
					PhaseInstalled = phaseAvailability,
					PhaseObserved = phaseObservations,
					BulkTop5 = BulkUpdateTimings.Top5,
					BulkOwners = BulkUpdateTimings.TopOwners,
					BulkAttributionAvailable = probes.EnableBulkUpdateAttribution && BulkUpdateTimings.IsEnabled && BulkUpdateTimings.PatchCount > 0,
					BulkObservedCalls = BulkUpdateTimings.FrameObservedCount,
					BulkDroppedCalls = BulkUpdateTimings.FrameDroppedCount,
					CustomTimingTop5 = CustomMarkerTimings.TimingTop5,
					CustomCounterTop5 = CustomMarkerTimings.CounterTop5,
					CustomTimingObserved = CustomMarkerTimings.TimingObservedCount,
					CustomTimingDropped = CustomMarkerTimings.TimingDroppedCount,
					CustomCounterObserved = CustomMarkerTimings.CounterObservedCount,
					CustomCounterDropped = CustomMarkerTimings.CounterDroppedCount,
					CoroutineTop5 = CoroutineTimings.Top5,
					CoroutineTotal = CoroutineTimings.FrameTotal,
					CoroutineDroppedStarts = CoroutineTimings.FrameDroppedCount,
					CoroutineAttributionAvailable = probes.EnableCoroutineAttribution && CoroutineTimings.IsEnabled && CoroutineTimings.PatchCount > 0
				};
				spikeEvent.HarmonyPatchOwners = ModDetector.GetSpikeAttribution(spikeEvent);
				buffer[writeIndex] = spikeEvent;
				writeIndex = (writeIndex + 1) % 50;
				if (count < 50)
				{
					count++;
				}
				PruneExpiredSpikes(spikeEvent.WallTime - 60f);
				if (tsCount == spikeTimestamps.Length)
				{
					tsReadIndex = (tsReadIndex + 1) % spikeTimestamps.Length;
					tsCount--;
				}
				spikeTimestamps[tsWriteIndex] = spikeEvent.WallTime;
				tsWriteIndex = (tsWriteIndex + 1) % spikeTimestamps.Length;
				tsCount++;
				hasNewSpike = true;
			}
		}

		public static SpikeEvent? GetLastSpike()
		{
			if (count == 0)
			{
				return null;
			}
			int num = (writeIndex - 1 + 50) % 50;
			return buffer[num];
		}

		public static int GetTopContributors(SpikeEvent spike, TimingKey[] outKeys, double[] outMs, int maxCount)
		{
			int num = 0;
			for (int i = 0; i < keyCount; i++)
			{
				topContribUsed[i] = false;
			}
			for (int j = 0; j < maxCount && j < keyCount; j++)
			{
				double num2 = -1.0;
				int num3 = -1;
				for (int k = 0; k < keyCount; k++)
				{
					if (!topContribUsed[k])
					{
						TimingKey timingKey = (TimingKey)k;
						bool available = spike.TimingAvailable == null || (k < spike.TimingAvailable.Length && spike.TimingAvailable[k]);
						if (available && TimingKeyMetadata.IsAdditiveToMainThreadContributorSum(timingKey)
							&& timingKey != TimingKey.GameUpdate && timingKey != TimingKey.GameLateUpdate && spike.SystemMs[k] > num2)
						{
							num2 = spike.SystemMs[k];
							num3 = k;
						}
					}
				}
				if (num3 < 0 || num2 < 0.01)
				{
					break;
				}
				topContribUsed[num3] = true;
				outKeys[num] = (TimingKey)num3;
				outMs[num] = num2;
				num++;
			}
			return num;
		}

		public static void Reset()
		{
			writeIndex = 0;
			count = 0;
			tsWriteIndex = 0;
			tsReadIndex = 0;
			tsCount = 0;
			hasNewSpike = false;
		}

		private static float GetThreshold()
		{
			if (hasThresholdOverride)
			{
				return thresholdOverride;
			}
			if (!thresholdLoaded)
			{
				cachedThreshold = POptions.ReadSettings<OniProfilerOptions>()?.SpikeThresholdMs ?? 33f;
				thresholdLoaded = true;
			}
			return cachedThreshold;
		}

		public static void RefreshThreshold()
		{
			thresholdLoaded = false;
		}

		internal static void SetThresholdOverride(float? thresholdMs)
		{
			if (thresholdMs.HasValue)
			{
				thresholdOverride = Mathf.Max(1f, thresholdMs.Value);
				hasThresholdOverride = true;
			}
			else
			{
				thresholdOverride = 0f;
				hasThresholdOverride = false;
				RefreshThreshold();
			}
		}

		private static void PruneExpiredSpikes(float cutoff)
		{
			while (tsCount > 0 && spikeTimestamps[tsReadIndex] < cutoff)
			{
				tsReadIndex = (tsReadIndex + 1) % spikeTimestamps.Length;
				tsCount--;
			}
		}
	}
}
