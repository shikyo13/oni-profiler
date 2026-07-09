using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using OniProfiler.Config;
using PeterHan.PLib.Options;

namespace OniProfiler.Timing
{
	public static class TimingPatchManager
	{
		public struct ProbeSettings
		{
			public bool EnableBulkUpdateAttribution;

			public bool EnableCoroutineAttribution;

			public bool EnablePerSystemAllocationTracking;

			public bool DumpPlayerLoopOnOpen;

			public static ProbeSettings FromOptions(OniProfilerOptions opts)
			{
				opts = opts ?? new OniProfilerOptions();
				return new ProbeSettings
				{
					EnableBulkUpdateAttribution = opts.EnableBulkUpdateAttribution,
					EnableCoroutineAttribution = opts.EnableCoroutineAttribution,
					EnablePerSystemAllocationTracking = opts.EnablePerSystemAllocationTracking,
					DumpPlayerLoopOnOpen = opts.DumpPlayerLoopOnOpen
				};
			}

			public bool Equals(ProbeSettings other)
			{
				if (EnableBulkUpdateAttribution == other.EnableBulkUpdateAttribution && EnableCoroutineAttribution == other.EnableCoroutineAttribution && EnablePerSystemAllocationTracking == other.EnablePerSystemAllocationTracking)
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
				currentProbeSettings = settings;
				probeSettingsLoaded = true;
				SystemPatches.Configure(settings.EnablePerSystemAllocationTracking);
				TryPatchGameUpdate();
				TryPatch(typeof(Game), "LateUpdate", TimingKey.GameLateUpdate);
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
				TryPatchByName("FetchManager+FetchablesByPrefabId", "UpdatePickups", TimingKey.FetchUpdatePickups);
				TryPatch(typeof(Sensors), "UpdateSensors", TimingKey.SensorUpdate);
				TryPatchByName("NavTable", "Update", TimingKey.NavGridUpdate);
				TryPatchByName("GameNavGrids", "Update", TimingKey.NavGridUpdate);
				TryPatch(typeof(MinionGroupProber), "Rebuild", TimingKey.GroupProberRebuild);
				TryPatchByName("Pathfinding", "Update", TimingKey.PathfindingUpdate);
				TryPatch(typeof(RoomProber), "Sim1000ms", TimingKey.RoomProber);
				TryPatchByName("DecorProvider", "Sim1000ms", TimingKey.DecorRecalc);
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
			if (currentProbeSettings.Equals(settings))
			{
				return false;
			}
			currentProbeSettings = settings;
			probeSettingsLoaded = true;
			if (!isPatched)
			{
				return true;
			}
			RemovePatches();
			PlayerLoopTimings.SetFrameEndCallback(frameEndCallback);
			ApplyPatches(settings);
			return true;
		}

		public static void RemovePatches()
		{
			if (isPatched && harmony != null)
			{
				PlayerLoopTimings.Remove();
				harmony.UnpatchAll("OniProfiler.Timing");
				patchedMethods.Clear();
				BulkUpdateTimings.Disable();
				CoroutineTimings.Disable();
				SystemPatches.Configure(enableAllocationTracking: false);
				isPatched = false;
			}
		}

		public static IReadOnlyList<MethodInfo> GetPatchedMethods()
		{
			return patchedMethods;
		}

		private static void EnsureProbeSettingsLoaded()
		{
			if (!probeSettingsLoaded)
			{
				currentProbeSettings = ProbeSettings.FromOptions(POptions.ReadSettings<OniProfilerOptions>() ?? new OniProfilerOptions());
				probeSettingsLoaded = true;
			}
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
			MethodInfo postfix = SystemPatches.GetPostfix(key);
			if (prefix == null || postfix == null)
			{
				return;
			}
			try
			{
				harmony.Patch((MethodBase)method, new HarmonyMethod(prefix)
				{
					priority = 800
				}, new HarmonyMethod(postfix)
				{
					priority = 0
				}, (HarmonyMethod)null, (HarmonyMethod)null);
				patchedMethods.Add(method);
				Debug.Log((object)$"[OniProfiler] Patched {method.DeclaringType?.Name}.{method.Name} → {key}");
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
			if (!(type == null))
			{
				MethodInfo methodInfo = AccessTools.Method(type, methodName, argTypes, (Type[])null);
				if (!(methodInfo == null))
				{
					PatchMethod(methodInfo, key);
				}
			}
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
				Debug.Log((object)"[OniProfiler] FastTrack detected — applying async timing patches");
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
			MethodInfo conduitPostfix = SystemPatches.GetConduitPostfix();
			if (prefix == null || conduitPostfix == null)
			{
				return;
			}
			try
			{
				harmony.Patch((MethodBase)methodInfo, new HarmonyMethod(prefix)
				{
					priority = 800
				}, new HarmonyMethod(conduitPostfix)
				{
					priority = 0
				}, (HarmonyMethod)null, (HarmonyMethod)null);
				patchedMethods.Add(methodInfo);
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to patch ConduitFlow.Sim200ms: " + ex.Message));
			}
		}
	}
}
