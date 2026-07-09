using System;
using System.Reflection;
using UnityEngine;

namespace OniProfiler.Memory
{
	public static class GCMonitor
	{
		private static int prevGen0;

		private static int prevGen1;

		private static int prevGen2;

		private static long prevHeapBytes;

		private static float prevTime;

		private static bool initialized;

		private const int GEN2_RING_SIZE = 10;

		private static float lastGen2Time;

		private static readonly float[] gen2Intervals = new float[10];

		private static int gen2WriteIndex;

		private static int gen2Count;

		private static float avgGen2Interval;

		public static GCData Current { get; private set; }

		public static bool IsIncrementalAvailable { get; private set; }

		public static string GCModeString { get; private set; } = "unknown";

		public static double IncrementalSliceMs { get; private set; }

		public static void LogCapabilities()
		{
			try
			{
				Type type = Type.GetType("UnityEngine.Scripting.GarbageCollector, UnityEngine.CoreModule");
				if (type == null)
				{
					Debug.Log((object)"[OniProfiler] GC capabilities: UnityEngine.Scripting.GarbageCollector not found");
					return;
				}
				PropertyInfo property = type.GetProperty("isIncremental", BindingFlags.Static | BindingFlags.Public);
				if (property != null)
				{
					IsIncrementalAvailable = (bool)property.GetValue(null);
				}
				PropertyInfo property2 = type.GetProperty("GCMode", BindingFlags.Static | BindingFlags.Public);
				if (property2 != null)
				{
					GCModeString = property2.GetValue(null)?.ToString() ?? "null";
				}
				PropertyInfo property3 = type.GetProperty("incrementalTimeSliceNanoseconds", BindingFlags.Static | BindingFlags.Public);
				if (property3 != null)
				{
					IncrementalSliceMs = (double)(ulong)property3.GetValue(null) / 1000000.0;
				}
				Debug.Log((object)$"[OniProfiler] GC capabilities: incremental={IsIncrementalAvailable}, mode={GCModeString}, sliceMs={IncrementalSliceMs:F3}");
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to probe GC capabilities: " + ex.Message));
			}
		}

		public static string GetCurrentGCMode()
		{
			try
			{
				return (Type.GetType("UnityEngine.Scripting.GarbageCollector, UnityEngine.CoreModule")?.GetProperty("GCMode", BindingFlags.Static | BindingFlags.Public))?.GetValue(null)?.ToString() ?? GCModeString;
			}
			catch
			{
				return GCModeString;
			}
		}

		public static void Update()
		{
			GCData current = default(GCData);
			long totalMemory = GC.GetTotalMemory(forceFullCollection: false);
			current.HeapSizeMB = (double)totalMemory / 1048576.0;
			int num = GC.CollectionCount(0);
			int num2 = GC.CollectionCount(1);
			int num3 = GC.CollectionCount(2);
			if (!initialized)
			{
				prevGen0 = num;
				prevGen1 = num2;
				prevGen2 = num3;
				prevHeapBytes = totalMemory;
				prevTime = Time.realtimeSinceStartup;
				initialized = true;
				Current = current;
				return;
			}
			current.Gen0Delta = num - prevGen0;
			current.Gen1Delta = num2 - prevGen1;
			current.Gen2Delta = num3 - prevGen2;
			if (prevHeapBytes - totalMemory > 52428800 && current.Gen2Delta == 0)
			{
				current.Gen2Delta = 1;
			}
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			if (current.Gen2Delta > 0)
			{
				if (lastGen2Time > 0f)
				{
					float num4 = realtimeSinceStartup - lastGen2Time;
					gen2Intervals[gen2WriteIndex] = num4;
					gen2WriteIndex = (gen2WriteIndex + 1) % 10;
					if (gen2Count < 10)
					{
						gen2Count++;
					}
					float num5 = 0f;
					for (int i = 0; i < gen2Count; i++)
					{
						num5 += gen2Intervals[i];
					}
					avgGen2Interval = num5 / (float)gen2Count;
				}
				lastGen2Time = realtimeSinceStartup;
			}
			current.TimeSinceLastGen2 = ((lastGen2Time > 0f) ? (realtimeSinceStartup - lastGen2Time) : 0f);
			current.AvgGen2Interval = avgGen2Interval;
			float num6 = realtimeSinceStartup - prevTime;
			if (num6 > 0.001f)
			{
				long num7 = totalMemory - prevHeapBytes;
				current.AllocationRateKBps = ((num7 > 0) ? ((double)num7 / 1024.0 / (double)num6) : 0.0);
			}
			prevGen0 = num;
			prevGen1 = num2;
			prevGen2 = num3;
			prevHeapBytes = totalMemory;
			prevTime = realtimeSinceStartup;
			Current = current;
		}
	}
}
