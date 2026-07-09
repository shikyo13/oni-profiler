using System;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace OniProfiler.Timing
{
	public sealed class FrameTimings
	{
		private readonly int keyCount = 33;

		private readonly double ticksToMs;

		private readonly long[] currentTicks;

		private readonly long[] currentAllocBytes;

		private readonly double[] cachedAllocKB;

		private readonly double[] displayAllocKB;

		private readonly long[][] history;

		private int historySize;

		private int writeIndex;

		private int sampleCount;

		private long lastLateUpdateEndTs;

		private long thisUpdateStartTs;

		private double interFrameGapMs;

		private int gcCountAtUpdateStart;

		private long gcHeapAtStart;

		private bool gcDuringGameLogic;

		private bool lastFrameGCDuringLogic;

		private readonly double[] cachedCurrent;

		private readonly double[] cachedMin;

		private readonly double[] cachedAvg;

		private readonly double[] cachedMax;

		private readonly double[] lastNonZero;

		private readonly double[] displayCurrent;

		private readonly double[] displayAvg;

		private readonly double[] displayMax;

		private float displayTimer;

		private int displayFrameCount;

		private double displayFps;

		public static FrameTimings Instance { get; } = new FrameTimings();

		public double InterFrameGapMs => interFrameGapMs;

		public bool GCDuringGameLogic => lastFrameGCDuringLogic;

		public FrameTimings()
		{
			ticksToMs = 1000.0 / (double)Stopwatch.Frequency;
			historySize = 300;
			currentTicks = new long[keyCount];
			history = new long[keyCount][];
			for (int i = 0; i < keyCount; i++)
			{
				history[i] = new long[historySize];
			}
			cachedCurrent = new double[keyCount];
			cachedMin = new double[keyCount];
			cachedAvg = new double[keyCount];
			cachedMax = new double[keyCount];
			lastNonZero = new double[keyCount];
			displayCurrent = new double[keyCount];
			displayAvg = new double[keyCount];
			displayMax = new double[keyCount];
			currentAllocBytes = new long[keyCount];
			cachedAllocKB = new double[keyCount];
			displayAllocKB = new double[keyCount];
		}

		public static long StartTiming()
		{
			return Stopwatch.GetTimestamp();
		}

		public void StopTiming(TimingKey key, long startTimestamp)
		{
			if (startTimestamp > 0)
			{
				long value = Stopwatch.GetTimestamp() - startTimestamp;
				Interlocked.Add(ref currentTicks[(int)key], value);
			}
		}

		public void AddAlloc(TimingKey key, long bytes)
		{
			Interlocked.Add(ref currentAllocBytes[(int)key], bytes);
		}

		public void RecordUpdateStart(long timestamp)
		{
			thisUpdateStartTs = timestamp;
			if (lastLateUpdateEndTs > 0)
			{
				interFrameGapMs = (double)(timestamp - lastLateUpdateEndTs) * ticksToMs;
			}
		}

		public void RecordLateUpdateEnd()
		{
			lastLateUpdateEndTs = Stopwatch.GetTimestamp();
		}

		public void RecordGCCheckStart(long heapBytesAtStart)
		{
			gcCountAtUpdateStart = GC.CollectionCount(0);
			gcHeapAtStart = heapBytesAtStart;
		}

		public void NotifyGCDuringUpdate()
		{
			gcDuringGameLogic = true;
		}

		public void RecordGCCheckEnd()
		{
			bool flag = GC.CollectionCount(0) > gcCountAtUpdateStart;
			bool flag2 = gcHeapAtStart - GC.GetTotalMemory(forceFullCollection: false) > 52428800;
			gcDuringGameLogic = flag || flag2;
		}

		public void RecordFrameEnd()
		{
			lastFrameGCDuringLogic = gcDuringGameLogic;
			gcDuringGameLogic = false;
			for (int i = 0; i < keyCount; i++)
			{
				long num = Interlocked.Exchange(ref currentTicks[i], 0L);
				history[i][writeIndex] = num;
				double num2 = (double)num * ticksToMs;
				if (num2 > 0.001)
				{
					lastNonZero[i] = num2;
				}
				cachedCurrent[i] = ((num2 > 0.001) ? num2 : lastNonZero[i]);
			}
			for (int j = 0; j < keyCount; j++)
			{
				long num3 = Interlocked.Exchange(ref currentAllocBytes[j], 0L);
				cachedAllocKB[j] = ((num3 > 0) ? ((double)num3 / 1024.0) : 0.0);
			}
			writeIndex = (writeIndex + 1) % historySize;
			if (sampleCount < historySize)
			{
				sampleCount++;
			}
			ComputeStats();
			displayTimer += Time.unscaledDeltaTime;
			displayFrameCount++;
			if (displayTimer >= 0.25f)
			{
				displayFps = (float)displayFrameCount / displayTimer;
				displayFrameCount = 0;
				displayTimer = 0f;
				for (int k = 0; k < keyCount; k++)
				{
					displayCurrent[k] = cachedCurrent[k];
					displayAvg[k] = cachedAvg[k];
					displayMax[k] = cachedMax[k];
					displayAllocKB[k] = cachedAllocKB[k];
				}
			}
		}

		public void Reset()
		{
			for (int i = 0; i < keyCount; i++)
			{
				currentTicks[i] = 0L;
				currentAllocBytes[i] = 0L;
				cachedAllocKB[i] = 0.0;
				displayAllocKB[i] = 0.0;
				for (int j = 0; j < historySize; j++)
				{
					history[i][j] = 0L;
				}
			}
			writeIndex = 0;
			sampleCount = 0;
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

		public double GetCurrentAllocKB(TimingKey key)
		{
			return cachedAllocKB[(int)key];
		}

		public double GetDisplayAllocKB(TimingKey key)
		{
			return displayAllocKB[(int)key];
		}

		private void ComputeStats()
		{
			if (sampleCount == 0)
			{
				return;
			}
			for (int i = 0; i < keyCount; i++)
			{
				long num = long.MaxValue;
				long num2 = 0L;
				long num3 = 0L;
				for (int j = 0; j < sampleCount; j++)
				{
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
				}
				cachedMin[i] = (double)num * ticksToMs;
				cachedAvg[i] = (double)num3 / (double)sampleCount * ticksToMs;
				cachedMax[i] = (double)num2 * ticksToMs;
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
				TimingKey.PathProbe_Async => "Path Probe (async)", 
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
	}
}
