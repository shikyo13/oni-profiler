using System;
using OniProfiler.Census;
using OniProfiler.Config;
using OniProfiler.Memory;
using OniProfiler.Timing;
using PeterHan.PLib.Options;
using UnityEngine;

namespace OniProfiler.UI
{
	public sealed class AlertPanel
	{
		private static readonly Color AmberColor = new Color(1f, 0.8f, 0.2f);

		private static readonly Color RedColor = new Color(1f, 0.3f, 0.3f);

		private static readonly Color NormalColor = new Color(0.7f, 0.7f, 0.7f);

		private GUIStyle alertStyle;

		private bool styleInit;

		private OniProfilerOptions cachedOpts;

		public OniProfilerOptions RefreshOptions()
		{
			cachedOpts = POptions.ReadSettings<OniProfilerOptions>() ?? new OniProfilerOptions();
			return cachedOpts;
		}

		public void Draw(FrameTimings timings, EntityCensusData census)
		{
			//IL_0051: Unknown result type (might be due to invalid IL or missing references)
			//IL_0082: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
			//IL_00de: Unknown result type (might be due to invalid IL or missing references)
			//IL_010e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0165: Unknown result type (might be due to invalid IL or missing references)
			//IL_017e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0141: Unknown result type (might be due to invalid IL or missing references)
			EnsureStyle();
			OniProfilerOptions oniProfilerOptions = cachedOpts ?? (cachedOpts = new OniProfilerOptions());
			GCData current = GCMonitor.Current;
			bool hasAlert = false;
			bool hasUnavailableCheck = false;
			GUILayout.Label("<b>Alerts</b>", alertStyle, Array.Empty<GUILayoutOption>());
			double displayCurrentMs = timings.GetDisplayFrameCycleMs();
			if (timings.GetDisplayFps() <= 0.0)
			{
				DrawUnavailable("Frame time alert not evaluated: no completed display sample");
				hasUnavailableCheck = true;
			}
			else if (displayCurrentMs > (double)oniProfilerOptions.FrameTimeAlertMs)
			{
				DrawAlert(RedColor, $"Frame time: {displayCurrentMs:F1}ms - exceeded the configured threshold; inspect the latest spike");
				hasAlert = true;
			}
			if (!TimingPatchManager.IsTimingKeyAvailable(TimingKey.Sim200ms))
			{
				DrawUnavailable("Sim tick alert unavailable: " + (TimingPatchManager.GetTimingKeyUnavailableReason(TimingKey.Sim200ms) ?? "timing probe unavailable"));
				hasUnavailableCheck = true;
			}
			else if (timings.GetDisplayCallCount(TimingKey.Sim200ms) == 0)
			{
				DrawUnavailable("Sim tick alert not evaluated: timing was idle/unobserved");
				hasUnavailableCheck = true;
			}
			else if (timings.GetDisplayCurrentMs(TimingKey.Sim200ms) > (double)oniProfilerOptions.SimTickAlertMs)
			{
				DrawAlert(AmberColor, $"Sim tick: {timings.GetDisplayCurrentMs(TimingKey.Sim200ms):F1}ms - simulation tick exceeded the configured threshold");
				hasAlert = true;
			}
			if (census.PickupableCount < 0)
			{
				DrawUnavailable("Pickupable alert not evaluated: entity census unavailable");
				hasUnavailableCheck = true;
			}
			else if (census.PickupableCount > oniProfilerOptions.DebrisCountAlert)
			{
				DrawAlert(AmberColor, $"Pickupables: {census.PickupableCount} - high component count increases update, save, and memory pressure");
				hasAlert = true;
			}
			if (census.JetSuitCount < 0)
			{
				DrawUnavailable("Jet Suit alert not evaluated: entity census unavailable");
				hasUnavailableCheck = true;
			}
			else if (census.JetSuitCount > oniProfilerOptions.JetSuitAlert)
			{
				DrawAlert(AmberColor, $"Jet Suit flyers: {census.JetSuitCount} - can increase pathfinding work");
				hasAlert = true;
			}
			if (census.NonDupeBrainCount < 0)
			{
				DrawUnavailable("Non-dupe brain alert not evaluated: entity census unavailable");
				hasUnavailableCheck = true;
			}
			else if (census.NonDupeBrainCount > oniProfilerOptions.CritterCountAlert)
			{
				DrawAlert(AmberColor, $"Non-dupe brains: {census.NonDupeBrainCount} - includes critters and other AI actors");
				hasAlert = true;
			}
			if (oniProfilerOptions.Gen2GCAlert && !current.CollectionCountDeltasAvailable)
			{
				DrawUnavailable("Gen2 collection-count alert not evaluated: counter sample unavailable");
				hasUnavailableCheck = true;
			}
			else if (oniProfilerOptions.Gen2GCAlert && current.Gen2CollectionCountDelta > 0)
			{
				DrawAlert(RedColor, $"Gen2 collection count increased by {current.Gen2CollectionCountDelta} at the latest frame sample");
				hasAlert = true;
			}
			if (!hasAlert && !hasUnavailableCheck)
			{
				GUI.contentColor = NormalColor;
				GUILayout.Label("  No alerts", Array.Empty<GUILayoutOption>());
				GUI.contentColor = Color.white;
			}
		}

		private void DrawUnavailable(string message)
		{
			GUI.contentColor = NormalColor;
			GUILayout.Label("  " + message, alertStyle, Array.Empty<GUILayoutOption>());
			GUI.contentColor = Color.white;
		}

		private void DrawAlert(Color color, string message)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			GUI.contentColor = color;
			GUILayout.Label("  ● " + message, alertStyle, Array.Empty<GUILayoutOption>());
			GUI.contentColor = Color.white;
		}

		private void EnsureStyle()
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0035: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Expected O, but got Unknown
			if (!styleInit)
			{
				GUIStyle val = new GUIStyle(GUI.skin.label)
				{
					fontSize = 11,
					richText = true,
					wordWrap = true
				};
				val.normal.textColor = Color.white;
				alertStyle = val;
				styleInit = true;
			}
		}
	}
}
