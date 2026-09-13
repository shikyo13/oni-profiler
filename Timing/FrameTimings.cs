using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace OniProfiler.Timing
{
	public sealed class FrameTimings
	{
		private static readonly int KeyCount = (int)TimingKey.COUNT;

		private readonly double ticksToMs;

		private readonly long[] currentTicks;

		private readonly long[] currentCallCounts;

		private readonly long[] currentAllocBytes;

		private readonly long[] currentAllocationObservationCounts;

		private readonly double[] cachedAllocKB;

		private readonly double[] displayAllocKB;

		private readonly long[] cachedCallCounts;

		private readonly long[] displayCallCounts;

		private readonly long[] cachedAllocationObservationCounts;

		private readonly long[] displayAllocationObservationCounts;

		private readonly int[] cachedActiveFrameCounts;

		private readonly int[] displayActiveFrameCounts;

		private long[][] history;

		private long[][] historyCallCounts;

		private int historySize;

		private int writeIndex;

		private int sampleCount;

		private long lastLateUpdateEndTs;

		private double gameUpdateGapMs;

		private bool gameUpdateGapAvailable;

		private int gen2CollectionCountAtGameUpdateStart;

		private bool gen2CollectionCountWindowStarted;

		private int gen2CollectionCountDeltaFromGameUpdateStartToFrameSample;

		private int lastFrameGen2CollectionCountDeltaFromGameUpdateStartToFrameSample;

		private bool lastFrameGen2CollectionCountWindowAvailable;

		private readonly double[] cachedCurrent;

		private readonly double[] cachedMin;

		private readonly double[] cachedAvg;

		private readonly double[] cachedMax;

		private readonly double[] displayCurrent;

		private readonly double[] displayAvg;

		private readonly double[] displayMax;

		private float displayTimer;

		private int displayFrameCount;

		private double displayFps;

		private double currentFrameCycleMs;

		private double displayFrameCycleMs;

		private int displayVersion;

		private long currentFrameId;

		private long displayFrameId;

		public const string Gen2CollectionCountWindowName = "Game.Update start to GCMonitor.Update frame sample";

		public static FrameTimings Instance { get; } = new FrameTimings();

		public double GameUpdateGapMs => gameUpdateGapMs;

		public bool GameUpdateGapAvailable => gameUpdateGapAvailable;

		public int Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample => lastFrameGen2CollectionCountDeltaFromGameUpdateStartToFrameSample;

		public bool Gen2CollectionCountWindowAvailable => lastFrameGen2CollectionCountWindowAvailable;

		public bool GCSinceGameUpdateStart => lastFrameGen2CollectionCountDeltaFromGameUpdateStartToFrameSample > 0;

		public int DisplayVersion => displayVersion;

		public long CurrentFrameId => Interlocked.Read(ref currentFrameId);

		public long DisplayFrameId => Interlocked.Read(ref displayFrameId);

		public FrameTimings()
		{
			ticksToMs = 1000.0 / (double)Stopwatch.Frequency;
			historySize = 300;
			currentTicks = new long[KeyCount];
			currentCallCounts = new long[KeyCount];
			history = new long[KeyCount][];
			historyCallCounts = new long[KeyCount][];
			for (int i = 0; i < KeyCount; i++)
			{
				history[i] = new long[historySize];
				historyCallCounts[i] = new long[historySize];
			}
			cachedCurrent = new double[KeyCount];
			cachedMin = new double[KeyCount];
			cachedAvg = new double[KeyCount];
			cachedMax = new double[KeyCount];
			displayCurrent = new double[KeyCount];
			displayAvg = new double[KeyCount];
			displayMax = new double[KeyCount];
			currentAllocBytes = new long[KeyCount];
			currentAllocationObservationCounts = new long[KeyCount];
			cachedAllocKB = new double[KeyCount];
			displayAllocKB = new double[KeyCount];
			cachedCallCounts = new long[KeyCount];
			displayCallCounts = new long[KeyCount];
			cachedAllocationObservationCounts = new long[KeyCount];
			displayAllocationObservationCounts = new long[KeyCount];
			cachedActiveFrameCounts = new int[KeyCount];
			displayActiveFrameCounts = new int[KeyCount];
		}

		public static long StartTiming()
		{
			return Stopwatch.GetTimestamp();
		}

		public void StopTiming(TimingKey key, long startTimestamp)
		{
			int index = (int)key;
			if (startTimestamp > 0 && index >= 0 && index < KeyCount)
			{
				long value = Stopwatch.GetTimestamp() - startTimestamp;
				Interlocked.Add(ref currentTicks[index], Math.Max(0L, value));
				Interlocked.Increment(ref currentCallCounts[index]);
			}
		}

		public void AddAlloc(TimingKey key, long bytes)
		{
			RecordAllocation(key, bytes);
		}

		public void RecordAllocation(TimingKey key, long bytes)
		{
			int index = (int)key;
			if (index < 0 || index >= KeyCount)
			{
				return;
			}
			if (bytes > 0)
			{
				Interlocked.Add(ref currentAllocBytes[index], bytes);
			}
			Interlocked.Increment(ref currentAllocationObservationCounts[index]);
		}

		public void RecordUpdateStart(long timestamp)
		{
			if (lastLateUpdateEndTs > 0)
			{
				gameUpdateGapMs = Math.Max(0.0, (double)(timestamp - lastLateUpdateEndTs) * ticksToMs);
				gameUpdateGapAvailable = true;
			}
			else
			{
				gameUpdateGapMs = 0.0;
				gameUpdateGapAvailable = false;
			}
		}

		public void RecordLateUpdateEnd()
		{
			lastLateUpdateEndTs = Stopwatch.GetTimestamp();
		}

		public void RecordGen2CollectionCountWindowStart()
		{
			gen2CollectionCountAtGameUpdateStart = GC.CollectionCount(2);
			gen2CollectionCountWindowStarted = true;
		}

		public void RecordGen2CollectionCountWindowEnd(int currentGen2CollectionCount)
		{
			if (!gen2CollectionCountWindowStarted)
			{
				return;
			}
			int delta = Math.Max(0, currentGen2CollectionCount - gen2CollectionCountAtGameUpdateStart);
			gen2CollectionCountDeltaFromGameUpdateStartToFrameSample = Math.Max(gen2CollectionCountDeltaFromGameUpdateStartToFrameSample, delta);
		}

		public void RecordGCWindowStart()
		{
			RecordGen2CollectionCountWindowStart();
		}

		public void RecordGCWindowEnd(int currentGen2Count)
		{
			RecordGen2CollectionCountWindowEnd(currentGen2Count);
		}

		public void RecordFrameEnd(double frameCycleMs)
		{
			long completedFrameId = Interlocked.Increment(ref currentFrameId);
			currentFrameCycleMs = Math.Max(0.0, frameCycleMs);
			lastFrameGen2CollectionCountDeltaFromGameUpdateStartToFrameSample = gen2CollectionCountDeltaFromGameUpdateStartToFrameSample;
			lastFrameGen2CollectionCountWindowAvailable = gen2CollectionCountWindowStarted;
			gen2CollectionCountWindowStarted = false;
			gen2CollectionCountDeltaFromGameUpdateStartToFrameSample = 0;
			for (int i = 0; i < KeyCount; i++)
			{
				TimingKey key = (TimingKey)i;
				long num = Interlocked.Exchange(ref currentTicks[i], 0L);
				long callCount = Interlocked.Exchange(ref currentCallCounts[i], 0L);
				bool available = TimingPatchManager.IsTimingKeyAvailable(key);
				history[i][writeIndex] = available ? num : 0L;
				historyCallCounts[i][writeIndex] = available ? callCount : 0L;
				cachedCurrent[i] = available ? (double)num * ticksToMs : 0.0;
				cachedCallCounts[i] = available ? callCount : 0L;
			}
			bool allocationTracking = TimingPatchManager.CurrentProbeSettings.EnablePerSystemAllocationTracking;
			for (int j = 0; j < KeyCount; j++)
			{
				long num3 = Interlocked.Exchange(ref currentAllocBytes[j], 0L);
				long observationCount = Interlocked.Exchange(ref currentAllocationObservationCounts[j], 0L);
				if (!allocationTracking || !TimingPatchManager.IsAllocationKeySupported((TimingKey)j))
				{
					cachedAllocKB[j] = 0.0;
					cachedAllocationObservationCounts[j] = 0L;
					continue;
				}
				cachedAllocKB[j] = ((num3 > 0) ? ((double)num3 / 1024.0) : 0.0);
				cachedAllocationObservationCounts[j] = observationCount;
			}
			writeIndex = (writeIndex + 1) % historySize;
			if (sampleCount < historySize)
			{
				sampleCount++;
			}
			displayTimer += Time.unscaledDeltaTime;
			displayFrameCount++;
			if (displayTimer >= 0.25f)
			{
				ComputeStats();
				displayFps = (float)displayFrameCount / displayTimer;
				displayFrameCycleMs = currentFrameCycleMs;
				displayFrameCount = 0;
				displayTimer = 0f;
				for (int k = 0; k < KeyCount; k++)
				{
					displayCurrent[k] = cachedCurrent[k];
					displayAvg[k] = cachedAvg[k];
					displayMax[k] = cachedMax[k];
					displayAllocKB[k] = cachedAllocKB[k];
					displayCallCounts[k] = cachedCallCounts[k];
					displayAllocationObservationCounts[k] = cachedAllocationObservationCounts[k];
					displayActiveFrameCounts[k] = cachedActiveFrameCounts[k];
				}
				Interlocked.Exchange(ref displayFrameId, completedFrameId);
				displayVersion++;
			}
		}

		public void Reset(bool preserveFrameBoundary = false)
		{
			long preservedLateUpdateEnd = preserveFrameBoundary ? lastLateUpdateEndTs : 0L;
			for (int i = 0; i < KeyCount; i++)
			{
				Interlocked.Exchange(ref currentTicks[i], 0L);
				Interlocked.Exchange(ref currentCallCounts[i], 0L);
				Interlocked.Exchange(ref currentAllocBytes[i], 0L);
				Interlocked.Exchange(ref currentAllocationObservationCounts[i], 0L);
				cachedCurrent[i] = 0.0;
				cachedMin[i] = 0.0;
				cachedAvg[i] = 0.0;
				cachedMax[i] = 0.0;
				displayCurrent[i] = 0.0;
				displayAvg[i] = 0.0;
				displayMax[i] = 0.0;
				cachedAllocKB[i] = 0.0;
				displayAllocKB[i] = 0.0;
				cachedCallCounts[i] = 0L;
				displayCallCounts[i] = 0L;
				cachedAllocationObservationCounts[i] = 0L;
				displayAllocationObservationCounts[i] = 0L;
				cachedActiveFrameCounts[i] = 0;
				displayActiveFrameCounts[i] = 0;
				for (int j = 0; j < historySize; j++)
				{
					history[i][j] = 0L;
					historyCallCounts[i][j] = 0L;
				}
			}
			writeIndex = 0;
			sampleCount = 0;
			lastLateUpdateEndTs = preservedLateUpdateEnd;
			gameUpdateGapMs = 0.0;
			gameUpdateGapAvailable = false;
			gen2CollectionCountAtGameUpdateStart = 0;
			gen2CollectionCountWindowStarted = false;
			gen2CollectionCountDeltaFromGameUpdateStartToFrameSample = 0;
			lastFrameGen2CollectionCountDeltaFromGameUpdateStartToFrameSample = 0;
			lastFrameGen2CollectionCountWindowAvailable = false;
			displayTimer = 0f;
			displayFrameCount = 0;
			displayFps = 0.0;
			currentFrameCycleMs = 0.0;
			displayFrameCycleMs = 0.0;
			Interlocked.Exchange(ref displayFrameId, CurrentFrameId);
			displayVersion++;
		}

		public void SetHistoryDepth(int frameCount)
		{
			int clampedFrameCount = Math.Max(60, Math.Min(600, frameCount));
			if (historySize == clampedFrameCount)
			{
				return;
			}

			historySize = clampedFrameCount;
			history = new long[KeyCount][];
			historyCallCounts = new long[KeyCount][];
			for (int i = 0; i < KeyCount; i++)
			{
				history[i] = new long[historySize];
				historyCallCounts[i] = new long[historySize];
			}
			Reset();
		}

		public double GetCurrentMs(TimingKey key)
		{
			return cachedCurrent[(int)key];
		}

		public double GetMinMs(TimingKey key)
		{
			return cachedMin[(int)key];
		}

		public double GetAvgMs(TimingKey key)
		{
			return cachedAvg[(int)key];
		}

		public double GetMaxMs(TimingKey key)
		{
			return cachedMax[(int)key];
		}

		public double GetDisplayCurrentMs(TimingKey key)
		{
			return displayCurrent[(int)key];
		}

		public double GetDisplayAvgMs(TimingKey key)
		{
			return displayAvg[(int)key];
		}

		public double GetDisplayMaxMs(TimingKey key)
		{
			return displayMax[(int)key];
		}

		public double GetDisplayFps()
		{
			return displayFps;
		}

		public double GetCurrentFrameCycleMs()
		{
			return currentFrameCycleMs;
		}

		public double GetDisplayFrameCycleMs()
		{
			return displayFrameCycleMs;
		}

		public double GetCurrentAllocKB(TimingKey key)
		{
			return cachedAllocKB[(int)key];
		}

		public double GetDisplayAllocKB(TimingKey key)
		{
			return displayAllocKB[(int)key];
		}

		public long GetCurrentCallCount(TimingKey key)
		{
			return cachedCallCounts[(int)key];
		}

		public long GetDisplayCallCount(TimingKey key)
		{
			return displayCallCounts[(int)key];
		}

		public long GetCurrentAllocationObservationCount(TimingKey key)
		{
			return cachedAllocationObservationCounts[(int)key];
		}

		public long GetDisplayAllocationObservationCount(TimingKey key)
		{
			return displayAllocationObservationCounts[(int)key];
		}

		public bool WasObservedThisFrame(TimingKey key)
		{
			return GetCurrentCallCount(key) > 0;
		}

		public bool WasObservedInDisplayFrame(TimingKey key)
		{
			return GetDisplayCallCount(key) > 0;
		}

		public bool WasObservedInDisplayHistory(TimingKey key)
		{
			return displayActiveFrameCounts[(int)key] > 0;
		}

		private void ComputeStats()
		{
			if (sampleCount == 0)
			{
				return;
			}
			for (int i = 0; i < KeyCount; i++)
			{
				if (!TimingPatchManager.IsTimingKeyAvailable((TimingKey)i))
				{
					cachedMin[i] = 0.0;
					cachedAvg[i] = 0.0;
					cachedMax[i] = 0.0;
					cachedActiveFrameCounts[i] = 0;
					continue;
				}
				long num = long.MaxValue;
				long num2 = 0L;
				long num3 = 0L;
				int activeFrames = 0;
				for (int j = 0; j < sampleCount; j++)
				{
					if (historyCallCounts[i][j] <= 0L)
					{
						continue;
					}
					long num4 = history[i][j];
					if (num4 < num)
					{
						num = num4;
					}
					if (num4 > num2)
					{
						num2 = num4;
					}
					num3 += num4;
					activeFrames++;
				}
				if (activeFrames == 0)
				{
					cachedMin[i] = 0.0;
					cachedAvg[i] = 0.0;
					cachedMax[i] = 0.0;
					cachedActiveFrameCounts[i] = 0;
				}
				else
				{
					cachedMin[i] = (double)num * ticksToMs;
					cachedAvg[i] = (double)num3 / activeFrames * ticksToMs;
					cachedMax[i] = (double)num2 * ticksToMs;
					cachedActiveFrameCounts[i] = activeFrames;
				}
			}
		}

		public static TimingCategory GetCategory(TimingKey key)
		{
			switch (key)
			{
			case TimingKey.GameUpdate:
			case TimingKey.GameLateUpdate:
				return TimingCategory.Frame;
			case TimingKey.Sim200ms:
			case TimingKey.GasConduit:
			case TimingKey.LiquidConduit:
			case TimingKey.SolidConduit:
			case TimingKey.CircuitFirst:
			case TimingKey.CircuitLast:
			case TimingKey.EnergySim:
				return TimingCategory.Simulation;
			case TimingKey.PathProbe:
			case TimingKey.PathProbe_Async:
			case TimingKey.NavGridUpdate:
			case TimingKey.GroupProberRebuild:
			case TimingKey.PathfindingUpdate:
			case TimingKey.BrainAdvance:
			case TimingKey.FindNextChore:
			case TimingKey.FetchUpdatePickups:
			case TimingKey.SensorUpdate:
				return TimingCategory.AI;
			case TimingKey.RoomProber:
			case TimingKey.DecorRecalc:
			case TimingKey.GameScheduler:
				return TimingCategory.World;
			case TimingKey.SMRender:
			case TimingKey.SMRenderEveryTick:
			case TimingKey.OverlayRefresh:
			case TimingKey.GlobalLateUpdate:
			case TimingKey.AnimBatchUpdate:
			case TimingKey.WorldLateUpdate:
			case TimingKey.PropertyTexUpdate:
			case TimingKey.KCompSpawnUpdate:
			case TimingKey.GlobalUpdate:
			case TimingKey.OnDemandUpdate:
			case TimingKey.GridVisAreaUpdate:
				return TimingCategory.Rendering;
			case TimingKey.OniProfilerSelf:
				return TimingCategory.Diagnostics;
			default:
				return TimingCategory.Frame;
			}
		}

		public static string GetDisplayName(TimingKey key)
		{
			return key switch
			{
				TimingKey.GameUpdate => "Game.Update", 
				TimingKey.GameLateUpdate => "Game.LateUpdate", 
				TimingKey.Sim200ms => "Sim200ms (total)", 
				TimingKey.GasConduit => "Gas Conduit", 
				TimingKey.LiquidConduit => "Liquid Conduit", 
				TimingKey.SolidConduit => "Solid Conduit", 
				TimingKey.CircuitFirst => "Circuit (first)", 
				TimingKey.CircuitLast => "Circuit (last)", 
				TimingKey.EnergySim => "Energy Sim", 
				TimingKey.PathProbe => "Path Probe", 
				TimingKey.PathProbe_Async => "Path Probe (worker CPU; non-additive)",
				TimingKey.NavGridUpdate => "Nav Grid Update",
				TimingKey.GroupProberRebuild => "Group Prober Rebuild",
				TimingKey.PathfindingUpdate => "Pathfinding Update",
				TimingKey.BrainAdvance => "Brain Advance", 
				TimingKey.FindNextChore => "Find Chore", 
				TimingKey.FetchUpdatePickups => "Fetch Pickups", 
				TimingKey.SensorUpdate => "Sensor Update", 
				TimingKey.RoomProber => "Room Prober", 
				TimingKey.DecorRecalc => "Decor Recalc", 
				TimingKey.GameScheduler => "Scheduler", 
				TimingKey.SMRender => "SM Render", 
				TimingKey.SMRenderEveryTick => "SM RenderEveryTick", 
				TimingKey.OverlayRefresh => "Overlay Refresh", 
				TimingKey.GlobalLateUpdate => "Global.LateUpdate", 
				TimingKey.AnimBatchUpdate => "Anim Batch Update", 
				TimingKey.WorldLateUpdate => "World.LateUpdate", 
				TimingKey.PropertyTexUpdate => "Property Textures", 
				TimingKey.KCompSpawnUpdate => "KComp Spawn", 
				TimingKey.GlobalUpdate => "Global.Update", 
				TimingKey.OnDemandUpdate => "OnDemand Updater", 
				TimingKey.GridVisAreaUpdate => "Grid VisArea", 
				TimingKey.OniProfilerSelf => "OniProfiler Self", 
				_ => key.ToString(), 
			};
		}

		public static TimingContributionKind GetContributionKind(TimingKey key)
		{
			return TimingKeyMetadata.GetContributionKind(key);
		}

		public static bool IsMainThreadAdditive(TimingKey key)
		{
			return TimingKeyMetadata.IsAdditiveToMainThreadContributorSum(key);
		}
	}
}
