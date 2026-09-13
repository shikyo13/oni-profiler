using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;

namespace OniProfiler.Timing
{
	public static class ModDetector
	{
		private const int MaxModLabelLength = 128;

		private static readonly Dictionary<TimingKey, List<string>> modLabels = new Dictionary<TimingKey, List<string>>();

		private static readonly Dictionary<TimingKey, string> modLabelText = new Dictionary<TimingKey, string>();

		private static readonly StringBuilder sb = new StringBuilder(512);

		private static readonly bool[] spikeAttributionUsed = new bool[(int)TimingKey.COUNT];

		private static string allModLabels = "(none detected on timed systems)";

		public static void Scan()
		{
			modLabels.Clear();
			modLabelText.Clear();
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
				CollectOtherMods(patchInfo.Prefixes, hashSet);
				CollectOtherMods(patchInfo.Postfixes, hashSet);
				CollectOtherMods(patchInfo.Transpilers, hashSet);
				CollectOtherMods(patchInfo.Finalizers, hashSet);
				if (hashSet.Count > 0)
				{
					TimingKey? timingKey = TimingPatchManager.TryGetTimingKey(methodInfo, out var mappedKey) ? mappedKey : FindKeyForMethod(methodInfo);
					if (timingKey.HasValue)
					{
						if (!modLabels.TryGetValue(timingKey.Value, out var labels))
						{
							labels = new List<string>();
							modLabels[timingKey.Value] = labels;
						}
						foreach (string label in hashSet)
						{
							if (!labels.Contains(label))
							{
								labels.Add(label);
							}
						}
					}
				}
			}
			foreach (KeyValuePair<TimingKey, List<string>> item in modLabels)
			{
				item.Value.Sort(StringComparer.Ordinal);
				modLabelText[item.Key] = string.Join("; ", item.Value);
			}
			allModLabels = BuildAllModLabels();
		}

		public static string GetModLabel(TimingKey key)
		{
			TimingKey key2 = ((key == TimingKey.LiquidConduit) ? TimingKey.GasConduit : key);
			if (modLabelText.TryGetValue(key2, out var value))
			{
				return value;
			}
			return null;
		}

		public static bool HasModPatches(TimingKey key)
		{
			return GetModLabel(key) != null;
		}

		public static string GetAllModLabels()
		{
			return allModLabels;
		}

		private static string BuildAllModLabels()
		{
			sb.Clear();
			for (int i = 0; i < (int)TimingKey.COUNT; i++)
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
				for (int k = 0; k < (int)TimingKey.COUNT; k++)
				{
					TimingKey key = (TimingKey)k;
					bool available = spike.TimingAvailable == null || (k < spike.TimingAvailable.Length && spike.TimingAvailable[k]);
					if (available && !spikeAttributionUsed[k] && !IsWrapper(key) && spike.SystemMs != null && !(spike.SystemMs[k] < 0.01) && GetModLabel(key) != null && spike.SystemMs[k] > num2)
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

		private static void CollectOtherMods(IEnumerable<Patch> patches, HashSet<string> result)
		{
			if (patches == null)
			{
				return;
			}
			foreach (Patch patch in patches)
			{
				if (!IsProfilerPatchMethod(patch.PatchMethod))
				{
					string friendlyName = GetFriendlyName(patch);
					result.Add(friendlyName);
				}
			}
		}

		private static string GetFriendlyName(Patch patch)
		{
			MethodInfo patchMethod = patch.PatchMethod;
			Type declaringType = patchMethod?.DeclaringType;
			Assembly assembly = declaringType?.Assembly;
			string assemblyName = assembly?.GetName()?.Name ?? "Unknown";
			string owner = string.IsNullOrWhiteSpace(patch.owner) ? assemblyName : patch.owner;
			string typeName = declaringType?.FullName ?? "UnknownType";
			string methodName = patchMethod?.Name ?? "UnknownMethod";
			string friendly = owner + "[" + assemblyName + "/" + typeName + "." + methodName + "]";
			return BuildStableLabel(friendly, GetPatchIdentity(patch), MaxModLabelLength);
		}

		private static bool IsProfilerPatchMethod(MethodInfo patchMethod)
		{
			Type declaringType = patchMethod?.DeclaringType;
			return declaringType == typeof(SystemPatches)
				|| declaringType == typeof(BulkUpdateTimings)
				|| declaringType == typeof(CoroutineTimings);
		}

		private static string GetPatchIdentity(Patch patch)
		{
			MethodInfo method = patch.PatchMethod;
			StringBuilder identity = new StringBuilder(256);
			AppendIdentityPart(identity, patch.owner);
			if (method == null)
			{
				return identity.ToString();
			}

			Assembly assembly = method.DeclaringType?.Assembly;
			AppendIdentityPart(identity, assembly?.FullName);
			AppendIdentityPart(identity, method.DeclaringType?.AssemblyQualifiedName ?? method.DeclaringType?.FullName);
			AppendIdentityPart(identity, method.Name);
			AppendIdentityPart(identity, method.ReturnType?.AssemblyQualifiedName ?? method.ReturnType?.FullName);
			try
			{
				AppendIdentityPart(identity, method.Module.ModuleVersionId.ToString("N"));
				AppendIdentityPart(identity, method.MetadataToken.ToString(CultureInfo.InvariantCulture));
			}
			catch
			{
				AppendIdentityPart(identity, method.ToString());
			}
			ParameterInfo[] parameters = method.GetParameters();
			for (int i = 0; i < parameters.Length; i++)
			{
				AppendIdentityPart(identity, parameters[i].ParameterType.AssemblyQualifiedName ?? parameters[i].ParameterType.FullName);
			}
			return identity.ToString();
		}

		private static void AppendIdentityPart(StringBuilder builder, string value)
		{
			value = value ?? string.Empty;
			builder.Append(value.Length).Append('#').Append(value);
		}

		private static string BuildStableLabel(string friendlyName, string identity, int maxLength)
		{
			string hash = ComputeStableHash(identity);
			int prefixLimit = Math.Max(1, maxLength - hash.Length - 1);
			StringBuilder label = new StringBuilder(maxLength);
			for (int i = 0; i < friendlyName.Length && label.Length < prefixLimit; i++)
			{
				char c = friendlyName[i];
				label.Append(IsLabelDelimiter(c) ? '_' : c);
			}
			if (label.Length == 0)
			{
				label.Append("Unknown");
			}
			label.Append('~').Append(hash);
			return label.ToString();
		}

		private static bool IsLabelDelimiter(char c)
		{
			return c == ',' || c == '|' || c == ':' || c == ';' || c == '=' || char.IsControl(c);
		}

		private static string ComputeStableHash(string value)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
			byte[] digest;
			using (SHA256 sha = SHA256.Create())
			{
				digest = sha.ComputeHash(bytes);
			}
			const string hex = "0123456789ABCDEF";
			char[] result = new char[24];
			for (int i = 0; i < result.Length / 2; i++)
			{
				result[i * 2] = hex[digest[i] >> 4];
				result[i * 2 + 1] = hex[digest[i] & 15];
			}
			return new string(result);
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
			if (declaringType?.Name == "Pathfinding" && name == "UpdateNavGrids")
			{
				return TimingKey.NavGridUpdate;
			}
			if (declaringType?.Name == "DecorProvider" && name == "Refresh")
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
