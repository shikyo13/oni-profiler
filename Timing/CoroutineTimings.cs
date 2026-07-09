using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Timing
{
	public static class CoroutineTimings
	{
		private static readonly Dictionary<string, int> frameCounts = new Dictionary<string, int>(32);

		private static readonly List<KeyValuePair<string, int>> sorted = new List<KeyValuePair<string, int>>(32);

		private static readonly StringBuilder sb = new StringBuilder(256);

		private static string lastTop5 = "";

		private static int frameTotal;

		private const string HarmonyId = "OniProfiler.Timing";

		public static bool IsEnabled { get; private set; }

		public static string Top5 => lastTop5;

		public static int FrameTotal => frameTotal;

		public static void Patch(Harmony harmony)
		{
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Expected O, but got Unknown
			MethodInfo methodInfo = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[1] { typeof(IEnumerator) }, (Type[])null);
			if (methodInfo == null)
			{
				Debug.LogWarning((object)"[OniProfiler] MonoBehaviour.StartCoroutine(IEnumerator) not found");
				return;
			}
			MethodInfo methodInfo2 = AccessTools.Method(typeof(CoroutineTimings), "StartCoroutinePrefix", (Type[])null, (Type[])null);
			if (methodInfo2 == null)
			{
				return;
			}
			if (HasActivePatch(methodInfo, methodInfo2))
			{
				IsEnabled = true;
				return;
			}
			try
			{
				harmony.Patch((MethodBase)methodInfo, new HarmonyMethod(methodInfo2), (HarmonyMethod)null, (HarmonyMethod)null, (HarmonyMethod)null);
				IsEnabled = true;
				Debug.Log((object)"[OniProfiler] Coroutine tracking patched (StartCoroutine)");
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to patch StartCoroutine: " + ex.Message));
			}
		}

		public static void StartCoroutinePrefix(IEnumerator routine)
		{
			if (!IsEnabled || routine == null)
			{
				return;
			}
			string text = routine.GetType().Name;
			if (text.Length > 1 && text[0] == '<')
			{
				int num = text.IndexOf('>');
				if (num > 1)
				{
					text = text.Substring(1, num - 1);
				}
			}
			if (frameCounts.TryGetValue(text, out var value))
			{
				frameCounts[text] = value + 1;
			}
			else
			{
				frameCounts[text] = 1;
			}
		}

		public static void CommitFrame()
		{
			if (frameCounts.Count == 0)
			{
				lastTop5 = "";
				frameTotal = 0;
				return;
			}
			sorted.Clear();
			frameTotal = 0;
			foreach (KeyValuePair<string, int> frameCount in frameCounts)
			{
				sorted.Add(frameCount);
				frameTotal += frameCount.Value;
			}
			sorted.Sort((KeyValuePair<string, int> a, KeyValuePair<string, int> b) => b.Value.CompareTo(a.Value));
			sb.Clear();
			int num = Math.Min(5, sorted.Count);
			for (int num2 = 0; num2 < num; num2++)
			{
				if (num2 > 0)
				{
					sb.Append('|');
				}
				sb.Append(sorted[num2].Key).Append(':').Append(sorted[num2].Value);
			}
			lastTop5 = sb.ToString();
			frameCounts.Clear();
		}

		public static void Reset()
		{
			frameCounts.Clear();
			lastTop5 = "";
			frameTotal = 0;
		}

		public static void Disable()
		{
			IsEnabled = false;
			Reset();
		}

		private static bool HasActivePatch(MethodInfo target, MethodInfo prefix)
		{
			Patches patchInfo = Harmony.GetPatchInfo((MethodBase)target);
			if (patchInfo?.Prefixes == null)
			{
				return false;
			}
			foreach (Patch prefix2 in patchInfo.Prefixes)
			{
				if (prefix2.owner == "OniProfiler.Timing" && prefix2.PatchMethod == prefix)
				{
					return true;
				}
			}
			return false;
		}
	}
}
