using System;
using System.Reflection;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.Memory
{
	public static class GCMonitor
	{
		private static int prevGen0;

		private static int prevGen1;

		private static int prevGen2;

		private static long prevHeapBytes;

		private static long prevAllocatedBytes;

		private static float prevTime;

		private static float nextHeapSampleTime;

		private static float lastHeapSampleTime;

		private static bool initialized;

		private static bool allocationCounterProbed;

		private static bool threadAllocationCounterSupported;

		private static object allocationProbeSink;

		private const int ALLOCATION_PROBE_BYTES = 4096;

		private const int GEN2_RING_SIZE = 10;

		private const float HEAP_SAMPLE_INTERVAL_SECONDS = 0.5f;

		private static float lastGen2Time;

		private static readonly float[] gen2Intervals = new float[GEN2_RING_SIZE];

		private static int gen2WriteIndex;

		private static int gen2Count;

		private static float avgGen2Interval;

		public static GCData Current { get; private set; }

		public static bool IsIncrementalAvailable { get; private set; }

		public static bool IncrementalGCEnabledAvailable { get; private set; }

		public static bool GCModeAvailable { get; private set; }

		public static bool IncrementalTimeSliceAvailable { get; private set; }

		public static string GCModeString { get; private set; } = "unknown";

		public static double IncrementalSliceMs { get; private set; }

		public static double ConfiguredIncrementalTimeSliceMs => IncrementalSliceMs;

		public static bool ThreadAllocationCounterSupported
		{
			get
			{
				EnsureAllocationCounterCapability();
				return threadAllocationCounterSupported;
			}
		}

		public static string AllocationCounterStatus { get; private set; } = "not probed";

		public static void LogCapabilities()
		{
			EnsureAllocationCounterCapability();
			IncrementalGCEnabledAvailable = false;
			GCModeAvailable = false;
			IncrementalTimeSliceAvailable = false;
			IsIncrementalAvailable = false;
			GCModeString = "unavailable";
			IncrementalSliceMs = 0.0;
			Debug.Log((object)("[OniProfiler] Thread allocation counter: " + AllocationCounterStatus));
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
					IncrementalGCEnabledAvailable = true;
				}
				PropertyInfo property2 = type.GetProperty("GCMode", BindingFlags.Static | BindingFlags.Public);
				if (property2 != null)
				{
					GCModeString = property2.GetValue(null)?.ToString() ?? "null";
					GCModeAvailable = true;
				}
				PropertyInfo property3 = type.GetProperty("incrementalTimeSliceNanoseconds", BindingFlags.Static | BindingFlags.Public);
				if (property3 != null)
				{
					IncrementalSliceMs = (double)(ulong)property3.GetValue(null) / 1000000.0;
					IncrementalTimeSliceAvailable = true;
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

		public static void Reset()
		{
			bool allocationCounterAvailable = ThreadAllocationCounterSupported;
			prevGen0 = GC.CollectionCount(0);
			prevGen1 = GC.CollectionCount(1);
			prevGen2 = GC.CollectionCount(2);
			prevHeapBytes = GC.GetTotalMemory(forceFullCollection: false);
			prevAllocatedBytes = allocationCounterAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0L;
			prevTime = Time.realtimeSinceStartup;
			nextHeapSampleTime = prevTime + HEAP_SAMPLE_INTERVAL_SECONDS;
			lastHeapSampleTime = prevTime;
			initialized = true;
			lastGen2Time = 0f;
			gen2WriteIndex = 0;
			gen2Count = 0;
			avgGen2Interval = 0f;
			Array.Clear(gen2Intervals, 0, gen2Intervals.Length);
			Current = new GCData
			{
				HeapSizeMB = (double)prevHeapBytes / 1048576.0,
				AllocationRateAvailable = allocationCounterAvailable
			};
		}

		public static void Update()
		{
			GCData current = default(GCData);
			bool allocationCounterAvailable = ThreadAllocationCounterSupported;
			float realtimeSinceStartup = Time.realtimeSinceStartup;
			if (realtimeSinceStartup >= nextHeapSampleTime)
			{
				prevHeapBytes = GC.GetTotalMemory(forceFullCollection: false);
				lastHeapSampleTime = realtimeSinceStartup;
				nextHeapSampleTime = realtimeSinceStartup + HEAP_SAMPLE_INTERVAL_SECONDS;
			}
			long totalMemory = prevHeapBytes;
			long allocatedBytes = allocationCounterAvailable ? GC.GetAllocatedBytesForCurrentThread() : 0L;
			current.HeapSizeMB = (double)totalMemory / 1048576.0;
			current.HeapSampleAgeSeconds = Math.Max(0f, realtimeSinceStartup - lastHeapSampleTime);
			current.AllocationRateAvailable = allocationCounterAvailable;
			int num = GC.CollectionCount(0);
			int num2 = GC.CollectionCount(1);
			int num3 = GC.CollectionCount(2);
			FrameTimings.Instance.RecordGen2CollectionCountWindowEnd(num3);
			if (!initialized)
			{
				prevGen0 = num;
				prevGen1 = num2;
				prevGen2 = num3;
				prevHeapBytes = totalMemory;
				prevAllocatedBytes = allocatedBytes;
				prevTime = Time.realtimeSinceStartup;
				initialized = true;
				Current = current;
				return;
			}
			current.Gen0CollectionCountDelta = num - prevGen0;
			current.Gen1CollectionCountDelta = num2 - prevGen1;
			current.Gen2CollectionCountDelta = num3 - prevGen2;
			current.CollectionCountDeltasAvailable = true;
			if (current.Gen2CollectionCountDelta > 0)
			{
				if (lastGen2Time > 0f)
				{
					float num4 = realtimeSinceStartup - lastGen2Time;
					gen2Intervals[gen2WriteIndex] = num4;
					gen2WriteIndex = (gen2WriteIndex + 1) % GEN2_RING_SIZE;
					if (gen2Count < GEN2_RING_SIZE)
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
			current.SecondsSinceLastGen2CollectionCountIncreaseObserved = ((lastGen2Time > 0f) ? (realtimeSinceStartup - lastGen2Time) : 0f);
			current.AverageSecondsBetweenGen2CollectionCountIncreaseObservations = avgGen2Interval;
			float num6 = realtimeSinceStartup - prevTime;
			if (allocationCounterAvailable)
			{
				long num7 = allocatedBytes - prevAllocatedBytes;
				current.AllocatedBytesDelta = Math.Max(0L, num7);
				if (num6 > 0.001f)
				{
					current.AllocationRateKBps = (double)current.AllocatedBytesDelta / 1024.0 / (double)num6;
				}
			}
			prevGen0 = num;
			prevGen1 = num2;
			prevGen2 = num3;
			prevAllocatedBytes = allocatedBytes;
			prevTime = realtimeSinceStartup;
			Current = current;
		}

		private static void EnsureAllocationCounterCapability()
		{
			if (allocationCounterProbed)
			{
				return;
			}

			allocationCounterProbed = true;
			try
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				allocationProbeSink = new byte[ALLOCATION_PROBE_BYTES];
				long delta = GC.GetAllocatedBytesForCurrentThread() - before;
				threadAllocationCounterSupported = delta >= ALLOCATION_PROBE_BYTES;
				AllocationCounterStatus = threadAllocationCounterSupported
					? "available"
					: "unavailable (runtime returned no allocation delta)";
			}
			catch (Exception ex)
			{
				threadAllocationCounterSupported = false;
				AllocationCounterStatus = "unavailable (" + ex.GetType().Name + ")";
			}

		}
	}
}
