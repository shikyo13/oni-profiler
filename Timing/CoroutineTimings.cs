using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class CoroutineTimings
	{
		private sealed class RoutineEntry
		{
			public string Label;

			public int FrameCount;

			public bool Touched;
		}

		private struct NamedRoutineKey : IEquatable<NamedRoutineKey>
		{
			public readonly Type ComponentType;

			public readonly string MethodName;

			public readonly bool HasArgument;

			public NamedRoutineKey(Type componentType, string methodName, bool hasArgument)
			{
				ComponentType = componentType;
				MethodName = methodName;
				HasArgument = hasArgument;
			}

			public bool Equals(NamedRoutineKey other)
			{
				return ComponentType == other.ComponentType
					&& HasArgument == other.HasArgument
					&& string.Equals(MethodName, other.MethodName, StringComparison.Ordinal);
			}

			public override bool Equals(object obj)
			{
				return obj is NamedRoutineKey other && Equals(other);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					int hash = ComponentType?.GetHashCode() ?? 0;
					hash = (hash * 397) ^ (MethodName == null ? 0 : StringComparer.Ordinal.GetHashCode(MethodName));
					return (hash * 397) ^ (HasArgument ? 1 : 0);
				}
			}
		}

		private const int TopCount = 5;

		private const int MaxCachedRoutines = 512;

		private const int MaxLabelLength = 128;

		private static readonly Type[] EnumeratorParameters = { typeof(IEnumerator) };

		private static readonly Type[] StringParameters = { typeof(string) };

		private static readonly Type[] StringObjectParameters = { typeof(string), typeof(object) };

		private static readonly Dictionary<Type, RoutineEntry> enumeratorRoutines = new Dictionary<Type, RoutineEntry>(64);

		private static readonly Dictionary<NamedRoutineKey, RoutineEntry> namedRoutines = new Dictionary<NamedRoutineKey, RoutineEntry>(32);

		private static readonly Dictionary<MethodInfo, MethodInfo> verifiedPatches = new Dictionary<MethodInfo, MethodInfo>(3);

		private static readonly List<RoutineEntry> touched = new List<RoutineEntry>(32);

		private static readonly string[] topLabels = new string[TopCount];

		private static readonly int[] topValues = new int[TopCount];

		private static readonly StringBuilder output = new StringBuilder(256);

		private static string topText = string.Empty;

		private static int topEntryCount;

		private static int frameTotal;

		private static int currentObservedCount;

		private static int currentDroppedCount;

		private static int patchCount;

		private static int frameVersion;

		private static int textVersion = -1;

		public static bool IsEnabled { get; private set; }

		public static int PatchCount => patchCount;

		public static int FrameObservedCount => frameTotal;

		public static int FrameDroppedCount { get; private set; }

		public static string Top5
		{
			get
			{
				if (textVersion != frameVersion)
				{
					topText = FormatTop();
					textVersion = frameVersion;
				}
				return topText;
			}
		}

		public static int FrameTotal => frameTotal;

		public static void Patch(Harmony harmony)
		{
			IsEnabled = false;
			patchCount = 0;
			verifiedPatches.Clear();
			if (harmony == null)
			{
				Debug.LogWarning((object)"[OniProfiler] Coroutine attribution unavailable: Harmony instance missing");
				return;
			}

			TryPatchOverload(harmony, EnumeratorParameters, nameof(StartCoroutineEnumeratorPostfix));
			TryPatchOverload(harmony, StringParameters, nameof(StartCoroutineStringPostfix));
			TryPatchOverload(harmony, StringObjectParameters, nameof(StartCoroutineStringObjectPostfix));
			patchCount = verifiedPatches.Count;
			IsEnabled = patchCount > 0;
			Debug.Log((object)$"[OniProfiler] Coroutine tracking patched on {patchCount} verified StartCoroutine overloads");
		}

		public static void StartCoroutineEnumeratorPostfix(IEnumerator routine, Coroutine __result)
		{
			if (!IsEnabled)
			{
				return;
			}
			if (__result == null || routine == null)
			{
				currentDroppedCount++;
				return;
			}

			Type routineType = routine.GetType();
			if (!enumeratorRoutines.TryGetValue(routineType, out RoutineEntry entry))
			{
				if (enumeratorRoutines.Count + namedRoutines.Count >= MaxCachedRoutines)
				{
					currentDroppedCount++;
					return;
				}
				entry = new RoutineEntry { Label = BuildEnumeratorLabel(routineType) };
				enumeratorRoutines.Add(routineType, entry);
			}
			RecordSuccessfulStart(entry);
		}

		public static void StartCoroutineStringPostfix(MonoBehaviour __instance, string methodName, Coroutine __result)
		{
			RecordNamedStart(__instance, methodName, hasArgument: false, __result);
		}

		public static void StartCoroutineStringObjectPostfix(MonoBehaviour __instance, string methodName, object value, Coroutine __result)
		{
			RecordNamedStart(__instance, methodName, hasArgument: true, __result);
		}

		public static void CommitFrame()
		{
			Array.Clear(topLabels, 0, topLabels.Length);
			Array.Clear(topValues, 0, topValues.Length);
			topEntryCount = 0;
			frameTotal = currentObservedCount;
			FrameDroppedCount = currentDroppedCount;
			for (int i = 0; i < touched.Count; i++)
			{
				RoutineEntry entry = touched[i];
				InsertTop(entry.Label, entry.FrameCount);
				entry.FrameCount = 0;
				entry.Touched = false;
			}
			touched.Clear();
			currentObservedCount = 0;
			currentDroppedCount = 0;
			frameVersion++;
			textVersion = -1;
		}

		public static void Reset()
		{
			for (int i = 0; i < touched.Count; i++)
			{
				touched[i].FrameCount = 0;
				touched[i].Touched = false;
			}
			touched.Clear();
			Array.Clear(topLabels, 0, topLabels.Length);
			Array.Clear(topValues, 0, topValues.Length);
			topEntryCount = 0;
			frameTotal = 0;
			FrameDroppedCount = 0;
			currentObservedCount = 0;
			currentDroppedCount = 0;
			frameVersion++;
			textVersion = frameVersion;
			topText = string.Empty;
		}

		public static void Disable()
		{
			IsEnabled = false;
			patchCount = 0;
			verifiedPatches.Clear();
			Reset();
		}

		public static void Unpatch(Harmony harmony)
		{
			IsEnabled = false;
			if (harmony != null)
			{
				foreach (KeyValuePair<MethodInfo, MethodInfo> patch in verifiedPatches)
				{
					harmony.Unpatch(patch.Key, patch.Value);
				}
				if (verifiedPatches.Count > 0)
				{
					Debug.Log((object)$"[OniProfiler] Coroutine tracking removed from {verifiedPatches.Count} overloads");
				}
			}
			Disable();
		}

		private static void TryPatchOverload(Harmony harmony, Type[] parameterTypes, string postfixName)
		{
			MethodInfo target = typeof(MonoBehaviour).GetMethod("StartCoroutine", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, parameterTypes, null);
			MethodInfo postfix = AccessTools.Method(typeof(CoroutineTimings), postfixName);
			if (target == null || postfix == null)
			{
				Debug.LogWarning((object)("[OniProfiler] StartCoroutine overload unavailable: " + FormatSignature(parameterTypes)));
				return;
			}

			try
			{
				if (!HasActivePatch(target, postfix))
				{
					harmony.Patch(target, null, new HarmonyMethod(postfix) { priority = Priority.Last });
				}
				if (HasActivePatch(target, postfix))
				{
					verifiedPatches[target] = postfix;
					return;
				}
				harmony.Unpatch(target, postfix);
				Debug.LogWarning((object)("[OniProfiler] StartCoroutine patch verification failed: " + target));
			}
			catch (Exception ex)
			{
				harmony.Unpatch(target, postfix);
				Debug.LogWarning((object)("[OniProfiler] Failed to patch " + target + ": " + ex.Message));
			}
		}

		private static void RecordNamedStart(MonoBehaviour instance, string methodName, bool hasArgument, Coroutine result)
		{
			if (!IsEnabled)
			{
				return;
			}
			if (result == null || instance == null || string.IsNullOrWhiteSpace(methodName))
			{
				currentDroppedCount++;
				return;
			}

			NamedRoutineKey key = new NamedRoutineKey(instance.GetType(), methodName, hasArgument);
			if (!namedRoutines.TryGetValue(key, out RoutineEntry entry))
			{
				if (enumeratorRoutines.Count + namedRoutines.Count >= MaxCachedRoutines)
				{
					currentDroppedCount++;
					return;
				}
				entry = new RoutineEntry { Label = BuildNamedLabel(key) };
				namedRoutines.Add(key, entry);
			}
			RecordSuccessfulStart(entry);
		}

		private static void RecordSuccessfulStart(RoutineEntry entry)
		{
			entry.FrameCount++;
			currentObservedCount++;
			if (!entry.Touched)
			{
				entry.Touched = true;
				touched.Add(entry);
			}
		}

		private static string BuildEnumeratorLabel(Type routineType)
		{
			string methodName = routineType.Name;
			if (methodName.Length > 1 && methodName[0] == '<')
			{
				int closingBracket = methodName.IndexOf('>');
				if (closingBracket > 1)
				{
					methodName = methodName.Substring(1, closingBracket - 1);
				}
			}
			Type declaringType = routineType.DeclaringType;
			Type ownerType = declaringType ?? routineType;
			string assemblyName = ownerType.Assembly.GetName().Name;
			string typeName = declaringType?.FullName ?? routineType.FullName ?? routineType.Name;
			string friendly = (string.IsNullOrEmpty(assemblyName) ? "Unknown" : assemblyName) + "/" + typeName + "." + methodName;
			return BuildStableLabel(friendly, GetTypeIdentity(routineType) + "#IEnumerator", MaxLabelLength);
		}

		private static string BuildNamedLabel(NamedRoutineKey key)
		{
			string assemblyName = key.ComponentType.Assembly.GetName().Name;
			string typeName = key.ComponentType.FullName ?? key.ComponentType.Name;
			string friendly = (string.IsNullOrEmpty(assemblyName) ? "Unknown" : assemblyName) + "/" + typeName + "." + key.MethodName;
			string identity = GetTypeIdentity(key.ComponentType) + "#" + key.MethodName.Length.ToString(CultureInfo.InvariantCulture) + "#" + key.MethodName + (key.HasArgument ? "#StringObject" : "#String");
			return BuildStableLabel(friendly, identity, MaxLabelLength);
		}

		private static string GetTypeIdentity(Type type)
		{
			StringBuilder identity = new StringBuilder(192);
			Assembly assembly = type.Assembly;
			string assemblyName = assembly.FullName ?? assembly.GetName().Name ?? "Unknown";
			identity.Append(assemblyName.Length).Append('#').Append(assemblyName);
			string typeName = type.AssemblyQualifiedName ?? type.FullName ?? type.Name;
			identity.Append(typeName.Length).Append('#').Append(typeName);
			try
			{
				identity.Append('#').Append(type.Module.ModuleVersionId.ToString("N"));
				identity.Append('#').Append(type.MetadataToken.ToString(CultureInfo.InvariantCulture));
			}
			catch
			{
			}
			return identity.ToString();
		}

		private static void InsertTop(string label, int value)
		{
			int insertAt = Math.Min(topEntryCount, TopCount - 1);
			while (insertAt > 0 && topValues[insertAt - 1] < value)
			{
				if (insertAt < TopCount)
				{
					topLabels[insertAt] = topLabels[insertAt - 1];
					topValues[insertAt] = topValues[insertAt - 1];
				}
				insertAt--;
			}
			if (insertAt < TopCount && (topEntryCount < TopCount || value > topValues[insertAt]))
			{
				topLabels[insertAt] = label;
				topValues[insertAt] = value;
				if (topEntryCount < TopCount)
				{
					topEntryCount++;
				}
			}
		}

		private static string FormatTop()
		{
			if (topEntryCount == 0)
			{
				return string.Empty;
			}
			output.Clear();
			for (int i = 0; i < topEntryCount; i++)
			{
				if (i > 0)
				{
					output.Append('|');
				}
				output.Append(topLabels[i]).Append(':').Append(topValues[i]);
			}
			return output.ToString();
		}

		private static bool HasActivePatch(MethodInfo target, MethodInfo postfix)
		{
			Patches patchInfo = Harmony.GetPatchInfo(target);
			if (patchInfo?.Postfixes == null)
			{
				return false;
			}
			foreach (Patch patch in patchInfo.Postfixes)
			{
				if (patch.PatchMethod == postfix)
				{
					return true;
				}
			}
			return false;
		}

		private static string FormatSignature(Type[] parameterTypes)
		{
			StringBuilder signature = new StringBuilder("StartCoroutine(");
			for (int i = 0; i < parameterTypes.Length; i++)
			{
				if (i > 0)
				{
					signature.Append(',');
				}
				signature.Append(parameterTypes[i].Name);
			}
			return signature.Append(')').ToString();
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
	}
}
