using HarmonyLib;
using OniProfiler.UI;
using UnityEngine;

namespace OniProfiler.Core
{
	[HarmonyPatch(typeof(Game), "OnPrefabInit")]
	internal static class Game_OnPrefabInit_Patch
	{
		private static void Postfix(Game __instance)
		{
			EntityTemplateExtensions.AddOrGet<ProfilerOverlay>(((Component)__instance).gameObject);
		}
	}
}
