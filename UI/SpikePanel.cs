using System;
using System.Collections.Generic;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.UI
{
	public sealed class SpikePanel
	{
		private const int TopContributorCount = 3;

		private GUIStyle headerStyle;

		private GUIStyle labelStyle;

		private GUIStyle spikeStyle;

		private bool stylesInit;

		private float displayTimer = 0.25f;

		private string cachedHeaderText = string.Empty;

		private string cachedLastSpikeText;

		private readonly List<string> cachedDetailLines = new List<string>(32);

		private readonly TimingKey[] topKeys = new TimingKey[TopContributorCount];

		private readonly double[] topMs = new double[TopContributorCount];

		public void Update()
		{
			displayTimer += Time.unscaledDeltaTime;
			if (displayTimer >= 0.25f)
			{
				RefreshDisplay();
			}
		}

		public void Draw()
		{
			EnsureStyles();
			if (string.IsNullOrEmpty(cachedHeaderText))
			{
				RefreshDisplay();
			}
			GUILayout.Label(cachedHeaderText, headerStyle, Array.Empty<GUILayoutOption>());
			if (!string.IsNullOrEmpty(cachedLastSpikeText))
			{
				GUILayout.Label(cachedLastSpikeText, spikeStyle, Array.Empty<GUILayoutOption>());
			}
			for (int i = 0; i < cachedDetailLines.Count; i++)
			{
				GUILayout.Label(cachedDetailLines[i], labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void RefreshDisplay()
		{
			displayTimer = 0f;
			cachedHeaderText = $"<b>Spikes</b>  {SpikeTracker.SpikesPerMinute}/min  (threshold: {SpikeTracker.Threshold:F0}ms)";
			cachedLastSpikeText = null;
			cachedDetailLines.Clear();
			SpikeEvent? lastSpike = SpikeTracker.GetLastSpike();
			if (!lastSpike.HasValue)
			{
				cachedDetailLines.Add("  No spikes detected");
				return;
			}

			SpikeEvent spike = lastSpike.Value;
			float age = Time.realtimeSinceStartup - spike.WallTime;
			string gcMarker = spike.CollectionCountDeltasAvailable && spike.Gen2CollectionCountDelta > 0
				? "  <color=#ff5555>[Gen2 count +]</color>" : string.Empty;
			cachedLastSpikeText = $"  Last spike: {FormatAge(age)} ago - <color=#ff8844>{spike.TotalMs:F1}ms</color> (Unity delta: {spike.UnityUnscaledDeltaMs:F1}ms){gcMarker}";
			if (SpikeAnalysis.TryGetUnaccountedMs(spike, out double unaccountedMs) && unaccountedMs > 0.5)
			{
				double percentage = spike.TotalMs > 0.01 ? unaccountedMs / spike.TotalMs * 100.0 : 0.0;
				cachedDetailLines.Add($"    <color=#ff5555>Frame interval outside measured top-level PlayerLoop phases: {unaccountedMs:F1}ms ({percentage:F0}%)</color>");
				cachedDetailLines.Add("      Includes waits, frame limiting, render/present, native work, OS scheduling, and unmeasured callbacks.");
			}

			cachedDetailLines.Add("    GC collection-count deltas at frame sample: " + (spike.CollectionCountDeltasAvailable
				? $"{spike.Gen0CollectionCountDelta}/{spike.Gen1CollectionCountDelta}/{spike.Gen2CollectionCountDelta}" : "unavailable"));
			string gameUpdateGap = spike.GameUpdateGapAvailable ? $"<color=#88aaff>{spike.GameUpdateGapMs:F1}ms</color> (not additive to frame cycle)" : "n/a";
			cachedDetailLines.Add("    Prior Game.LateUpdate end to Game.Update start: " + gameUpdateGap);
			cachedDetailLines.Add("    Gen2 count delta from Game.Update start to frame sample: <color=#cc88ff>" +
				(spike.Gen2CollectionCountWindowAvailable ? spike.Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample.ToString() : "unavailable") + "</color>");
			AppendPhaseBreakdown(spike);

			int contributorCount = SpikeTracker.GetTopContributors(spike, topKeys, topMs, TopContributorCount);
			for (int i = 0; i < contributorCount; i++)
			{
				double percentage = spike.TotalMs > 0.01 ? topMs[i] / spike.TotalMs * 100.0 : 0.0;
				string modLabel = ModDetector.GetModLabel(topKeys[i]);
				string ownerText = modLabel == null ? string.Empty : " <color=#888888>[" + modLabel + "]</color>";
				int keyIndex = (int)topKeys[i];
				bool allocationAvailable = spike.AllocationKeyAvailable != null && keyIndex < spike.AllocationKeyAvailable.Length && spike.AllocationKeyAvailable[keyIndex];
				double allocationKB = allocationAvailable && spike.AllocKB != null ? spike.AllocKB[keyIndex] : 0.0;
				string allocationText = allocationAvailable && allocationKB >= 1.0 ? $" ~{allocationKB:F0}KB" : string.Empty;
				string selfScope = topKeys[i] == TimingKey.OniProfilerSelf ? " <color=#aaaaaa>[prior-frame scoped sample, not exact spike cost]</color>" : string.Empty;
				cachedDetailLines.Add($"    {FrameTimings.GetDisplayName(topKeys[i])}  {topMs[i]:F1}ms ({percentage:F0}%){allocationText}{selfScope}{ownerText}");
			}

			string harmonyAttribution = spike.HarmonyPatchOwners;
			cachedDetailLines.Add("    <color=#aaaaaa>Attribution leads:</color>");
			cachedDetailLines.Add("      Harmony patches: " + FormatLead(harmonyAttribution));
			cachedDetailLines.Add($"      Bulk Update observed/dropped calls: {(spike.BulkAttributionAvailable ? spike.BulkObservedCalls + "/" + spike.BulkDroppedCalls : "n/a")}");
			cachedDetailLines.Add("      Bulk Update methods: " + FormatLead(spike.BulkTop5, spike.BulkAttributionAvailable));
			cachedDetailLines.Add("      Bulk Update owners: " + FormatLead(spike.BulkOwners, spike.BulkAttributionAvailable));
			string coroutineCount = spike.CoroutineAttributionAvailable ? spike.CoroutineTotal + "/" + spike.CoroutineDroppedStarts : "n/a";
			cachedDetailLines.Add($"      StartCoroutine observed/dropped: {coroutineCount}  {FormatLead(spike.CoroutineTop5, spike.CoroutineAttributionAvailable)}");
			cachedDetailLines.Add($"      Custom timings observed/dropped: {spike.CustomTimingObserved}/{spike.CustomTimingDropped}  {FormatLead(spike.CustomTimingTop5)}");
			cachedDetailLines.Add($"      Custom counters observed/dropped: {spike.CustomCounterObserved}/{spike.CustomCounterDropped}  {FormatLead(spike.CustomCounterTop5)}");
			if (spike.BulkDroppedCalls > 0 || spike.CoroutineDroppedStarts > 0 || spike.CustomTimingDropped > 0 || spike.CustomCounterDropped > 0)
			{
				cachedDetailLines.Add("      <color=#ffcc55>Attribution was dropped on this frame; top lists are incomplete.</color>");
			}
		}

		private void AppendPhaseBreakdown(SpikeEvent spike)
		{
			if (spike.PhaseMs == null)
			{
				return;
			}
			int phaseCount = Math.Min((int)LoopPhase.COUNT, spike.PhaseMs.Length);
			double largestMs = 0.0;
			int largestIndex = -1;
			for (int i = 0; i < phaseCount; i++)
			{
				bool observed = spike.PhaseObserved != null && i < spike.PhaseObserved.Length && spike.PhaseObserved[i];
				if (observed && spike.PhaseMs[i] > largestMs)
				{
					largestMs = spike.PhaseMs[i];
					largestIndex = i;
				}
			}
			cachedDetailLines.Add("    <color=#aaaaaa>Phase breakdown:</color>");
			for (int i = 0; i < phaseCount; i++)
			{
				bool available = spike.PhaseObserved != null && i < spike.PhaseObserved.Length && spike.PhaseObserved[i];
				double phaseMs = spike.PhaseMs[i];
				if (available && phaseMs >= 0.5)
				{
					string color = i == largestIndex ? "#ff5555" : "#cccccc";
					string marker = i == largestIndex ? " *" : string.Empty;
					cachedDetailLines.Add($"      <color={color}>{PlayerLoopTimings.GetPhaseName((LoopPhase)i),-18} {phaseMs,7:F1}ms{marker}</color>");
				}
			}
		}

		private static string FormatLead(string value)
		{
			return string.IsNullOrEmpty(value) ? "(none)" : value;
		}

		private static string FormatLead(string value, bool available)
		{
			return available ? FormatLead(value) : "(disabled)";
		}

		private static string FormatAge(float seconds)
		{
			return seconds < 60f ? $"{seconds:F0}s" : $"{seconds / 60f:F1}m";
		}

		private void EnsureStyles()
		{
			if (stylesInit)
			{
				return;
			}
			headerStyle = new GUIStyle(GUI.skin.label)
			{
				fontSize = 12,
				richText = true,
				fontStyle = FontStyle.Bold
			};
			headerStyle.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
			labelStyle = new GUIStyle(GUI.skin.label)
			{
				fontSize = 11,
				richText = true,
				wordWrap = true
			};
			labelStyle.normal.textColor = Color.white;
			spikeStyle = new GUIStyle(GUI.skin.label)
			{
				fontSize = 11,
				richText = true
			};
			spikeStyle.normal.textColor = new Color(1f, 0.8f, 0.2f);
			stylesInit = true;
		}
	}
}
