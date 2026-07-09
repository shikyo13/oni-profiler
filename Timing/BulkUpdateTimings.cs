using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class BulkUpdateTimings
	{
		private static readonly Dictionary<string, long> frameTicks = new Dictionary<string, long>(64);

		private static readonly Dictionary<string, long> frameOwnerTicks = new Dictionary<string, long>(32);

		private static readonly Dictionary<MethodBase, string> methodNames = new Dictionary<MethodBase, string>(256);

		private static readonly Dictionary<MethodBase, string> methodOwners = new Dictionary<MethodBase, string>(256);

		private static readonly List<KeyValuePair<string, double>> sorted = new List<KeyValuePair<string, double>>(64);

		private static readonly List<KeyValuePair<string, double>> ownerSorted = new List<KeyValuePair<string, double>>(32);

		private static readonly StringBuilder sb = new StringBuilder(256);

		private static double ticksToMs;

		private static string lastTop5 = "";

		private static string lastTopOwners = "";

		private static int patchCount;

		private static readonly HashSet<string> excludeTypes = new HashSet<string> { "Game", "GameScheduler", "KComponentSpawn", "Global", "OnDemandUpdater", "GridVisibleArea", "ProfilerOverlay" };

		public static bool IsEnabled { get; private set; }

		public static int PatchCount => patchCount;

		public static string Top5 => lastTop5;

		public static string TopOwners => lastTopOwners;

		public static void DiscoverAndPatch(Harmony harmony)
		{
			//IL_0122: Unknown result type (might be due to invalid IL or missing references)
			//IL_0128: Unknown result type (might be due to invalid IL or missing references)
			//IL_0134: Expected O, but got Unknown
			//IL_0134: Expected O, but got Unknown
			ticksToMs = 1000.0 / (double)Stopwatch.Frequency;
			IsEnabled = true;
			patchCount = 0;
			methodNames.Clear();
			methodOwners.Clear();
			MethodInfo methodInfo = AccessTools.Method(typeof(BulkUpdateTimings), "BulkPrefix", (Type[])null, (Type[])null);
			MethodInfo methodInfo2 = AccessTools.Method(typeof(BulkUpdateTimings), "BulkPostfix", (Type[])null, (Type[])null);
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			foreach (Assembly assembly in assemblies)
			{
				if (ShouldSkipAssembly(assembly))
				{
					continue;
				}
				Type[] types;
				try
				{
					types = assembly.GetTypes();
				}
				catch
				{
					continue;
				}
				Type[] array = types;
				foreach (Type type in array)
				{
					if (type.IsAbstract || !typeof(MonoBehaviour).IsAssignableFrom(type) || excludeTypes.Contains(type.Name))
					{
						continue;
					}
					MethodInfo methodInfo3 = AccessTools.Method(type, "Update", (Type[])null, (Type[])null);
					if (!(methodInfo3 == null) && !(methodInfo3.DeclaringType != type) && methodInfo3.GetParameters().Length == 0)
					{
						try
						{
							harmony.Patch((MethodBase)methodInfo3, new HarmonyMethod(methodInfo), new HarmonyMethod(methodInfo2), (HarmonyMethod)null, (HarmonyMethod)null);
							patchCount++;
							methodNames[methodInfo3] = type.Name;
							methodOwners[methodInfo3] = GetOwnerName(type.Assembly);
						}
						catch (Exception ex)
						{
							Debug.LogWarning((object)("[OniProfiler] Bulk-patch failed: " + type.Name + ": " + ex.Message));
						}
					}
				}
			}
			Debug.Log((object)$"[OniProfiler] Bulk Update() discovery: {patchCount} methods patched");
		}

		public static void BulkPrefix(out long __state)
		{
			__state = Stopwatch.GetTimestamp();
		}

		public static void BulkPostfix(long __state, MethodBase __originalMethod)
		{
			if (IsEnabled)
			{
				long num = Stopwatch.GetTimestamp() - __state;
				if (!methodNames.TryGetValue(__originalMethod, out var value))
				{
					value = __originalMethod.DeclaringType?.Name ?? "Unknown";
				}
				if (frameTicks.TryGetValue(value, out var value2))
				{
					frameTicks[value] = value2 + num;
				}
				else
				{
					frameTicks[value] = num;
				}
				if (!methodOwners.TryGetValue(__originalMethod, out var value3))
				{
					value3 = GetOwnerName(__originalMethod.DeclaringType?.Assembly);
				}
				if (frameOwnerTicks.TryGetValue(value3, out var value4))
				{
					frameOwnerTicks[value3] = value4 + num;
				}
				else
				{
					frameOwnerTicks[value3] = num;
				}
			}
		}

		public static void CommitFrame()
		{
			if (frameTicks.Count == 0)
			{
				lastTop5 = "";
				lastTopOwners = "";
				return;
			}
			sorted.Clear();
			foreach (KeyValuePair<string, long> frameTick in frameTicks)
			{
				double num = (double)frameTick.Value * ticksToMs;
				if (num > 0.01)
				{
					sorted.Add(new KeyValuePair<string, double>(frameTick.Key, num));
				}
			}
			sorted.Sort((KeyValuePair<string, double> a, KeyValuePair<string, double> b) => b.Value.CompareTo(a.Value));
			sb.Clear();
			int num2 = Math.Min(5, sorted.Count);
			for (int num3 = 0; num3 < num2; num3++)
			{
				if (num3 > 0)
				{
					sb.Append('|');
				}
				sb.Append(sorted[num3].Key).Append(':').Append(sorted[num3].Value.ToString("F1"));
			}
			lastTop5 = sb.ToString();
			ownerSorted.Clear();
			foreach (KeyValuePair<string, long> frameOwnerTick in frameOwnerTicks)
			{
				double num4 = (double)frameOwnerTick.Value * ticksToMs;
				if (num4 > 0.01)
				{
					ownerSorted.Add(new KeyValuePair<string, double>(frameOwnerTick.Key, num4));
				}
			}
			ownerSorted.Sort((KeyValuePair<string, double> a, KeyValuePair<string, double> b) => b.Value.CompareTo(a.Value));
			sb.Clear();
			int num5 = Math.Min(5, ownerSorted.Count);
			for (int num6 = 0; num6 < num5; num6++)
			{
				if (num6 > 0)
				{
					sb.Append('|');
				}
				sb.Append(ownerSorted[num6].Key).Append(':').Append(ownerSorted[num6].Value.ToString("F1"));
			}
			lastTopOwners = sb.ToString();
			frameTicks.Clear();
			frameOwnerTicks.Clear();
		}

		public static void Reset()
		{
			frameTicks.Clear();
			frameOwnerTicks.Clear();
			lastTop5 = "";
			lastTopOwners = "";
		}

		public static void Disable()
		{
			IsEnabled = false;
			patchCount = 0;
			methodNames.Clear();
			methodOwners.Clear();
			Reset();
		}

		private static string GetOwnerName(Assembly asm)
		{
			string text = asm?.GetName()?.Name;
			if (string.IsNullOrEmpty(text))
			{
				return "Unknown";
			}
			return text;
		}

		private static bool ShouldSkipAssembly(Assembly asm)
		{
			string name = asm.GetName().Name;
			if (!name.StartsWith("System") && !(name == "mscorlib") && !name.StartsWith("Unity") && !name.StartsWith("Mono") && !name.StartsWith("0Harmony") && !(name == "OniProfiler") && !name.StartsWith("Newtonsoft"))
			{
				return name.StartsWith("Microsoft");
			}
			return true;
		}
	}
}
