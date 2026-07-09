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

		public void RefreshOptions()
		{
			cachedOpts = POptions.ReadSettings<OniProfilerOptions>() ?? new OniProfilerOptions();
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
			bool flag = false;
			GUILayout.Label("<b>Alerts</b>", alertStyle, Array.Empty<GUILayoutOption>());
			double displayCurrentMs = timings.GetDisplayCurrentMs(TimingKey.GameUpdate);
			if (displayCurrentMs > (double)oniProfilerOptions.FrameTimeAlertMs)
			{
				DrawAlert(RedColor, $"Frame time: {displayCurrentMs:F1}ms — consider reducing entities or enabling Fast Track");
				flag = true;
			}
			double displayCurrentMs2 = timings.GetDisplayCurrentMs(TimingKey.Sim200ms);
			if (displayCurrentMs2 > (double)oniProfilerOptions.SimTickAlertMs)
			{
				DrawAlert(AmberColor, $"Sim tick: {displayCurrentMs2:F1}ms — simulation tick exceeding budget");
				flag = true;
			}
			if (census.DebrisCount > oniProfilerOptions.DebrisCountAlert)
			{
				DrawAlert(AmberColor, $"Debris: {census.DebrisCount} — high count increases pathfinding load");
				flag = true;
			}
			if (census.JetSuitCount > oniProfilerOptions.JetSuitAlert)
			{
				DrawAlert(AmberColor, $"Jet Suits: {census.JetSuitCount} flyers — doubles pathfinding cost");
				flag = true;
			}
			if (census.CritterCount > oniProfilerOptions.CritterCountAlert)
			{
				DrawAlert(AmberColor, $"Critters: {census.CritterCount} — consider culling");
				flag = true;
			}
			if (oniProfilerOptions.Gen2GCAlert && current.Gen2Delta > 0)
			{
				DrawAlert(RedColor, $"Gen2 GC detected — major stutter ({current.Gen2Delta} collections this frame)");
				flag = true;
			}
			if (!flag)
			{
				GUI.contentColor = NormalColor;
				GUILayout.Label("  No alerts", Array.Empty<GUILayoutOption>());
				GUI.contentColor = Color.white;
			}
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
