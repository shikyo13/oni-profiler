using OniProfiler.Config;
using OniProfiler.Memory;
using PeterHan.PLib.Options;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class SpikeTracker
	{
		private const int BUFFER_SIZE = 50;

		private const int MINUTE_BUFFER_SIZE = 300;

		private static readonly int keyCount;

		private static readonly int phaseCount;

		private static readonly SpikeEvent[] buffer;

		private static readonly double[][] systemMsPool;

		private static readonly double[][] allocKBPool;

		private static readonly double[][] phaseMsPool;

		private static int writeIndex;

		private static int count;

		private static bool hasNewSpike;

		private static readonly bool[] topContribUsed;

		private static readonly float[] spikeTimestamps;

		private static int tsWriteIndex;

		private static int tsCount;

		private static float cachedThreshold;

		private static bool thresholdLoaded;

		public static bool HasNewSpike => hasNewSpike;

		public static int SpikeCount => count;

		public static float Threshold => cachedThreshold;

		public static int SpikesPerMinute
		{
			get
			{
				if (tsCount == 0)
				{
					return 0;
				}
				float num = Time.realtimeSinceStartup - 60f;
				int num2 = 0;
				for (int i = 0; i < tsCount; i++)
				{
					if (spikeTimestamps[i] >= num)
					{
						num2++;
					}
				}
				return num2;
			}
		}

		static SpikeTracker()
		{
			keyCount = 33;
			phaseCount = 10;
			buffer = new SpikeEvent[50];
			topContribUsed = new bool[keyCount];
			spikeTimestamps = new float[300];
			cachedThreshold = 33f;
			systemMsPool = new double[50][];
			allocKBPool = new double[50][];
			phaseMsPool = new double[50][];
			for (int i = 0; i < 50; i++)
			{
				systemMsPool[i] = new double[keyCount];
				allocKBPool[i] = new double[keyCount];
				phaseMsPool[i] = new double[phaseCount];
			}
		}

		public static void CheckFrame(double frameDeltaMs, double wallClockMs)
		{
			hasNewSpike = false;
			float threshold = GetThreshold();
			if (!(frameDeltaMs <= (double)threshold))
			{
				FrameTimings instance = FrameTimings.Instance;
				double[] array = systemMsPool[writeIndex];
				double[] array2 = allocKBPool[writeIndex];
				for (int i = 0; i < keyCount; i++)
				{
					array[i] = instance.GetCurrentMs((TimingKey)i);
					array2[i] = instance.GetCurrentAllocKB((TimingKey)i);
				}
				double[] array3 = phaseMsPool[writeIndex];
				for (int j = 0; j < phaseCount; j++)
				{
					array3[j] = PlayerLoopTimings.GetPhaseMs((LoopPhase)j);
				}
				SpikeEvent spikeEvent = new SpikeEvent
				{
					WallTime = Time.realtimeSinceStartup,
					TotalMs = frameDeltaMs,
					WallClockCycleMs = wallClockMs,
					SystemMs = array,
					AllocKB = array2,
					Gen2GC = (GCMonitor.Current.Gen2Delta > 0),
					InterFrameGapMs = instance.InterFrameGapMs,
					GCDuringGameLogic = instance.GCDuringGameLogic,
					PhaseMs = array3,
					BulkTop5 = BulkUpdateTimings.Top5,
					BulkOwners = BulkUpdateTimings.TopOwners,
					CustomTimingTop5 = CustomMarkerTimings.TimingTop5,
					CustomCounterTop5 = CustomMarkerTimings.CounterTop5,
					CoroutineTop5 = CoroutineTimings.Top5,
					CoroutineTotal = CoroutineTimings.FrameTotal
				};
				buffer[writeIndex] = spikeEvent;
				writeIndex = (writeIndex + 1) % 50;
				if (count < 50)
				{
					count++;
				}
				spikeTimestamps[tsWriteIndex] = spikeEvent.WallTime;
				tsWriteIndex = (tsWriteIndex + 1) % 300;
				if (tsCount < 300)
				{
					tsCount++;
				}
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
						if (timingKey != TimingKey.GameUpdate && timingKey != TimingKey.GameLateUpdate && spike.SystemMs[k] > num2)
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
			tsCount = 0;
			hasNewSpike = false;
		}

		private static float GetThreshold()
		{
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
	}
}
