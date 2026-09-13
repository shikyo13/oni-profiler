using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using OniProfiler.Memory;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class SystemPatches
	{
		public struct TimingState
		{
			public long StartTimestamp;

			public long StartAllocatedBytes;

			public bool TracksAllocation;

			public bool Completed;
		}

		private static int mainThreadId;

		private static bool mainThreadIdSet;

		private static bool allocationTrackingEnabled;

		public static MethodInfo GetPrefix(TimingKey key)
		{
			return AccessTools.Method(typeof(SystemPatches), "TimingPrefix", (Type[])null, (Type[])null);
		}

		public static MethodInfo GetFinalizer(TimingKey key)
		{
			// Endpoint names are retained for source compatibility, but are installed only as Harmony finalizers.
			string text = "Postfix_" + key;
			return AccessTools.Method(typeof(SystemPatches), text, (Type[])null, (Type[])null);
		}

		public static MethodInfo GetPostfix(TimingKey key)
		{
			return GetFinalizer(key);
		}

		public static MethodInfo GetConduitFinalizer()
		{
			return AccessTools.Method(typeof(SystemPatches), "Postfix_Conduit", (Type[])null, (Type[])null);
		}

		public static MethodInfo GetConduitPostfix()
		{
			return GetConduitFinalizer();
		}

		public static void Configure(bool enableAllocationTracking)
		{
			EnsureMainThreadId();
			allocationTrackingEnabled = enableAllocationTracking && GCMonitor.ThreadAllocationCounterSupported;
		}

		private static void EnsureMainThreadId()
		{
			if (!mainThreadIdSet)
			{
				SetMainThreadId();
			}
		}

		private static void SetMainThreadId()
		{
			mainThreadId = Thread.CurrentThread.ManagedThreadId;
			mainThreadIdSet = true;
		}

		private static void CaptureAllocationState(ref TimingState state, long allocatedBytes)
		{
			if (allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				state.StartAllocatedBytes = allocatedBytes;
				state.TracksAllocation = true;
			}
		}

		private static void CaptureAllocationState(ref TimingState state)
		{
			if (allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				state.StartAllocatedBytes = GC.GetAllocatedBytesForCurrentThread();
				state.TracksAllocation = true;
			}
		}

		private static void CompleteTiming(TimingKey key, ref TimingState state)
		{
			if (state.Completed)
			{
				return;
			}
			state.Completed = true;
			try
			{
				FrameTimings.Instance.StopTiming(key, state.StartTimestamp);
				RecordAlloc(key, state);
			}
			catch
			{
			}
		}

		private static void RecordAlloc(TimingKey key, TimingState state)
		{
			if (TimingPatchManager.IsAllocationKeySupported(key) && state.TracksAllocation && allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				try
				{
					long bytes = Math.Max(0L, GC.GetAllocatedBytesForCurrentThread() - state.StartAllocatedBytes);
					FrameTimings.Instance.RecordAllocation(key, bytes);
				}
				catch
				{
				}
			}
		}

		public static void TimingPrefix(out TimingState __state)
		{
			__state = new TimingState
			{
				StartTimestamp = Stopwatch.GetTimestamp()
			};
			EnsureMainThreadId();
			if (allocationTrackingEnabled)
			{
				try
				{
					CaptureAllocationState(ref __state);
				}
				catch
				{
					__state.TracksAllocation = false;
				}
			}
		}

		public static void TimingPrefix_GameUpdate(out TimingState __state)
		{
			long timestamp = Stopwatch.GetTimestamp();
			__state = new TimingState
			{
				StartTimestamp = timestamp
			};
			EnsureMainThreadId();
			if (allocationTrackingEnabled)
			{
				try
				{
					CaptureAllocationState(ref __state, GC.GetAllocatedBytesForCurrentThread());
				}
				catch
				{
					__state.TracksAllocation = false;
				}
			}
			try
			{
				FrameTimings instance = FrameTimings.Instance;
				instance.RecordUpdateStart(timestamp);
				instance.RecordGen2CollectionCountWindowStart();
			}
			catch
			{
			}
		}

		public static void Finalizer_GameUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GameUpdate, ref __state);
		}

		public static void Postfix_GameLateUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GameLateUpdate, ref __state);
			try
			{
				FrameTimings.Instance.RecordLateUpdateEnd();
			}
			catch
			{
			}
		}

		public static void Postfix_Sim200ms(ref TimingState __state)
		{
			CompleteTiming(TimingKey.Sim200ms, ref __state);
		}

		public static void Postfix_Conduit(ConduitFlow __instance, ref TimingState __state)
		{
			try
			{
				Game instance = Game.Instance;
				if (!((UnityEngine.Object)(object)instance == (UnityEngine.Object)null))
				{
					if (__instance == instance.gasConduitFlow)
					{
						CompleteTiming(TimingKey.GasConduit, ref __state);
					}
					else if (__instance == instance.liquidConduitFlow)
					{
						CompleteTiming(TimingKey.LiquidConduit, ref __state);
					}
				}
			}
			catch
			{
			}
		}

		public static void Postfix_SolidConduit(ref TimingState __state)
		{
			CompleteTiming(TimingKey.SolidConduit, ref __state);
		}

		public static void Postfix_CircuitFirst(ref TimingState __state)
		{
			CompleteTiming(TimingKey.CircuitFirst, ref __state);
		}

		public static void Postfix_CircuitLast(ref TimingState __state)
		{
			CompleteTiming(TimingKey.CircuitLast, ref __state);
		}

		public static void Postfix_EnergySim(ref TimingState __state)
		{
			CompleteTiming(TimingKey.EnergySim, ref __state);
		}

		public static void Postfix_PathProbe(ref TimingState __state)
		{
			CompleteTiming(TimingKey.PathProbe, ref __state);
		}

		public static void Postfix_PathProbe_Async(ref TimingState __state)
		{
			CompleteTiming(TimingKey.PathProbe_Async, ref __state);
		}

		public static void Postfix_BrainAdvance(ref TimingState __state)
		{
			CompleteTiming(TimingKey.BrainAdvance, ref __state);
		}

		public static void Postfix_FindNextChore(ref TimingState __state)
		{
			CompleteTiming(TimingKey.FindNextChore, ref __state);
		}

		public static void Postfix_FetchUpdatePickups(ref TimingState __state)
		{
			CompleteTiming(TimingKey.FetchUpdatePickups, ref __state);
		}

		public static void Postfix_SensorUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.SensorUpdate, ref __state);
		}

		public static void Postfix_NavGridUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.NavGridUpdate, ref __state);
		}

		public static void Postfix_GroupProberRebuild(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GroupProberRebuild, ref __state);
		}

		public static void Postfix_RoomProber(ref TimingState __state)
		{
			CompleteTiming(TimingKey.RoomProber, ref __state);
		}

		public static void Postfix_DecorRecalc(ref TimingState __state)
		{
			CompleteTiming(TimingKey.DecorRecalc, ref __state);
		}

		public static void Postfix_GameScheduler(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GameScheduler, ref __state);
		}

		public static void Postfix_SMRender(ref TimingState __state)
		{
			CompleteTiming(TimingKey.SMRender, ref __state);
		}

		public static void Postfix_SMRenderEveryTick(ref TimingState __state)
		{
			CompleteTiming(TimingKey.SMRenderEveryTick, ref __state);
		}

		public static void Postfix_OverlayRefresh(ref TimingState __state)
		{
			CompleteTiming(TimingKey.OverlayRefresh, ref __state);
		}

		public static void Postfix_GlobalLateUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GlobalLateUpdate, ref __state);
		}

		public static void Postfix_AnimBatchUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.AnimBatchUpdate, ref __state);
		}

		public static void Postfix_WorldLateUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.WorldLateUpdate, ref __state);
		}

		public static void Postfix_PropertyTexUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.PropertyTexUpdate, ref __state);
		}

		public static void Postfix_KCompSpawnUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.KCompSpawnUpdate, ref __state);
		}

		public static void Postfix_GlobalUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GlobalUpdate, ref __state);
		}

		public static void Postfix_OnDemandUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.OnDemandUpdate, ref __state);
		}

		public static void Postfix_GridVisAreaUpdate(ref TimingState __state)
		{
			CompleteTiming(TimingKey.GridVisAreaUpdate, ref __state);
		}
	}
}
