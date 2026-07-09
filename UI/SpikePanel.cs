using System;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.UI
{
	public sealed class SpikePanel
	{
		private const int TOP_CONTRIBUTORS = 3;

		private GUIStyle headerStyle;

		private GUIStyle labelStyle;

		private GUIStyle spikeStyle;

		private bool stylesInit;

		private float displayTimer;

		private int displaySpikesPerMin;

		private SpikeEvent? displayLastSpike;

		private float displaySpikeAge;

		private readonly TimingKey[] topKeys = new TimingKey[3];

		private readonly double[] topMs = new double[3];

		public void Update()
		{
			displayTimer += Time.unscaledDeltaTime;
			if (!(displayTimer < 0.25f))
			{
				displayTimer = 0f;
				displaySpikesPerMin = SpikeTracker.SpikesPerMinute;
				displayLastSpike = SpikeTracker.GetLastSpike();
				if (displayLastSpike.HasValue)
				{
					displaySpikeAge = Time.realtimeSinceStartup - displayLastSpike.Value.WallTime;
				}
			}
		}

		public void Draw()
		{
			EnsureStyles();
			GUILayout.Label($"<b>Spikes</b>  {displaySpikesPerMin}/min  (threshold: {SpikeTracker.Threshold:F0}ms)", headerStyle, Array.Empty<GUILayoutOption>());
			if (!displayLastSpike.HasValue)
			{
				GUILayout.Label("  No spikes detected", labelStyle, Array.Empty<GUILayoutOption>());
				return;
			}
			SpikeEvent value = displayLastSpike.Value;
			string text = (value.Gen2GC ? "  <color=#ff5555>[GC]</color>" : "");
			string text2 = FormatAge(displaySpikeAge);
			GUILayout.Label($"  Last spike: {text2} ago — <color=#ff8844>{value.TotalMs:F1}ms</color> (wall: {value.WallClockCycleMs:F1}ms){text}", spikeStyle, Array.Empty<GUILayoutOption>());
			double num = 0.0;
			for (int i = 0; i < 33; i++)
			{
				if (!IsWrapper((TimingKey)i))
				{
					num += value.SystemMs[i];
				}
			}
			double num2 = value.TotalMs - num;
			if (num2 > 0.5)
			{
				double num3 = ((value.TotalMs > 0.01) ? (num2 / value.TotalMs * 100.0) : 0.0);
				GUILayout.Label($"    <color=#ff5555>Unaccounted (GC/OS): {num2:F1}ms ({num3:F0}%)</color>", labelStyle, Array.Empty<GUILayoutOption>());
			}
			double interFrameGapMs = value.InterFrameGapMs;
			double num4 = value.TotalMs - interFrameGapMs;
			string text3 = ((!value.Gen2GC) ? "none" : (value.GCDuringGameLogic ? "during game logic" : "inter-frame"));
			GUILayout.Label($"    Inter-frame (render/vsync): <color=#88aaff>{interFrameGapMs:F1}ms</color>", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"    In-frame game logic: <color=#ffcc44>{num4:F1}ms</color>", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("    GC location: <color=#cc88ff>" + text3 + "</color>", labelStyle, Array.Empty<GUILayoutOption>());
			if (value.PhaseMs != null)
			{
				DrawPhaseBreakdown(value);
			}
			int topContributors = SpikeTracker.GetTopContributors(value, topKeys, topMs, 3);
			for (int j = 0; j < topContributors; j++)
			{
				double num5 = ((value.TotalMs > 0.01) ? (topMs[j] / value.TotalMs * 100.0) : 0.0);
				string displayName = FrameTimings.GetDisplayName(topKeys[j]);
				string modLabel = ModDetector.GetModLabel(topKeys[j]);
				string text4 = ((modLabel != null) ? (" <color=#888888>[" + modLabel + "]</color>") : "");
				double num6 = ((value.AllocKB != null) ? value.AllocKB[(int)topKeys[j]] : 0.0);
				string text5 = ((num6 >= 1.0) ? $" ~{num6:F0}KB" : "");
				GUILayout.Label($"    {displayName}  {topMs[j]:F1}ms ({num5:F0}%){text5}{text4}", labelStyle, Array.Empty<GUILayoutOption>());
			}
			DrawAttributionRows(value);
		}

		private static bool IsWrapper(TimingKey k)
		{
			if (k != TimingKey.GameUpdate && k != TimingKey.GameLateUpdate && k != TimingKey.BrainAdvance && k != TimingKey.SMRender && k != TimingKey.SMRenderEveryTick && k != TimingKey.GlobalLateUpdate)
			{
				return k == TimingKey.KCompSpawnUpdate;
			}
			return true;
		}

		private void DrawPhaseBreakdown(SpikeEvent spike)
		{
			int num = 10;
			double num2 = 0.0;
			int num3 = -1;
			for (int i = 0; i < num; i++)
			{
				if (spike.PhaseMs[i] > num2)
				{
					num2 = spike.PhaseMs[i];
					num3 = i;
				}
			}
			GUILayout.Label("    <color=#aaaaaa>Phase breakdown:</color>", labelStyle, Array.Empty<GUILayoutOption>());
			for (int j = 0; j < num; j++)
			{
				double num4 = spike.PhaseMs[j];
				if (!(num4 < 0.5))
				{
					string phaseName = PlayerLoopTimings.GetPhaseName((LoopPhase)j);
					string text = ((j == num3) ? "#ff5555" : "#cccccc");
					string text2 = ((j == num3) ? " ←" : "");
					GUILayout.Label($"      <color={text}>{phaseName,-18} {num4,7:F1}ms{text2}</color>", labelStyle, Array.Empty<GUILayoutOption>());
				}
			}
		}

		private void DrawAttributionRows(SpikeEvent spike)
		{
			string spikeAttribution = ModDetector.GetSpikeAttribution(spike);
			GUILayout.Label("    <color=#aaaaaa>Attribution leads:</color>", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("      Harmony patches: " + FormatLead(spikeAttribution), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("      Bulk Update methods: " + FormatLead(spike.BulkTop5), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("      Bulk Update owners: " + FormatLead(spike.BulkOwners), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"      Coroutines: {spike.CoroutineTotal} starts  {FormatLead(spike.CoroutineTop5)}", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("      Custom timings: " + FormatLead(spike.CustomTimingTop5), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("      Custom counters: " + FormatLead(spike.CustomCounterTop5), labelStyle, Array.Empty<GUILayoutOption>());
		}

		private static string FormatLead(string value)
		{
			if (!string.IsNullOrEmpty(value))
			{
				return value;
			}
			return "(none)";
		}

		private static string FormatAge(float seconds)
		{
			if (seconds < 60f)
			{
				return $"{seconds:F0}s";
			}
			return $"{seconds / 60f:F1}m";
		}

		private void EnsureStyles()
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			//IL_0053: Expected O, but got Unknown
			//IL_005e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0063: Unknown result type (might be due to invalid IL or missing references)
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_0079: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Unknown result type (might be due to invalid IL or missing references)
			//IL_008e: Expected O, but got Unknown
			//IL_0099: Unknown result type (might be due to invalid IL or missing references)
			//IL_009e: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d1: Expected O, but got Unknown
			if (!stylesInit)
			{
				GUIStyle val = new GUIStyle(GUI.skin.label)
				{
					fontSize = 12,
					richText = true,
					fontStyle = (FontStyle)1
				};
				val.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
				headerStyle = val;
				GUIStyle val2 = new GUIStyle(GUI.skin.label)
				{
					fontSize = 11,
					richText = true,
					wordWrap = true
				};
				val2.normal.textColor = Color.white;
				labelStyle = val2;
				GUIStyle val3 = new GUIStyle(GUI.skin.label)
				{
					fontSize = 11,
					richText = true
				};
				val3.normal.textColor = new Color(1f, 0.8f, 0.2f);
				spikeStyle = val3;
				stylesInit = true;
			}
		}
	}
}
