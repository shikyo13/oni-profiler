using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class BulkUpdateTimings
	{
		public struct BulkTimingState
		{
			public long StartTimestamp;

			public bool Recorded;
		}

		private sealed class OwnerEntry
		{
			public string Label;

			public long FrameTicks;

			public bool Touched;
		}

		private sealed class MethodEntry
		{
			public string Label;

			public OwnerEntry Owner;

			public long FrameTicks;

			public bool Touched;
		}

		private const int TopCount = 5;

		private const int MaxLabelLength = 128;

		public const string BracketingLimit = "Harmony Priority.First/Last is the widest available bracket, but equal-priority patches and work outside the patched method may fall outside it.";

		private static readonly BindingFlags DeclaredInstanceMethods = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		private static readonly Dictionary<MethodBase, MethodEntry> methodEntries = new Dictionary<MethodBase, MethodEntry>(256);

		private static readonly Dictionary<Assembly, OwnerEntry> ownerEntries = new Dictionary<Assembly, OwnerEntry>(32);

		private static readonly List<MethodEntry> touchedMethods = new List<MethodEntry>(64);

		private static readonly List<OwnerEntry> touchedOwners = new List<OwnerEntry>(32);

		private static readonly string[] topMethodLabels = new string[TopCount];

		private static readonly double[] topMethodMs = new double[TopCount];

		private static readonly string[] topOwnerLabels = new string[TopCount];

		private static readonly double[] topOwnerMs = new double[TopCount];

		private static readonly StringBuilder output = new StringBuilder(256);

		private static double ticksToMs;

		private static int topMethodCount;

		private static int topOwnerCount;

		private static int frameVersion;

		private static int methodTextVersion = -1;

		private static int ownerTextVersion = -1;

		private static string methodText = string.Empty;

		private static string ownerText = string.Empty;

		private static int patchCount;

		private static int currentObservedCount;

		private static int currentDroppedCount;

		public static bool IsEnabled { get; private set; }

		public static int PatchCount => patchCount;

		public static int FrameObservedCount { get; private set; }

		public static int FrameDroppedCount { get; private set; }

		public static string Top5 => GetMethodText();

		public static string TopOwners => GetOwnerText();

		public static void DiscoverAndPatch(Harmony harmony)
		{
			ticksToMs = 1000.0 / Stopwatch.Frequency;
			IsEnabled = false;
			patchCount = 0;
			methodEntries.Clear();
			ownerEntries.Clear();
			Reset();
			if (harmony == null)
			{
				Debug.LogWarning((object)"[OniProfiler] Bulk Update() attribution unavailable: Harmony instance missing");
				return;
			}

			MethodInfo prefix = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkPrefix));
			MethodInfo postfix = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkPostfix));
			MethodInfo finalizer = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkFinalizer));
			if (prefix == null || postfix == null || finalizer == null)
			{
				Debug.LogWarning((object)"[OniProfiler] Bulk Update() attribution unavailable: timing endpoints missing");
				return;
			}

			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int assemblyIndex = 0; assemblyIndex < assemblies.Length; assemblyIndex++)
			{
				Assembly assembly = assemblies[assemblyIndex];
				if (ShouldSkipAssembly(assembly))
				{
					continue;
				}

				Type[] types;
				try
				{
					types = assembly.GetTypes();
				}
				catch (ReflectionTypeLoadException ex)
				{
					types = ex.Types;
				}
				catch
				{
					continue;
				}

				for (int typeIndex = 0; typeIndex < types.Length; typeIndex++)
				{
					Type type = types[typeIndex];
					if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type))
					{
						continue;
					}

					MethodInfo update = GetDeclaredUpdate(type);
					if (update == null || update.IsAbstract || update.ContainsGenericParameters || methodEntries.ContainsKey(update))
					{
						continue;
					}

					OwnerEntry owner = GetOrCreateOwner(assembly);
					methodEntries.Add(update, new MethodEntry
					{
						Label = BuildMethodLabel(update),
						Owner = owner
					});

					try
					{
						if (!HasVerifiedPatchSet(update, prefix, postfix, finalizer))
						{
							harmony.Patch(update,
								new HarmonyMethod(prefix) { priority = Priority.First },
								new HarmonyMethod(postfix) { priority = Priority.Last },
								null,
								new HarmonyMethod(finalizer) { priority = Priority.Last });
						}

						if (HasVerifiedPatchSet(update, prefix, postfix, finalizer))
						{
							patchCount++;
							continue;
						}

						RemovePatchSet(harmony, update, prefix, postfix, finalizer);
						Debug.LogWarning((object)("[OniProfiler] Bulk-patch verification failed: " + BuildMethodLabel(update)));
					}
					catch (Exception ex)
					{
						RemovePatchSet(harmony, update, prefix, postfix, finalizer);
						Debug.LogWarning((object)("[OniProfiler] Bulk-patch failed: " + type.FullName + ": " + ex.Message));
					}

					methodEntries.Remove(update);
				}
			}

			IsEnabled = patchCount > 0;
			Debug.Log((object)$"[OniProfiler] Bulk Update() discovery: {patchCount} verified methods patched. {BracketingLimit}");
		}

		public static void BulkPrefix(out BulkTimingState __state)
		{
			__state = default(BulkTimingState);
			if (IsEnabled)
			{
				__state.StartTimestamp = Stopwatch.GetTimestamp();
			}
		}

		public static void BulkPostfix(ref BulkTimingState __state, MethodBase __originalMethod)
		{
			RecordElapsed(ref __state, __originalMethod);
		}

		public static Exception BulkFinalizer(Exception __exception, ref BulkTimingState __state, MethodBase __originalMethod)
		{
			RecordElapsed(ref __state, __originalMethod);
			return __exception;
		}

		public static void CommitFrame()
		{
			ClearTop(topMethodLabels, topMethodMs);
			ClearTop(topOwnerLabels, topOwnerMs);
			topMethodCount = 0;
			topOwnerCount = 0;

			for (int i = 0; i < touchedMethods.Count; i++)
			{
				MethodEntry method = touchedMethods[i];
				double milliseconds = method.FrameTicks * ticksToMs;
				if (milliseconds > 0.01)
				{
					InsertTop(method.Label, milliseconds, topMethodLabels, topMethodMs, ref topMethodCount);
				}
				method.FrameTicks = 0L;
				method.Touched = false;
			}
			touchedMethods.Clear();

			for (int i = 0; i < touchedOwners.Count; i++)
			{
				OwnerEntry owner = touchedOwners[i];
				double milliseconds = owner.FrameTicks * ticksToMs;
				if (milliseconds > 0.01)
				{
					InsertTop(owner.Label, milliseconds, topOwnerLabels, topOwnerMs, ref topOwnerCount);
				}
				owner.FrameTicks = 0L;
				owner.Touched = false;
			}
			touchedOwners.Clear();

			FrameObservedCount = currentObservedCount;
			FrameDroppedCount = currentDroppedCount;
			currentObservedCount = 0;
			currentDroppedCount = 0;
			frameVersion++;
			methodTextVersion = -1;
			ownerTextVersion = -1;
		}

		public static void Reset()
		{
			for (int i = 0; i < touchedMethods.Count; i++)
			{
				touchedMethods[i].FrameTicks = 0L;
				touchedMethods[i].Touched = false;
			}
			for (int i = 0; i < touchedOwners.Count; i++)
			{
				touchedOwners[i].FrameTicks = 0L;
				touchedOwners[i].Touched = false;
			}
			touchedMethods.Clear();
			touchedOwners.Clear();
			ClearTop(topMethodLabels, topMethodMs);
			ClearTop(topOwnerLabels, topOwnerMs);
			topMethodCount = 0;
			topOwnerCount = 0;
			currentObservedCount = 0;
			currentDroppedCount = 0;
			FrameObservedCount = 0;
			FrameDroppedCount = 0;
			frameVersion++;
			methodTextVersion = frameVersion;
			ownerTextVersion = frameVersion;
			methodText = string.Empty;
			ownerText = string.Empty;
		}

		public static void Disable()
		{
			IsEnabled = false;
			patchCount = 0;
			Reset();
			methodEntries.Clear();
			ownerEntries.Clear();
		}

		public static void Unpatch(Harmony harmony)
		{
			IsEnabled = false;
			int removedCount = methodEntries.Count;
			if (harmony != null && removedCount > 0)
			{
				MethodInfo prefix = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkPrefix));
				MethodInfo postfix = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkPostfix));
				MethodInfo finalizer = AccessTools.Method(typeof(BulkUpdateTimings), nameof(BulkFinalizer));
				foreach (MethodBase method in methodEntries.Keys)
				{
					RemovePatchSet(harmony, method, prefix, postfix, finalizer);
				}
				Debug.Log((object)$"[OniProfiler] Bulk Update() attribution removed from {removedCount} methods");
			}
			Disable();
		}

		private static void RecordElapsed(ref BulkTimingState state, MethodBase originalMethod)
		{
			if (state.Recorded || state.StartTimestamp <= 0L)
			{
				return;
			}

			state.Recorded = true;
			try
			{
				if (!IsEnabled || !methodEntries.TryGetValue(originalMethod, out MethodEntry method))
				{
					currentDroppedCount++;
					return;
				}

				long elapsedTicks = Stopwatch.GetTimestamp() - state.StartTimestamp;
				if (elapsedTicks < 0L)
				{
					currentDroppedCount++;
					return;
				}

				method.FrameTicks += elapsedTicks;
				if (!method.Touched)
				{
					method.Touched = true;
					touchedMethods.Add(method);
				}

				OwnerEntry owner = method.Owner;
				owner.FrameTicks += elapsedTicks;
				if (!owner.Touched)
				{
					owner.Touched = true;
					touchedOwners.Add(owner);
				}
				currentObservedCount++;
			}
			catch
			{
				currentDroppedCount++;
			}
		}

		private static MethodInfo GetDeclaredUpdate(Type type)
		{
			try
			{
				return type.GetMethod("Update", DeclaredInstanceMethods, null, Type.EmptyTypes, null);
			}
			catch (AmbiguousMatchException)
			{
				MethodInfo[] methods = type.GetMethods(DeclaredInstanceMethods);
				for (int i = 0; i < methods.Length; i++)
				{
					MethodInfo method = methods[i];
					if (method.Name == "Update" && method.GetParameters().Length == 0)
					{
						return method;
					}
				}
				return null;
			}
		}

		private static OwnerEntry GetOrCreateOwner(Assembly assembly)
		{
			if (!ownerEntries.TryGetValue(assembly, out OwnerEntry owner))
			{
				owner = new OwnerEntry { Label = BuildOwnerLabel(assembly) };
				ownerEntries.Add(assembly, owner);
			}
			return owner;
		}

		private static bool HasVerifiedPatchSet(MethodBase target, MethodInfo prefix, MethodInfo postfix, MethodInfo finalizer)
		{
			Patches patchInfo = Harmony.GetPatchInfo(target);
			return patchInfo != null
				&& ContainsPatch(patchInfo.Prefixes, prefix)
				&& ContainsPatch(patchInfo.Postfixes, postfix)
				&& ContainsPatch(patchInfo.Finalizers, finalizer);
		}

		private static bool ContainsPatch(IEnumerable<Patch> patches, MethodInfo patchMethod)
		{
			if (patches == null || patchMethod == null)
			{
				return false;
			}
			foreach (Patch patch in patches)
			{
				if (patch.PatchMethod == patchMethod)
				{
					return true;
				}
			}
			return false;
		}

		private static void RemovePatchSet(Harmony harmony, MethodBase target, MethodInfo prefix, MethodInfo postfix, MethodInfo finalizer)
		{
			if (harmony == null || target == null)
			{
				return;
			}
			if (prefix != null)
			{
				harmony.Unpatch(target, prefix);
			}
			if (postfix != null)
			{
				harmony.Unpatch(target, postfix);
			}
			if (finalizer != null)
			{
				harmony.Unpatch(target, finalizer);
			}
		}

		private static void InsertTop(string label, double milliseconds, string[] labels, double[] values, ref int count)
		{
			int insertAt = Math.Min(count, TopCount - 1);
			while (insertAt > 0 && values[insertAt - 1] < milliseconds)
			{
				if (insertAt < TopCount)
				{
					labels[insertAt] = labels[insertAt - 1];
					values[insertAt] = values[insertAt - 1];
				}
				insertAt--;
			}
			if (insertAt < TopCount && (count < TopCount || milliseconds > values[insertAt]))
			{
				labels[insertAt] = label;
				values[insertAt] = milliseconds;
				if (count < TopCount)
				{
					count++;
				}
			}
		}

		private static void ClearTop(string[] labels, double[] values)
		{
			Array.Clear(labels, 0, labels.Length);
			Array.Clear(values, 0, values.Length);
		}

		private static string GetMethodText()
		{
			if (methodTextVersion != frameVersion)
			{
				methodText = FormatTop(topMethodLabels, topMethodMs, topMethodCount);
				methodTextVersion = frameVersion;
			}
			return methodText;
		}

		private static string GetOwnerText()
		{
			if (ownerTextVersion != frameVersion)
			{
				ownerText = FormatTop(topOwnerLabels, topOwnerMs, topOwnerCount);
				ownerTextVersion = frameVersion;
			}
			return ownerText;
		}

		private static string FormatTop(string[] labels, double[] values, int count)
		{
			if (count == 0)
			{
				return string.Empty;
			}
			output.Clear();
			for (int i = 0; i < count; i++)
			{
				if (i > 0)
				{
					output.Append('|');
				}
				output.Append(labels[i]).Append(':').Append(values[i].ToString("F3", CultureInfo.InvariantCulture));
			}
			return output.ToString();
		}

		private static string BuildOwnerLabel(Assembly assembly)
		{
			string friendlyName = assembly?.GetName()?.Name;
			return BuildStableLabel(string.IsNullOrEmpty(friendlyName) ? "Unknown" : friendlyName, GetAssemblyIdentity(assembly), MaxLabelLength);
		}

		private static string BuildMethodLabel(MethodInfo method)
		{
			Type declaringType = method.DeclaringType;
			Assembly assembly = declaringType?.Assembly;
			string assemblyName = assembly?.GetName()?.Name;
			string typeName = declaringType?.FullName ?? declaringType?.Name ?? "UnknownType";
			string friendlyName = (string.IsNullOrEmpty(assemblyName) ? "Unknown" : assemblyName) + "/" + typeName + "." + method.Name;
			return BuildStableLabel(friendlyName, GetMethodIdentity(method), MaxLabelLength);
		}

		private static string GetAssemblyIdentity(Assembly assembly)
		{
			if (assembly == null)
			{
				return "Unknown";
			}
			string fullName = assembly.FullName ?? assembly.GetName().Name ?? "Unknown";
			try
			{
				return fullName + "#" + assembly.ManifestModule.ModuleVersionId.ToString("N");
			}
			catch
			{
				return fullName;
			}
		}

		private static string GetMethodIdentity(MethodInfo method)
		{
			StringBuilder identity = new StringBuilder(256);
			AppendIdentityPart(identity, GetAssemblyIdentity(method.DeclaringType?.Assembly));
			AppendIdentityPart(identity, method.DeclaringType?.AssemblyQualifiedName ?? method.DeclaringType?.FullName ?? "UnknownType");
			AppendIdentityPart(identity, method.Name);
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

		private static bool ShouldSkipAssembly(Assembly assembly)
		{
			if (assembly == null || assembly == typeof(BulkUpdateTimings).Assembly)
			{
				return true;
			}
			string name = assembly.GetName().Name;
			return string.IsNullOrEmpty(name)
				|| name == "Assembly-CSharp"
				|| name == "Assembly-CSharp-firstpass"
				|| name == "mscorlib"
				|| name == "PLib"
				|| name.StartsWith("System", StringComparison.Ordinal)
				|| name.StartsWith("Unity", StringComparison.Ordinal)
				|| name.StartsWith("Mono", StringComparison.Ordinal)
				|| name.StartsWith("0Harmony", StringComparison.Ordinal)
				|| name.StartsWith("Newtonsoft", StringComparison.Ordinal)
				|| name.StartsWith("Microsoft", StringComparison.Ordinal);
		}
	}
}
