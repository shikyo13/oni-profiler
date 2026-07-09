using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class SystemPatches
	{
		public struct TimingState
		{
			public long StartTimestamp;

			public long StartHeapBytes;

			public bool TracksAllocation;
		}

		private static int mainThreadId;

		private static bool mainThreadIdSet;

		private static bool allocationTrackingEnabled;

		[ThreadStatic]
		private static long gameUpdateHeapAtStart;

		public static MethodInfo GetPrefix(TimingKey key)
		{
			return AccessTools.Method(typeof(SystemPatches), "TimingPrefix", (Type[])null, (Type[])null);
		}

		public static MethodInfo GetPostfix(TimingKey key)
		{
			string text = "Postfix_" + key;
			return AccessTools.Method(typeof(SystemPatches), text, (Type[])null, (Type[])null);
		}

		public static MethodInfo GetConduitPostfix()
		{
			return AccessTools.Method(typeof(SystemPatches), "Postfix_Conduit", (Type[])null, (Type[])null);
		}

		public static void Configure(bool enableAllocationTracking)
		{
			allocationTrackingEnabled = enableAllocationTracking;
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

		private static void CaptureAllocationState(ref TimingState state, long heapBytes)
		{
			if (allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				state.StartHeapBytes = heapBytes;
				state.TracksAllocation = true;
			}
		}

		private static void CaptureAllocationState(ref TimingState state)
		{
			if (allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				state.StartHeapBytes = GC.GetTotalMemory(forceFullCollection: false);
				state.TracksAllocation = true;
			}
		}

		private static void StopTiming(TimingKey key, TimingState state)
		{
			FrameTimings.Instance.StopTiming(key, state.StartTimestamp);
		}

		private static void RecordAlloc(TimingKey key, TimingState state)
		{
			if (state.TracksAllocation && allocationTrackingEnabled && Thread.CurrentThread.ManagedThreadId == mainThreadId)
			{
				long num = GC.GetTotalMemory(forceFullCollection: false) - state.StartHeapBytes;
				if (num > 0)
				{
					FrameTimings.Instance.AddAlloc(key, num);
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
				CaptureAllocationState(ref __state);
			}
		}

		public static void TimingPrefix_GameUpdate(out TimingState __state)
		{
			long timestamp = Stopwatch.GetTimestamp();
			__state = new TimingState
			{
				StartTimestamp = timestamp
			};
			SetMainThreadId();
			long totalMemory = GC.GetTotalMemory(forceFullCollection: false);
			CaptureAllocationState(ref __state, totalMemory);
			gameUpdateHeapAtStart = totalMemory;
			FrameTimings instance = FrameTimings.Instance;
			instance.RecordUpdateStart(timestamp);
			instance.RecordGCCheckStart(totalMemory);
		}

		public static void Postfix_GameUpdate(TimingState __state)
		{
			StopTiming(TimingKey.GameUpdate, __state);
			RecordAlloc(TimingKey.GameUpdate, __state);
		}

		public static void Finalizer_GameUpdate(TimingState __state)
		{
			StopTiming(TimingKey.GameUpdate, __state);
			RecordAlloc(TimingKey.GameUpdate, __state);
			if (__state.StartTimestamp > 0)
			{
				long totalMemory = GC.GetTotalMemory(forceFullCollection: false);
				if (gameUpdateHeapAtStart - totalMemory > 52428800)
				{
					FrameTimings.Instance.NotifyGCDuringUpdate();
				}
			}
		}

		public static void Postfix_GameLateUpdate(TimingState __state)
		{
			FrameTimings instance = FrameTimings.Instance;
			StopTiming(TimingKey.GameLateUpdate, __state);
			RecordAlloc(TimingKey.GameLateUpdate, __state);
			instance.RecordGCCheckEnd();
			instance.RecordLateUpdateEnd();
		}

		public static void Postfix_Sim200ms(TimingState __state)
		{
			StopTiming(TimingKey.Sim200ms, __state);
			RecordAlloc(TimingKey.Sim200ms, __state);
		}

		public static void Postfix_Conduit(ConduitFlow __instance, TimingState __state)
		{
			Game instance = Game.Instance;
			if (!((UnityEngine.Object)(object)instance == (UnityEngine.Object)null))
			{
				if (__instance == instance.gasConduitFlow)
				{
					StopTiming(TimingKey.GasConduit, __state);
					RecordAlloc(TimingKey.GasConduit, __state);
				}
				else if (__instance == instance.liquidConduitFlow)
				{
					StopTiming(TimingKey.LiquidConduit, __state);
					RecordAlloc(TimingKey.LiquidConduit, __state);
				}
			}
		}

		public static void Postfix_SolidConduit(TimingState __state)
		{
			StopTiming(TimingKey.SolidConduit, __state);
			RecordAlloc(TimingKey.SolidConduit, __state);
		}

		public static void Postfix_CircuitFirst(TimingState __state)
		{
			StopTiming(TimingKey.CircuitFirst, __state);
			RecordAlloc(TimingKey.CircuitFirst, __state);
		}

		public static void Postfix_CircuitLast(TimingState __state)
		{
			StopTiming(TimingKey.CircuitLast, __state);
			RecordAlloc(TimingKey.CircuitLast, __state);
		}

		public static void Postfix_EnergySim(TimingState __state)
		{
			StopTiming(TimingKey.EnergySim, __state);
			RecordAlloc(TimingKey.EnergySim, __state);
		}

		public static void Postfix_PathProbe(TimingState __state)
		{
			StopTiming(TimingKey.PathProbe, __state);
			RecordAlloc(TimingKey.PathProbe, __state);
		}

		public static void Postfix_PathProbe_Async(TimingState __state)
		{
			StopTiming(TimingKey.PathProbe_Async, __state);
			RecordAlloc(TimingKey.PathProbe_Async, __state);
		}

		public static void Postfix_BrainAdvance(TimingState __state)
		{
			StopTiming(TimingKey.BrainAdvance, __state);
			RecordAlloc(TimingKey.BrainAdvance, __state);
		}

		public static void Postfix_FindNextChore(TimingState __state)
		{
			StopTiming(TimingKey.FindNextChore, __state);
			RecordAlloc(TimingKey.FindNextChore, __state);
		}

		public static void Postfix_FetchUpdatePickups(TimingState __state)
		{
			StopTiming(TimingKey.FetchUpdatePickups, __state);
			RecordAlloc(TimingKey.FetchUpdatePickups, __state);
		}

		public static void Postfix_SensorUpdate(TimingState __state)
		{
			StopTiming(TimingKey.SensorUpdate, __state);
			RecordAlloc(TimingKey.SensorUpdate, __state);
		}

		public static void Postfix_RoomProber(TimingState __state)
		{
			StopTiming(TimingKey.RoomProber, __state);
			RecordAlloc(TimingKey.RoomProber, __state);
		}

		public static void Postfix_DecorRecalc(TimingState __state)
		{
			StopTiming(TimingKey.DecorRecalc, __state);
			RecordAlloc(TimingKey.DecorRecalc, __state);
		}

		public static void Postfix_GameScheduler(TimingState __state)
		{
			StopTiming(TimingKey.GameScheduler, __state);
			RecordAlloc(TimingKey.GameScheduler, __state);
		}

		public static void Postfix_SMRender(TimingState __state)
		{
			StopTiming(TimingKey.SMRender, __state);
			RecordAlloc(TimingKey.SMRender, __state);
		}

		public static void Postfix_SMRenderEveryTick(TimingState __state)
		{
			StopTiming(TimingKey.SMRenderEveryTick, __state);
			RecordAlloc(TimingKey.SMRenderEveryTick, __state);
		}

		public static void Postfix_OverlayRefresh(TimingState __state)
		{
			StopTiming(TimingKey.OverlayRefresh, __state);
			RecordAlloc(TimingKey.OverlayRefresh, __state);
		}

		public static void Postfix_GlobalLateUpdate(TimingState __state)
		{
			StopTiming(TimingKey.GlobalLateUpdate, __state);
			RecordAlloc(TimingKey.GlobalLateUpdate, __state);
		}

		public static void Postfix_AnimBatchUpdate(TimingState __state)
		{
			StopTiming(TimingKey.AnimBatchUpdate, __state);
			RecordAlloc(TimingKey.AnimBatchUpdate, __state);
		}

		public static void Postfix_WorldLateUpdate(TimingState __state)
		{
			StopTiming(TimingKey.WorldLateUpdate, __state);
			RecordAlloc(TimingKey.WorldLateUpdate, __state);
		}

		public static void Postfix_PropertyTexUpdate(TimingState __state)
		{
			StopTiming(TimingKey.PropertyTexUpdate, __state);
			RecordAlloc(TimingKey.PropertyTexUpdate, __state);
		}

		public static void Postfix_KCompSpawnUpdate(TimingState __state)
		{
			StopTiming(TimingKey.KCompSpawnUpdate, __state);
			RecordAlloc(TimingKey.KCompSpawnUpdate, __state);
		}

		public static void Postfix_GlobalUpdate(TimingState __state)
		{
			StopTiming(TimingKey.GlobalUpdate, __state);
			RecordAlloc(TimingKey.GlobalUpdate, __state);
		}

		public static void Postfix_OnDemandUpdate(TimingState __state)
		{
			StopTiming(TimingKey.OnDemandUpdate, __state);
			RecordAlloc(TimingKey.OnDemandUpdate, __state);
		}

		public static void Postfix_GridVisAreaUpdate(TimingState __state)
		{
			StopTiming(TimingKey.GridVisAreaUpdate, __state);
			RecordAlloc(TimingKey.GridVisAreaUpdate, __state);
		}

		public static void Postfix_GasConduit(TimingState __state)
		{
			RecordAlloc(TimingKey.GasConduit, __state);
		}

		public static void Postfix_LiquidConduit(TimingState __state)
		{
			RecordAlloc(TimingKey.LiquidConduit, __state);
		}
	}
}
