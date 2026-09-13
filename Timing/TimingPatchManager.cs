using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OniProfiler.Config;
using OniProfiler.Memory;
using PeterHan.PLib.Options;

namespace OniProfiler.Timing
{
	public static class TimingPatchManager
	{
		public struct ProbeSettings
		{
			public bool EnableSystemDetail;

			public bool EnableBulkUpdateAttribution;

			public bool EnableCoroutineAttribution;

			public bool EnablePerSystemAllocationTracking;

			public bool DumpPlayerLoopOnOpen;

			public static ProbeSettings FromOptions(OniProfilerOptions opts)
			{
				opts = opts ?? new OniProfilerOptions();
				return new ProbeSettings
				{
					EnableSystemDetail = opts.EnableSystemDetail,
					EnableBulkUpdateAttribution = opts.EnableBulkUpdateAttribution,
					EnableCoroutineAttribution = opts.EnableCoroutineAttribution,
					EnablePerSystemAllocationTracking = opts.EnablePerSystemAllocationTracking,
					DumpPlayerLoopOnOpen = opts.DumpPlayerLoopOnOpen
				};
			}

			public bool Equals(ProbeSettings other)
			{
				if (EnableSystemDetail == other.EnableSystemDetail && EnableBulkUpdateAttribution == other.EnableBulkUpdateAttribution && EnableCoroutineAttribution == other.EnableCoroutineAttribution && EnablePerSystemAllocationTracking == other.EnablePerSystemAllocationTracking)
				{
					return DumpPlayerLoopOnOpen == other.DumpPlayerLoopOnOpen;
				}
				return false;
			}
		}

		private static Harmony harmony;

		private static bool isPatched;

		private static bool probeSettingsLoaded;

		private static ProbeSettings currentProbeSettings;

		private static readonly List<MethodInfo> patchedMethods = new List<MethodInfo>();

		private static readonly Dictionary<MethodInfo, TimingKey> patchedMethodKeys = new Dictionary<MethodInfo, TimingKey>();

		private static readonly bool[] patchedTimingKeys = new bool[(int)TimingKey.COUNT];

		private static bool systemDetailPatchesApplied;

		public static bool FastTrackDetected { get; private set; }

		public static ProbeSettings CurrentProbeSettings
		{
			get
			{
				EnsureProbeSettingsLoaded();
				return currentProbeSettings;
			}
		}

		public static bool IsPatched => isPatched;

		public static int PatchedMethodCount => patchedMethods.Count;

		public static int SystemDetailPatchedMethodCount => Math.Max(0, patchedMethods.Count
			- (IsHarmonyPatchInstalled(TimingKey.GameUpdate) ? 1 : 0)
			- (IsHarmonyPatchInstalled(TimingKey.GameLateUpdate) ? 1 : 0));

		public static void ApplyPatches()
		{
			ApplyPatches(CurrentProbeSettings);
		}

		private static void ApplyPatches(ProbeSettings settings)
		{
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			if (!isPatched)
			{
				harmony = (Harmony)(((object)harmony) ?? ((object)new Harmony("OniProfiler.Timing")));
				patchedMethods.Clear();
				patchedMethodKeys.Clear();
				Array.Clear(patchedTimingKeys, 0, patchedTimingKeys.Length);
				settings = Normalize(settings);
				currentProbeSettings = settings;
				probeSettingsLoaded = true;
				SystemPatches.Configure(settings.EnablePerSystemAllocationTracking);
				TryPatchGameUpdate();
				TryPatch(typeof(Game), "LateUpdate", TimingKey.GameLateUpdate);
				if (settings.EnableSystemDetail)
				{
					ApplySystemDetailPatches();
				}
				if (settings.EnableBulkUpdateAttribution)
				{
					BulkUpdateTimings.DiscoverAndPatch(harmony);
				}
				else
				{
					BulkUpdateTimings.Disable();
				}
				if (settings.EnableCoroutineAttribution)
				{
					CoroutineTimings.Patch(harmony);
				}
				else
				{
					CoroutineTimings.Disable();
				}
				PlayerLoopTimings.Inject(settings.DumpPlayerLoopOnOpen);
				isPatched = true;
			}
		}

		public static bool SetProbeSettings(ProbeSettings settings, System.Action frameEndCallback)
		{
			EnsureProbeSettingsLoaded();
			settings = Normalize(settings);
			if (currentProbeSettings.Equals(settings))
			{
				return false;
			}
			ProbeSettings previous = currentProbeSettings;
			currentProbeSettings = settings;
			probeSettingsLoaded = true;
			if (!isPatched)
			{
				return true;
			}
			PlayerLoopTimings.SetFrameEndCallback(frameEndCallback);
			SystemPatches.Configure(settings.EnablePerSystemAllocationTracking);
			if (previous.EnableSystemDetail != settings.EnableSystemDetail)
			{
				if (settings.EnableSystemDetail)
				{
					ApplySystemDetailPatches();
				}
				else
				{
					RemoveSystemDetailPatches();
				}
			}
			if (previous.EnableBulkUpdateAttribution != settings.EnableBulkUpdateAttribution)
			{
				if (settings.EnableBulkUpdateAttribution)
				{
					BulkUpdateTimings.DiscoverAndPatch(harmony);
				}
				else
				{
					BulkUpdateTimings.Unpatch(harmony);
				}
			}
			if (previous.EnableCoroutineAttribution != settings.EnableCoroutineAttribution)
			{
				if (settings.EnableCoroutineAttribution)
				{
					CoroutineTimings.Patch(harmony);
				}
				else
				{
					CoroutineTimings.Unpatch(harmony);
				}
			}
			if (!previous.DumpPlayerLoopOnOpen && settings.DumpPlayerLoopOnOpen)
			{
				PlayerLoopTimings.DumpCurrentPlayerLoop();
			}
			return true;
		}

		public static void RemovePatches()
		{
			if (isPatched && harmony != null)
			{
				PlayerLoopTimings.Remove();
				harmony.UnpatchAll("OniProfiler.Timing");
				patchedMethods.Clear();
				patchedMethodKeys.Clear();
				Array.Clear(patchedTimingKeys, 0, patchedTimingKeys.Length);
				BulkUpdateTimings.Disable();
				CoroutineTimings.Disable();
				SystemPatches.Configure(enableAllocationTracking: false);
				systemDetailPatchesApplied = false;
				isPatched = false;
			}
		}

		public static IReadOnlyList<MethodInfo> GetPatchedMethods()
		{
			return patchedMethods;
		}

		public static bool TryGetTimingKey(MethodInfo method, out TimingKey key)
		{
			key = default(TimingKey);
			return method != null && patchedMethodKeys.TryGetValue(method, out key);
		}

		public static bool IsTimingKeyPatched(TimingKey key)
		{
			return IsTimingKeyAvailable(key);
		}

		public static bool IsHarmonyPatchInstalled(TimingKey key)
		{
			int index = (int)key;
			return index >= 0 && index < patchedTimingKeys.Length && patchedTimingKeys[index];
		}

		public static bool IsTimingKeyInstalled(TimingKey key)
		{
			return key == TimingKey.OniProfilerSelf || IsHarmonyPatchInstalled(key);
		}

		public static bool IsTimingKeyAvailable(TimingKey key)
		{
			return IsTimingKeySupported(key) && IsTimingKeyInstalled(key);
		}

		public static bool IsTimingKeySupported(TimingKey key)
		{
			int index = (int)key;
			return index >= 0 && index < patchedTimingKeys.Length && key != TimingKey.PathfindingUpdate;
		}

		public static string GetTimingKeyUnavailableReason(TimingKey key)
		{
			if (!IsTimingKeySupported(key))
			{
				return key == TimingKey.PathfindingUpdate ? "No verified ONI method target" : "Unknown timing key";
			}
			if (IsTimingKeyInstalled(key))
			{
				return null;
			}
			if (key != TimingKey.GameUpdate && key != TimingKey.GameLateUpdate && key != TimingKey.OniProfilerSelf && !CurrentProbeSettings.EnableSystemDetail)
			{
				return "System detail probe disabled";
			}
			return "Patch target unavailable";
		}

		public static bool IsAllocationKeySupported(TimingKey key)
		{
			return key != TimingKey.OniProfilerSelf && FrameTimings.IsMainThreadAdditive(key) && IsTimingKeyAvailable(key);
		}

		private static void EnsureProbeSettingsLoaded()
		{
			if (!probeSettingsLoaded)
			{
				currentProbeSettings = Normalize(ProbeSettings.FromOptions(POptions.ReadSettings<OniProfilerOptions>() ?? new OniProfilerOptions()));
				probeSettingsLoaded = true;
			}
		}

		private static ProbeSettings Normalize(ProbeSettings settings)
		{
			if (!GCMonitor.ThreadAllocationCounterSupported)
			{
				settings.EnablePerSystemAllocationTracking = false;
			}
			return settings;
		}

		private static void ApplySystemDetailPatches()
		{
			if (systemDetailPatchesApplied)
			{
				return;
			}
			TryPatch(typeof(Game), "UnsafeSim200ms", TimingKey.Sim200ms);
			TryPatchConduit(TimingKey.GasConduit, isGas: true);
			TryPatchConduit(TimingKey.LiquidConduit, isGas: false);
			TryPatch(typeof(SolidConduitFlow), "Sim200ms", TimingKey.SolidConduit);
			TryPatch(typeof(CircuitManager), "Sim200msFirst", TimingKey.CircuitFirst);
			TryPatch(typeof(CircuitManager), "Sim200msLast", TimingKey.CircuitLast);
			TryPatch(typeof(EnergySim), "EnergySim200ms", TimingKey.EnergySim);
			TryPatchPathProber();
			TryPatch(typeof(StateMachineUpdater), "AdvanceOneSimSubTick", TimingKey.BrainAdvance);
			TryPatch(typeof(ChoreConsumer), "FindNextChore", TimingKey.FindNextChore);
			TryPatchByName("FetchManager+FetchablesByPrefabId", "UpdatePickups", new Type[2] { typeof(Navigator), typeof(int) }, TimingKey.FetchUpdatePickups);
			TryPatch(typeof(Sensors), "UpdateSensors", TimingKey.SensorUpdate);
			TryPatchByName("Pathfinding", "UpdateNavGrids", new Type[1] { typeof(bool) }, TimingKey.NavGridUpdate);
			TryPatch(typeof(RoomProber), "Sim1000ms", TimingKey.RoomProber);
			TryPatchByName("DecorProvider", "Refresh", TimingKey.DecorRecalc);
			TryPatch(typeof(GameScheduler), "Update", TimingKey.GameScheduler);
			TryPatch(typeof(StateMachineUpdater), "Render", TimingKey.SMRender);
			TryPatch(typeof(StateMachineUpdater), "RenderEveryTick", TimingKey.SMRenderEveryTick);
			TryPatchByName("OverlayScreen", "LateUpdate", TimingKey.OverlayRefresh);
			TryPatchByName("Global", "LateUpdate", TimingKey.GlobalLateUpdate);
			TryPatchByName("KBatchedAnimUpdater", "LateUpdate", TimingKey.AnimBatchUpdate);
			TryPatch(typeof(World), "LateUpdate", TimingKey.WorldLateUpdate);
			TryPatchByName("PropertyTextures", "LateUpdate", TimingKey.PropertyTexUpdate);
			TryPatchByName("KComponentSpawn", "Update", TimingKey.KCompSpawnUpdate);
			TryPatchByName("Global", "Update", TimingKey.GlobalUpdate);
			TryPatchByName("OnDemandUpdater", "Update", TimingKey.OnDemandUpdate);
			TryPatchByName("GridVisibleArea", "Update", TimingKey.GridVisAreaUpdate);
			ApplyAsyncPatches();
			systemDetailPatchesApplied = true;
		}

		private static void RemoveSystemDetailPatches()
		{
			if (!systemDetailPatchesApplied || harmony == null)
			{
				return;
			}
			for (int i = patchedMethods.Count - 1; i >= 0; i--)
			{
				MethodInfo method = patchedMethods[i];
				if (!patchedMethodKeys.TryGetValue(method, out TimingKey key) || key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate)
				{
					continue;
				}
				harmony.Unpatch((MethodBase)method, HarmonyPatchType.All, "OniProfiler.Timing");
				patchedMethods.RemoveAt(i);
				patchedMethodKeys.Remove(method);
			}
			Array.Clear(patchedTimingKeys, 0, patchedTimingKeys.Length);
			foreach (KeyValuePair<MethodInfo, TimingKey> patch in patchedMethodKeys)
			{
				patchedTimingKeys[(int)patch.Value] = true;
			}
			systemDetailPatchesApplied = false;
			Debug.Log((object)"[OniProfiler] Detailed system timing patches removed");
		}

		private static void PatchMethod(MethodInfo method, TimingKey key)
		{
			//IL_0029: Unknown result type (might be due to invalid IL or missing references)
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			//IL_003a: Unknown result type (might be due to invalid IL or missing references)
			//IL_003f: Unknown result type (might be due to invalid IL or missing references)
			//IL_004d: Expected O, but got Unknown
			//IL_004d: Expected O, but got Unknown
			MethodInfo prefix = SystemPatches.GetPrefix(key);
			MethodInfo finalizer = SystemPatches.GetFinalizer(key);
			if (prefix == null || finalizer == null)
			{
				Debug.LogWarning((object)$"[OniProfiler] Timing endpoint missing for {key}; skipped {method.DeclaringType?.Name}.{method.Name}");
				return;
			}
			try
			{
				harmony.Patch((MethodBase)method, new HarmonyMethod(prefix)
				{
					priority = 800
				}, (HarmonyMethod)null, (HarmonyMethod)null, new HarmonyMethod(finalizer)
				{
					priority = 0
				});
				patchedMethods.Add(method);
				patchedMethodKeys[method] = key;
				patchedTimingKeys[(int)key] = true;
				Debug.Log((object)$"[OniProfiler] Patched {method.DeclaringType?.Name}.{method.Name} -> {key}");
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to patch " + method.DeclaringType?.Name + "." + method.Name + ": " + ex.Message));
			}
		}

		private static void TryPatch(Type type, string methodName, TimingKey key)
		{
			if (!(type == null))
			{
				MethodInfo methodInfo = AccessTools.Method(type, methodName, (Type[])null, (Type[])null);
				if (methodInfo == null)
				{
					Debug.LogWarning((object)("[OniProfiler] Method not found: " + type.Name + "." + methodName));
				}
				else
				{
					PatchMethod(methodInfo, key);
				}
			}
		}

		private static void TryPatchByName(string typeName, string methodName, TimingKey key)
		{
			Type type = AccessTools.TypeByName(typeName);
			if (type == null)
			{
				Debug.LogWarning((object)("[OniProfiler] Type not found: " + typeName));
			}
			else
			{
				TryPatch(type, methodName, key);
			}
		}

		private static void TryPatchByName(string typeName, string methodName, Type[] argTypes, TimingKey key)
		{
			Type type = AccessTools.TypeByName(typeName);
			if (type == null)
			{
				Debug.LogWarning((object)("[OniProfiler] Type not found: " + typeName));
				return;
			}

			MethodInfo methodInfo = AccessTools.Method(type, methodName, argTypes, (Type[])null);
			if (methodInfo == null)
			{
				Debug.LogWarning((object)("[OniProfiler] Method not found: " + typeName + "." + methodName));
				return;
			}
			PatchMethod(methodInfo, key);
		}

		private static void TryPatchGameUpdate()
		{
			//IL_006a: Unknown result type (might be due to invalid IL or missing references)
			//IL_006f: Unknown result type (might be due to invalid IL or missing references)
			//IL_007d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0087: Expected O, but got Unknown
			//IL_0087: Expected O, but got Unknown
			MethodInfo methodInfo = AccessTools.Method(typeof(Game), "Update", (Type[])null, (Type[])null);
			if (methodInfo == null)
			{
				return;
			}
			MethodInfo methodInfo2 = AccessTools.Method(typeof(SystemPatches), "TimingPrefix_GameUpdate", (Type[])null, (Type[])null);
			MethodInfo methodInfo3 = AccessTools.Method(typeof(SystemPatches), "Finalizer_GameUpdate", (Type[])null, (Type[])null);
			if (methodInfo2 == null || methodInfo3 == null)
			{
				return;
			}
			try
			{
				harmony.Patch((MethodBase)methodInfo, new HarmonyMethod(methodInfo2)
				{
					priority = 800
				}, (HarmonyMethod)null, (HarmonyMethod)null, new HarmonyMethod(methodInfo3));
				patchedMethods.Add(methodInfo);
				patchedMethodKeys[methodInfo] = TimingKey.GameUpdate;
				patchedTimingKeys[(int)TimingKey.GameUpdate] = true;
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to patch Game.Update: " + ex.Message));
			}
			try
			{
				Patches patchInfo = Harmony.GetPatchInfo((MethodBase)methodInfo);
				if (patchInfo == null)
				{
					return;
				}
				Debug.Log((object)"[OniProfiler] Game.Update patches:");
				foreach (Patch prefix in patchInfo.Prefixes)
				{
					Debug.Log((object)$"  Prefix: {prefix.owner} priority={prefix.priority} method={prefix.PatchMethod.Name}");
				}
				foreach (Patch postfix in patchInfo.Postfixes)
				{
					Debug.Log((object)$"  Postfix: {postfix.owner} priority={postfix.priority} method={postfix.PatchMethod.Name}");
				}
				foreach (Patch finalizer in patchInfo.Finalizers)
				{
					Debug.Log((object)$"  Finalizer: {finalizer.owner} priority={finalizer.priority} method={finalizer.PatchMethod.Name}");
				}
			}
			catch
			{
			}
		}

		private static void TryPatchPathProber()
		{
			Type type = AccessTools.TypeByName("PathProber");
			if (!(type == null))
			{
				MethodInfo methodInfo = AccessTools.Method(type, "Run", new Type[2]
				{
					typeof(Navigator),
					typeof(List<int>)
				}, (Type[])null);
				if (methodInfo == null)
				{
					methodInfo = AccessTools.Method(type, "UpdateProbe", (Type[])null, (Type[])null);
				}
				if (!(methodInfo == null))
				{
					PatchMethod(methodInfo, TimingKey.PathProbe);
				}
			}
		}

		private static void ApplyAsyncPatches()
		{
			FastTrackDetected = AccessTools.TypeByName("PeterHan.FastTrack.FastTrackMod") != null;
			if (FastTrackDetected)
			{
				Debug.Log((object)"[OniProfiler] FastTrack detected - applying async timing patches");
				TryPatchByName("AsyncPathProber+WorkOrder", "Execute", TimingKey.PathProbe_Async);
				TryPatchByName("PeterHan.FastTrack.SensorPatches.FastGroupProber", "Update", TimingKey.GroupProberRebuild);
			}
		}

		private static void TryPatchConduit(TimingKey key, bool isGas)
		{
			//IL_004d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0052: Unknown result type (might be due to invalid IL or missing references)
			//IL_005e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0063: Unknown result type (might be due to invalid IL or missing references)
			//IL_0071: Expected O, but got Unknown
			//IL_0071: Expected O, but got Unknown
			MethodInfo methodInfo = AccessTools.Method(typeof(ConduitFlow), "Sim200ms", (Type[])null, (Type[])null);
			if (methodInfo == null || key != TimingKey.GasConduit)
			{
				return;
			}
			MethodInfo prefix = SystemPatches.GetPrefix(TimingKey.GasConduit);
			MethodInfo conduitFinalizer = SystemPatches.GetConduitFinalizer();
			if (prefix == null || conduitFinalizer == null)
			{
				return;
			}
			try
			{
				harmony.Patch((MethodBase)methodInfo, new HarmonyMethod(prefix)
				{
					priority = 800
				}, (HarmonyMethod)null, (HarmonyMethod)null, new HarmonyMethod(conduitFinalizer)
				{
					priority = 0
				});
				patchedMethods.Add(methodInfo);
				patchedMethodKeys[methodInfo] = TimingKey.GasConduit;
				patchedTimingKeys[(int)TimingKey.GasConduit] = true;
				patchedTimingKeys[(int)TimingKey.LiquidConduit] = true;
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to patch ConduitFlow.Sim200ms: " + ex.Message));
			}
		}
	}
}
