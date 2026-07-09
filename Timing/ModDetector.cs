using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace OniProfiler.Timing
{
	public static class ModDetector
	{
		private static readonly Dictionary<TimingKey, List<string>> modLabels = new Dictionary<TimingKey, List<string>>();

		private static readonly StringBuilder sb = new StringBuilder(512);

		private static readonly bool[] spikeAttributionUsed = new bool[33];

		public static void Scan()
		{
			modLabels.Clear();
			string ourId = "OniProfiler.Timing";
			IReadOnlyList<MethodInfo> patchedMethods = TimingPatchManager.GetPatchedMethods();
			for (int i = 0; i < patchedMethods.Count; i++)
			{
				MethodInfo methodInfo = patchedMethods[i];
				Patches patchInfo = Harmony.GetPatchInfo((MethodBase)methodInfo);
				if (patchInfo == null)
				{
					continue;
				}
				HashSet<string> hashSet = new HashSet<string>();
				CollectOtherMods(patchInfo.Prefixes, ourId, hashSet);
				CollectOtherMods(patchInfo.Postfixes, ourId, hashSet);
				CollectOtherMods(patchInfo.Transpilers, ourId, hashSet);
				if (hashSet.Count > 0)
				{
					TimingKey? timingKey = FindKeyForMethod(methodInfo);
					if (timingKey.HasValue)
					{
						modLabels[timingKey.Value] = hashSet.ToList();
					}
				}
			}
		}

		public static string GetModLabel(TimingKey key)
		{
			TimingKey key2 = ((key == TimingKey.LiquidConduit) ? TimingKey.GasConduit : key);
			if (modLabels.TryGetValue(key2, out var value) && value.Count > 0)
			{
				return string.Join(", ", value);
			}
			return null;
		}

		public static bool HasModPatches(TimingKey key)
		{
			return modLabels.ContainsKey(key);
		}

		public static string GetAllModLabels()
		{
			sb.Clear();
			for (int i = 0; i < 33; i++)
			{
				TimingKey key = (TimingKey)i;
				string modLabel = GetModLabel(key);
				if (modLabel != null)
				{
					if (sb.Length > 0)
					{
						sb.AppendLine();
					}
					sb.Append(FrameTimings.GetDisplayName(key)).Append(": ").Append(Sanitize(modLabel));
				}
			}
			if (sb.Length <= 0)
			{
				return "(none detected on timed systems)";
			}
			return sb.ToString();
		}

		public static string GetSpikeAttribution(SpikeEvent spike)
		{
			sb.Clear();
			for (int i = 0; i < spikeAttributionUsed.Length; i++)
			{
				spikeAttributionUsed[i] = false;
			}
			for (int j = 0; j < 5; j++)
			{
				int num = -1;
				double num2 = 0.0;
				for (int k = 0; k < 33; k++)
				{
					TimingKey key = (TimingKey)k;
					if (!spikeAttributionUsed[k] && !IsWrapper(key) && spike.SystemMs != null && !(spike.SystemMs[k] < 0.01) && GetModLabel(key) != null && spike.SystemMs[k] > num2)
					{
						num2 = spike.SystemMs[k];
						num = k;
					}
				}
				if (num < 0)
				{
					break;
				}
				spikeAttributionUsed[num] = true;
				TimingKey key2 = (TimingKey)num;
				string modLabel = GetModLabel(key2);
				if (sb.Length > 0)
				{
					sb.Append('|');
				}
				sb.Append(FrameTimings.GetDisplayName(key2)).Append('=').Append(Sanitize(modLabel));
			}
			return sb.ToString();
		}

		private static void CollectOtherMods(IEnumerable<Patch> patches, string ourId, HashSet<string> result)
		{
			if (patches == null)
			{
				return;
			}
			foreach (Patch patch in patches)
			{
				if (!(patch.owner == ourId))
				{
					string friendlyName = GetFriendlyName(patch);
					result.Add(friendlyName);
				}
			}
		}

		private static string GetFriendlyName(Patch patch)
		{
			string owner = patch.owner;
			if (string.IsNullOrEmpty(owner))
			{
				return (patch.PatchMethod?.DeclaringType?.Assembly)?.GetName()?.Name ?? "Unknown";
			}
			int num = owner.LastIndexOf('.');
			if (num < 0)
			{
				return owner;
			}
			return owner.Substring(num + 1);
		}

		private static TimingKey? FindKeyForMethod(MethodInfo method)
		{
			Type declaringType = method.DeclaringType;
			string name = method.Name;
			if (declaringType == typeof(Game) && name == "Update")
			{
				return TimingKey.GameUpdate;
			}
			if (declaringType == typeof(Game) && name == "LateUpdate")
			{
				return TimingKey.GameLateUpdate;
			}
			if (declaringType == typeof(Game) && name == "UnsafeSim200ms")
			{
				return TimingKey.Sim200ms;
			}
			if (declaringType == typeof(ConduitFlow) && name == "Sim200ms")
			{
				return TimingKey.GasConduit;
			}
			if (declaringType == typeof(SolidConduitFlow) && name == "Sim200ms")
			{
				return TimingKey.SolidConduit;
			}
			if (declaringType == typeof(CircuitManager) && name == "Sim200msFirst")
			{
				return TimingKey.CircuitFirst;
			}
			if (declaringType == typeof(CircuitManager) && name == "Sim200msLast")
			{
				return TimingKey.CircuitLast;
			}
			if (declaringType == typeof(EnergySim) && name == "EnergySim200ms")
			{
				return TimingKey.EnergySim;
			}
			if (declaringType == typeof(StateMachineUpdater) && name == "AdvanceOneSimSubTick")
			{
				return TimingKey.BrainAdvance;
			}
			if (declaringType == typeof(ChoreConsumer) && name == "FindNextChore")
			{
				return TimingKey.FindNextChore;
			}
			if (declaringType?.Name == "FetchablesByPrefabId" && name == "UpdatePickups")
			{
				return TimingKey.FetchUpdatePickups;
			}
			if (declaringType == typeof(Sensors) && name == "UpdateSensors")
			{
				return TimingKey.SensorUpdate;
			}
			if (declaringType == typeof(RoomProber) && name == "Sim1000ms")
			{
				return TimingKey.RoomProber;
			}
			if (declaringType == typeof(GameScheduler) && name == "Update")
			{
				return TimingKey.GameScheduler;
			}
			if (declaringType == typeof(StateMachineUpdater) && name == "Render")
			{
				return TimingKey.SMRender;
			}
			if (declaringType == typeof(StateMachineUpdater) && name == "RenderEveryTick")
			{
				return TimingKey.SMRenderEveryTick;
			}
			if (declaringType?.Name == "PathProber" && name == "UpdateProbe")
			{
				return TimingKey.PathProbe;
			}
			if (declaringType?.Name == "PathProber" && name == "Run")
			{
				return TimingKey.PathProbe;
			}
			if (declaringType?.Name == "WorkOrder" && name == "Execute")
			{
				return TimingKey.PathProbe_Async;
			}
			if (declaringType?.Name == "DecorProvider" && name == "Sim1000ms")
			{
				return TimingKey.DecorRecalc;
			}
			if (declaringType?.Name == "OverlayScreen" && name == "LateUpdate")
			{
				return TimingKey.OverlayRefresh;
			}
			return null;
		}

		private static bool IsWrapper(TimingKey key)
		{
			if (key != TimingKey.GameUpdate && key != TimingKey.GameLateUpdate && key != TimingKey.BrainAdvance && key != TimingKey.SMRender && key != TimingKey.SMRenderEveryTick && key != TimingKey.GlobalLateUpdate)
			{
				return key == TimingKey.KCompSpawnUpdate;
			}
			return true;
		}

		private static string SanitizedLineBreaks(string value)
		{
			return value.Replace("\r", " ").Replace("\n", " ");
		}

		private static string Sanitize(string value)
		{
			return SanitizedLineBreaks(value).Replace(",", ";");
		}
	}
}
