using System;
using OniProfiler.Memory;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.UI
{
	public sealed class TimingBarRenderer
	{
		private const float BAR_HEIGHT = 18f;

		private const float BAR_MAX_WIDTH = 490f;

		private const float BUDGET_MS = 16.667f;

		private static readonly Color SimColor = new Color(0.3f, 0.5f, 0.9f, 0.35f);

		private static readonly Color AIColor = new Color(0.9f, 0.6f, 0.2f, 0.35f);

		private static readonly Color WorldColor = new Color(0.6f, 0.4f, 0.8f, 0.35f);

		private static readonly Color RenderColor = new Color(0.3f, 0.8f, 0.4f, 0.35f);

		private static readonly Color FrameColor = new Color(0.6f, 0.6f, 0.6f, 0.35f);

		private static readonly Color DiagnosticColor = new Color(0.2f, 0.7f, 0.9f, 0.35f);

		private static readonly Color OverBudgetColor = new Color(0.9f, 0.2f, 0.2f, 0.35f);

		private Texture2D barTex;

		private GUIStyle labelStyle;

		private GUIStyle headerStyle;

		private bool stylesInit;

		private readonly string[] cachedLabels = new string[(int)TimingKey.COUNT];

		private int cachedDisplayVersion = -1;

		private bool cachedAllocationDisplay;

		private string cachedBudgetLabel = string.Empty;

		public void Draw(FrameTimings timings, bool showAllKeys = false)
		{
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			//IL_003a: Unknown result type (might be due to invalid IL or missing references)
			//IL_004d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0060: Unknown result type (might be due to invalid IL or missing references)
			//IL_0073: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			EnsureStyles();
			RefreshTextCache(timings);
			double displayCurrentMs = timings.GetDisplayFrameCycleMs();
			DrawBudgetBar(displayCurrentMs);
			GUILayout.Space(4f);
			DrawCategorySection("Frame", TimingCategory.Frame, timings, FrameColor, showAllKeys);
			DrawCategorySection("Simulation", TimingCategory.Simulation, timings, SimColor, showAllKeys);
			DrawCategorySection("AI & Pathfinding", TimingCategory.AI, timings, AIColor, showAllKeys);
			DrawCategorySection("World Systems", TimingCategory.World, timings, WorldColor, showAllKeys);
			DrawCategorySection("Rendering", TimingCategory.Rendering, timings, RenderColor, showAllKeys);
			DrawCategorySection("Diagnostics", TimingCategory.Diagnostics, timings, DiagnosticColor, showAllKeys);
		}

		public void Dispose()
		{
			if ((UnityEngine.Object)(object)barTex != (UnityEngine.Object)null)
			{
				UnityEngine.Object.Destroy(barTex);
				barTex = null;
			}
		}

		private void DrawBudgetBar(double frameMs)
		{
			//IL_002c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			//IL_0053: Unknown result type (might be due to invalid IL or missing references)
			//IL_004c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0058: Unknown result type (might be due to invalid IL or missing references)
			//IL_006d: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
			GUILayout.Label("<b>Frame Budget</b>", headerStyle, Array.Empty<GUILayoutOption>());
			float num = (float)(frameMs / 16.66699981689453);
			Rect rect = GUILayoutUtility.GetRect(490f, 18f);
			float num2 = Mathf.Min(num * 490f, 490f);
			Color val = ((num > 1f) ? OverBudgetColor : FrameColor);
			GUI.DrawTexture(new Rect(rect.x, rect.y, num2, 18f), (Texture)(object)barTex, (ScaleMode)0, true, 0f, val, 0f, 0f);
			float num3 = rect.x + 490f;
			if (num < 2f)
			{
				GUI.DrawTexture(new Rect(num3 - 1f, rect.y, 2f, 18f), (Texture)(object)barTex, (ScaleMode)0, true, 0f, Color.white, 0f, 0f);
			}
			GUI.Label(rect, cachedBudgetLabel, labelStyle);
		}

		private void DrawCategorySection(string name, TimingCategory category, FrameTimings timings, Color color, bool showAllKeys)
		{
			//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
			//IL_0171: Unknown result type (might be due to invalid IL or missing references)
			bool hasCategoryKey = false;
			bool hasVisibleMeasurement = false;
			for (int i = 0; i < (int)TimingKey.COUNT; i++)
			{
				TimingKey key = (TimingKey)i;
				if (FrameTimings.GetCategory(key) != category)
				{
					continue;
				}
				hasCategoryKey = true;
				if (TimingPatchManager.IsTimingKeyAvailable(key) && (timings.GetDisplayCallCount(key) > 0 || timings.WasObservedInDisplayHistory(key)))
				{
					hasVisibleMeasurement = true;
					break;
				}
			}
			if (!hasCategoryKey || (!hasVisibleMeasurement && !showAllKeys))
			{
				return;
			}
			GUILayout.Label("<b>" + name + "</b>", headerStyle, Array.Empty<GUILayoutOption>());
			for (int j = 0; j < (int)TimingKey.COUNT; j++)
			{
				TimingKey key2 = (TimingKey)j;
				if (FrameTimings.GetCategory(key2) == category && (showAllKeys || (TimingPatchManager.IsTimingKeyAvailable(key2) && (timings.GetDisplayCallCount(key2) > 0 || timings.WasObservedInDisplayHistory(key2)))))
				{
					double displayCurrentMs = timings.GetDisplayCurrentMs(key2);
					float num = (float)(displayCurrentMs / 16.66699981689453);
					Rect rect = GUILayoutUtility.GetRect(490f, 18f);
					float num2 = Mathf.Clamp(num * 490f, 0f, 490f);
					GUI.DrawTexture(new Rect(rect.x, rect.y, num2, 18f), (Texture)(object)barTex, (ScaleMode)0, true, 0f, color, 0f, 0f);
					GUI.Label(rect, cachedLabels[j], labelStyle);
				}
			}
		}

		private void RefreshTextCache(FrameTimings timings)
		{
			bool showAllocation = TimingPatchManager.CurrentProbeSettings.EnablePerSystemAllocationTracking && GCMonitor.ThreadAllocationCounterSupported;
			if (cachedDisplayVersion == timings.DisplayVersion && cachedAllocationDisplay == showAllocation)
			{
				return;
			}

			cachedDisplayVersion = timings.DisplayVersion;
			cachedAllocationDisplay = showAllocation;
			double frameMs = timings.GetDisplayFrameCycleMs();
			cachedBudgetLabel = $" {frameMs:F1}ms / {BUDGET_MS:F1}ms ({frameMs / BUDGET_MS * 100.0:F0}%)";
			for (int i = 0; i < (int)TimingKey.COUNT; i++)
			{
				TimingKey key = (TimingKey)i;
				string displayName = FrameTimings.GetDisplayName(key);
				if (!TimingPatchManager.IsTimingKeyAvailable(key))
				{
					string reason = TimingPatchManager.GetTimingKeyUnavailableReason(key) ?? "Probe unavailable";
					cachedLabels[i] = $" {displayName}  unavailable ({reason})";
					continue;
				}

				string modLabel = ModDetector.GetModLabel(key);
				string ownerText = modLabel == null ? string.Empty : " <color=#888888>[" + modLabel + "]</color>";
				double allocationKB = timings.GetDisplayAllocKB(key);
				long allocationObservations = timings.GetDisplayAllocationObservationCount(key);
				string allocationText = !showAllocation || allocationObservations <= 0 ? string.Empty
					: (allocationKB < 1.0 ? "  alloc <1KB/f" : $"  alloc {allocationKB:F0}KB/f");
				long calls = timings.GetDisplayCallCount(key);
				string selfScope = key == TimingKey.OniProfilerSelf ? "  <color=#aaaaaa>[prior-frame scoped sample]</color>" : string.Empty;
				if (calls == 0 && !timings.WasObservedInDisplayHistory(key))
				{
					cachedLabels[i] = $" {displayName}  installed, not observed{selfScope}{ownerText}";
				}
				else if (calls == 0)
				{
					cachedLabels[i] = $" {displayName}  idle this frame  historical avg {FormatMs(timings.GetDisplayAvgMs(key))}  max {FormatMs(timings.GetDisplayMaxMs(key))}{selfScope}{ownerText}";
				}
				else
				{
					cachedLabels[i] = $" {displayName}  {FormatMs(timings.GetDisplayCurrentMs(key))}  calls {calls}  avg {FormatMs(timings.GetDisplayAvgMs(key))}  max {FormatMs(timings.GetDisplayMaxMs(key))}{allocationText}{selfScope}{ownerText}";
				}
			}
		}

		private static string FormatMs(double value)
		{
			return value < 0.005 ? "<0.005ms" : value.ToString("F2") + "ms";
		}

		private void EnsureStyles()
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Expected O, but got Unknown
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			//IL_003e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0043: Unknown result type (might be due to invalid IL or missing references)
			//IL_004b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0052: Unknown result type (might be due to invalid IL or missing references)
			//IL_0058: Unknown result type (might be due to invalid IL or missing references)
			//IL_0067: Expected O, but got Unknown
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_0077: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			//IL_008d: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b1: Expected O, but got Unknown
			if (!stylesInit)
			{
				barTex = new Texture2D(1, 1);
				barTex.SetPixel(0, 0, Color.white);
				barTex.Apply();
				GUIStyle val = new GUIStyle(GUI.skin.label)
				{
					fontSize = 11,
					richText = true
				};
				val.normal.textColor = Color.white;
				labelStyle = val;
				GUIStyle val2 = new GUIStyle(GUI.skin.label)
				{
					fontSize = 12,
					richText = true,
					fontStyle = (FontStyle)1
				};
				val2.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
				headerStyle = val2;
				stylesInit = true;
			}
		}
	}
}
