using System;
using HarmonyLib;
using OniProfiler.Timing;
using OniProfiler.UI;
using UnityEngine;

namespace OniProfiler.Core
{
	[HarmonyPatch(typeof(Game), "OnPrefabInit")]
	internal static class Game_OnPrefabInit_Patch
	{
		private static void Postfix(Game __instance)
		{
			try
			{
				EntityTemplateExtensions.AddOrGet<ProfilerOverlay>(((Component)__instance).gameObject);
				Debug.Log((object)"[OniProfiler] Overlay attached to Game.");
			}
			catch (Exception ex)
			{
				Debug.LogError((object)("[OniProfiler] Overlay attachment failed; profiler timing is being deactivated: " + ex));
				try
				{
					PlayerLoopTimings.SetFrameEndCallback(null);
					TimingPatchManager.RemovePatches();
				}
				catch (Exception cleanupError)
				{
					Debug.LogError((object)("[OniProfiler] Overlay attachment cleanup failed: " + cleanupError));
				}
			}
		}
	}
}
