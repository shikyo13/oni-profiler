using System;
using System.Diagnostics;
using OniProfiler.Census;
using OniProfiler.Memory;
using OniProfiler.Recording;
using OniProfiler.Reporting;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.UI
{
	public sealed class ProfilerOverlay : MonoBehaviour
	{
		private const float WindowDefaultWidth = 720f;

		private const float WindowDefaultHeight = 900f;

		private const float WindowMinWidth = 560f;

		private const float WindowMinHeight = 420f;

		private const float WindowMargin = 10f;

		private const float ResizeHandleSize = 18f;

		private const string PrefWindowWidth = "OniProfiler.WindowWidth";

		private const string PrefWindowHeight = "OniProfiler.WindowHeight";

		private static readonly GUIContent ReportContent = new GUIContent("Report", "Write a report now with current profiler state, latest capture artifacts, active mods, and attribution leads.");

		private static readonly GUIContent SixtySecondContent = new GUIContent("60s", "Start a bounded 60-second capture that stops itself and writes CSV, spike CSV, report, and analysis files.");

		private static readonly GUIContent ValidateContent = new GUIContent("Validate", "Run the controlled validation capture. Temporarily enables deep probes and checks the synthetic validation mod results.");

		private static readonly GUIContent RecordContent = new GUIContent("Record", "Start manual CSV recording. Use Stop when you have captured the interval you want to inspect.");

		private static readonly GUIContent StopContent = new GUIContent("Stop", "Stop the active recording. Timed captures write reports automatically when they stop.");

		private static readonly GUIContent BulkUpdateContent = new GUIContent("Bulk Update", "Attribute MonoBehaviour.Update time to method and assembly owners. Useful for mod leads, but adds measurable overhead.");

		private static readonly GUIContent CoroutinesContent = new GUIContent("Coroutines", "Track StartCoroutine calls by IEnumerator method name. Enable only during short diagnostic captures.");

		private static readonly GUIContent AllocationsContent = new GUIContent("Allocations", "Record per-system allocation deltas in the CSV. Useful for GC leads, but can increase profiler overhead.");

		private static readonly GUIContent LoopDumpContent = new GUIContent("Loop Dump", "Write the Unity PlayerLoop tree to log and file when probes are applied. Use for debugging instrumentation layout.");

		private static readonly GUIContent ResizeHandleContent = new GUIContent("", "Drag to resize the profiler window.");

		private TimingBarRenderer barRenderer;

		private AlertPanel alertPanel;

		private SpikePanel spikePanel;

		private Rect windowRect = new Rect(10f, 10f, 720f, 900f);

		private Vector2 scrollPosition;

		private bool isResizing;

		private Vector2 resizeStartMouse;

		private Vector2 resizeStartSize;

		private GUIStyle windowStyle;

		private GUIStyle sectionStyle;

		private GUIStyle labelStyle;

		private GUIStyle tooltipStyle;

		private Texture2D windowBgTex;

		private Texture2D resizeHandleTex;

		private TimingPatchManager.ProbeSettings probeSettingsBeforeValidation;

		private bool restoreProbeSettingsAfterValidation;

		private bool pendingProbeSettingsRestore;

		private bool gameInputBlocked;

		private static long lastFrameEndTs;

		private static readonly double ticksToMs = 1000.0 / (double)Stopwatch.Frequency;

		private GUIStyle recordBtnStyle;

		public static ProfilerOverlay Instance { get; private set; }

		public bool IsVisible { get; private set; }

		private void OnEnable()
		{
			//IL_002a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0034: Expected O, but got Unknown
			//IL_0050: Unknown result type (might be due to invalid IL or missing references)
			Instance = this;
			barRenderer = new TimingBarRenderer();
			alertPanel = new AlertPanel();
			spikePanel = new SpikePanel();
			windowBgTex = new Texture2D(1, 1);
			windowBgTex.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.08f, 0.88f));
			windowBgTex.Apply();
			LoadWindowSize();
			DataRecorder.RecordingStopped += OnRecordingStopped;
		}

		private void OnDisable()
		{
			if (IsVisible)
			{
				Hide();
			}
			DataRecorder.RecordingStopped -= OnRecordingStopped;
			Instance = null;
		}

		private void Update()
		{
			if (pendingProbeSettingsRestore && !DataRecorder.IsRecording)
			{
				RestoreProbeSettingsAfterValidation();
			}
			if (Input.GetKeyDown((KeyCode)96))
			{
				if (IsVisible)
				{
					Hide();
				}
				else
				{
					Show();
				}
			}
			if (IsVisible)
			{
				SetGameInputBlocked(blocked: true);
				spikePanel.Update();
			}
		}

		internal static void OnFrameEnd()
		{
		if ((UnityEngine.Object)(object)Instance == (UnityEngine.Object)null || !Instance.IsVisible)
			{
				return;
			}
			long timestamp = Stopwatch.GetTimestamp();
			try
			{
				long timestamp2 = Stopwatch.GetTimestamp();
				double num = ((lastFrameEndTs > 0) ? ((double)(timestamp2 - lastFrameEndTs) * ticksToMs) : ((double)Time.unscaledDeltaTime * 1000.0));
				lastFrameEndTs = timestamp2;
				double wallClockMs = (double)Time.unscaledDeltaTime * 1000.0;
				float deltaTime = (float)(num / 1000.0);
				FrameTimings.Instance.RecordFrameEnd();
				BulkUpdateTimings.CommitFrame();
				CoroutineTimings.CommitFrame();
				CustomMarkerTimings.CommitFrame();
				PlayerLoopTimings.CommitFrame();
				GCMonitor.Update();
				SpikeTracker.CheckFrame(num, wallClockMs);
				EntityCensus.Update();
				DataRecorder.RecordFrame(deltaTime);
				if (DataRecorder.IsRecording)
				{
					DataRecorder.Tick(deltaTime);
				}
			}
			finally
			{
				RecordSelfOverhead(timestamp);
			}
		}

		private void Show()
		{
			IsVisible = true;
			LoadWindowSize();
			SetGameInputBlocked(blocked: true);
			PlayerLoopTimings.SetFrameEndCallback(OnFrameEnd);
			TimingPatchManager.ApplyPatches();
			ModDetector.Scan();
			alertPanel.RefreshOptions();
			ResetRuntimeData();
		}

		private void ResetRuntimeData()
		{
			lastFrameEndTs = 0L;
			SpikeTracker.Reset();
			SpikeTracker.RefreshThreshold();
			FrameTimings.Instance.Reset();
			CustomMarkerTimings.Reset();
			BulkUpdateTimings.Reset();
			CoroutineTimings.Reset();
		}

		private void Hide()
		{
			if (DataRecorder.IsRecording)
			{
				DataRecorder.StopRecording();
			}
			if (pendingProbeSettingsRestore)
			{
				RestoreProbeSettingsAfterValidation();
			}
			IsVisible = false;
			SetGameInputBlocked(blocked: false);
			PlayerLoopTimings.SetFrameEndCallback(null);
			TimingPatchManager.RemovePatches();
		}

		private void OnGUI()
		{
			//IL_0042: Unknown result type (might be due to invalid IL or missing references)
			//IL_004e: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Expected O, but got Unknown
			//IL_007a: Unknown result type (might be due to invalid IL or missing references)
			//IL_007f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			//IL_008b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0090: Unknown result type (might be due to invalid IL or missing references)
			if (!IsVisible)
			{
				return;
			}
			long timestamp = Stopwatch.GetTimestamp();
			try
			{
				EnsureStyles();
				NormalizeWindowRect();
				Rect drawnRect = GUILayout.Window("OniProfiler".GetHashCode(), windowRect, new GUI.WindowFunction(DrawWindow), "OniProfiler", windowStyle, (GUILayoutOption[])(object)new GUILayoutOption[2]
				{
					GUILayout.Width(windowRect.width),
					GUILayout.Height(windowRect.height)
				});
				drawnRect.width = windowRect.width;
				drawnRect.height = windowRect.height;
				windowRect = drawnRect;
				NormalizeWindowRect();
				windowRect = ClampToScreen(windowRect);
				ConsumeMouseEventsInsideWindow();
			}
			finally
			{
				RecordSelfOverhead(timestamp);
			}
		}

		private static void RecordSelfOverhead(long selfStart)
		{
			FrameTimings.Instance.StopTiming(TimingKey.OniProfilerSelf, selfStart);
		}

		private void DrawWindow(int id)
		{
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_002d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0032: Unknown result type (might be due to invalid IL or missing references)
			FrameTimings instance = FrameTimings.Instance;
			EntityCensusData current = EntityCensus.Current;
			DrawHeader(instance);
			DrawProbeControls();
			DrawTooltip();
			scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, true, Array.Empty<GUILayoutOption>());
			GUILayout.Space(4f);
			DrawRecordedStats(instance);
			GUILayout.Space(4f);
			barRenderer.Draw(instance, showAllKeys: true);
			GUILayout.Space(4f);
			DrawCensus(current);
			GUILayout.Space(4f);
			DrawMemory();
			GUILayout.Space(4f);
			DrawLoopPhases();
			GUILayout.Space(4f);
			DrawLiveAttribution();
			GUILayout.Space(4f);
			spikePanel.Draw();
			GUILayout.Space(4f);
			alertPanel.Draw(instance, current);
			GUILayout.Space(ResizeHandleSize + 2f);
			GUILayout.EndScrollView();
			DrawResizeHandle();
			GUI.DragWindow(new Rect(0f, 0f, Mathf.Max(0f, windowRect.width - ResizeHandleSize - 6f), 22f));
		}

		private void DrawHeader(FrameTimings timings)
		{
			//IL_004a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0059: Expected O, but got Unknown
			//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
			//IL_00cb: Expected O, but got Unknown
			//IL_00de: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e8: Expected O, but got Unknown
			//IL_0102: Unknown result type (might be due to invalid IL or missing references)
			GUILayout.BeginHorizontal(Array.Empty<GUILayoutOption>());
			double displayCurrentMs = timings.GetDisplayCurrentMs(TimingKey.GameUpdate);
			double displayFps = timings.GetDisplayFps();
			object arg = displayCurrentMs;
			object arg2 = displayFps;
			GameClock instance = GameClock.Instance;
			GUILayout.Label(new GUIContent($"Frame: {arg:F1}ms | FPS: {arg2:F0} | Cycle: {((instance != null) ? instance.GetCycle() : 0)}", "Live display values. CSV recording also writes frame min/max, every timing key, census, memory, GC, and attribution columns."), Array.Empty<GUILayoutOption>());
			GUILayout.FlexibleSpace();
			if (GUILayout.Button(ReportContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(64f) }))
			{
				AttributionReporter.WriteReport();
			}
			if (DataRecorder.IsRecording)
			{
				if (DataRecorder.IsTimedCapture)
				{
					GUILayout.Label(new GUIContent($"{DataRecorder.TimedCaptureRemainingSeconds:F0}s", "Seconds remaining before this timed capture stops and writes reports."), (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(36f) });
				}
				if (recordBtnStyle == null)
				{
					recordBtnStyle = new GUIStyle(GUI.skin.button);
					recordBtnStyle.normal.textColor = new Color(1f, 0.3f, 0.3f);
				}
				if (GUILayout.Button(StopContent, recordBtnStyle, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(60f) }))
				{
					DataRecorder.StopRecording();
				}
			}
			else
			{
				if (GUILayout.Button(SixtySecondContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(48f) }))
				{
					DataRecorder.StartTimedCapture();
				}
				if (GUILayout.Button(ValidateContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(72f) }))
				{
					StartControlledValidationCapture();
				}
				if (GUILayout.Button(RecordContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(64f) }))
				{
					DataRecorder.StartRecording();
				}
			}
			GUILayout.EndHorizontal();
		}

		private void StartControlledValidationCapture()
		{
			probeSettingsBeforeValidation = TimingPatchManager.CurrentProbeSettings;
			restoreProbeSettingsAfterValidation = true;
			TimingPatchManager.ProbeSettings settings = probeSettingsBeforeValidation;
			settings.EnableBulkUpdateAttribution = true;
			settings.EnableCoroutineAttribution = true;
			settings.EnablePerSystemAllocationTracking = true;
			TimingPatchManager.SetProbeSettings(settings, OnFrameEnd);
			ModDetector.Scan();
			ResetRuntimeData();
			DataRecorder.StartValidationCapture();
			if (!DataRecorder.IsRecording)
			{
				pendingProbeSettingsRestore = true;
				RestoreProbeSettingsAfterValidation();
			}
		}

		private void OnRecordingStopped(bool wasValidationCapture)
		{
			if (wasValidationCapture && restoreProbeSettingsAfterValidation)
			{
				pendingProbeSettingsRestore = true;
			}
		}

		private void RestoreProbeSettingsAfterValidation()
		{
			pendingProbeSettingsRestore = false;
			if (restoreProbeSettingsAfterValidation)
			{
				restoreProbeSettingsAfterValidation = false;
				if (TimingPatchManager.SetProbeSettings(probeSettingsBeforeValidation, OnFrameEnd) && IsVisible)
				{
					ModDetector.Scan();
					ResetRuntimeData();
				}
			}
		}

		private void DrawProbeControls()
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Expected O, but got Unknown
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			bool flag = false;
			GUILayout.BeginHorizontal(Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent("<b>Deep Probes</b>", "Optional high-detail probes. Toggle during a run, but keep them off for normal low-overhead observation."), (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(88f) });
			bool flag2 = GUILayout.Toggle(currentProbeSettings.EnableBulkUpdateAttribution, BulkUpdateContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(104f) });
			if (flag2 != currentProbeSettings.EnableBulkUpdateAttribution)
			{
				currentProbeSettings.EnableBulkUpdateAttribution = flag2;
				flag = true;
			}
			bool flag3 = GUILayout.Toggle(currentProbeSettings.EnableCoroutineAttribution, CoroutinesContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(96f) });
			if (flag3 != currentProbeSettings.EnableCoroutineAttribution)
			{
				currentProbeSettings.EnableCoroutineAttribution = flag3;
				flag = true;
			}
			bool flag4 = GUILayout.Toggle(currentProbeSettings.EnablePerSystemAllocationTracking, AllocationsContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(96f) });
			if (flag4 != currentProbeSettings.EnablePerSystemAllocationTracking)
			{
				currentProbeSettings.EnablePerSystemAllocationTracking = flag4;
				flag = true;
			}
			bool flag5 = GUILayout.Toggle(currentProbeSettings.DumpPlayerLoopOnOpen, LoopDumpContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(88f) });
			if (flag5 != currentProbeSettings.DumpPlayerLoopOnOpen)
			{
				currentProbeSettings.DumpPlayerLoopOnOpen = flag5;
				flag = true;
			}
			GUILayout.EndHorizontal();
			if (flag && TimingPatchManager.SetProbeSettings(currentProbeSettings, OnFrameEnd))
			{
				ModDetector.Scan();
				ResetRuntimeData();
			}
		}

		private void DrawRecordedStats(FrameTimings timings)
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			//IL_0073: Unknown result type (might be due to invalid IL or missing references)
			//IL_0088: Expected O, but got Unknown
			//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
			//IL_00cf: Expected O, but got Unknown
			//IL_0105: Unknown result type (might be due to invalid IL or missing references)
			//IL_011a: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Recorded Stats</b>", "Live view of the same data families written to profiler CSV and spike CSV artifacts."), sectionStyle, Array.Empty<GUILayoutOption>());
			string arg = ((!DataRecorder.IsRecording) ? "not recording" : (DataRecorder.IsValidationCapture ? "validation capture" : (DataRecorder.IsTimedCapture ? "timed capture" : "manual recording")));
			GUILayout.Label(new GUIContent($"  Recording: {arg} | Spike threshold: {SpikeTracker.Threshold:F0}ms | Spikes/min: {SpikeTracker.SpikesPerMinute}", "Main CSV rows write once per second. Spike CSV rows write only when a frame exceeds the spike threshold."), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent($"  Frame keys: Game.Update {timings.GetDisplayCurrentMs(TimingKey.GameUpdate):F2}ms, Game.LateUpdate {timings.GetDisplayCurrentMs(TimingKey.GameLateUpdate):F2}ms, inter-frame {timings.InterFrameGapMs:F2}ms", "Frame timing columns are exported as current and per-interval max values. Inter-frame helps identify render, OS, vsync, and GC gaps."), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent($"  Profiler self: {timings.GetDisplayCurrentMs(TimingKey.OniProfilerSelf):F3}ms avg {timings.GetDisplayAvgMs(TimingKey.OniProfilerSelf):F3} max {timings.GetDisplayMaxMs(TimingKey.OniProfilerSelf):F3}", "OniProfiler self time covers frame-end bookkeeping and visible overlay drawing, not every Harmony dispatch cost."), labelStyle, Array.Empty<GUILayoutOption>());
		}

		private void DrawCensus(EntityCensusData census)
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Entity Census</b>", "Counts written to the main CSV each interval."), sectionStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Dupes: {census.DupeCount}  Walkers: {census.WalkerCount}  Critters: {census.CritterCount}", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Debris: {census.DebrisCount}  Buildings: {census.BuildingCount}", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Gas pipes: {census.GasPipeSegments}  Liquid pipes: {census.LiquidPipeSegments}  Conveyors: {census.ConveyorSegments}", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Jet Suit flyers: {census.JetSuitCount}  Sim200ms subscribers: {census.Sim200msSubscribers}  Sim1000ms subscribers: {census.Sim1000msSubscribers}", labelStyle, Array.Empty<GUILayoutOption>());
		}

		private void DrawMemory()
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Expected O, but got Unknown
			GCData current = GCMonitor.Current;
			GUILayout.Label(new GUIContent("<b>Memory / GC</b>", "Heap, allocation rate, and GC counters written to recording rows."), sectionStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Heap: {current.HeapSizeMB:F1} MB | Alloc rate: {current.AllocationRateKBps:F0} KB/s", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  GC gen0: {current.Gen0Delta}  gen1: {current.Gen1Delta}  gen2: {current.Gen2Delta}", labelStyle, Array.Empty<GUILayoutOption>());
			if (current.AvgGen2Interval > 0.01f)
			{
				GUILayout.Label($"  GC gen2: every ~{current.AvgGen2Interval:F1}s (last: {current.TimeSinceLastGen2:F1}s ago)", labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawLoopPhases()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>PlayerLoop Phases</b>", "Current Unity PlayerLoop phase timings. Spike CSV rows export these as Phase_* columns."), sectionStyle, Array.Empty<GUILayoutOption>());
			for (int i = 0; i < 10; i++)
			{
				LoopPhase phase = (LoopPhase)i;
				GUILayout.Label($"  {PlayerLoopTimings.GetPhaseName(phase)}: {PlayerLoopTimings.GetPhaseMs(phase):F2}ms", labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawLiveAttribution()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Live Attribution Leads</b>", "The same lead fields exported to spike CSV rows. These are diagnostic leads, not full call-stack proof."), sectionStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("  Bulk Update methods: " + FormatLead(BulkUpdateTimings.Top5, BulkUpdateTimings.IsEnabled), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("  Bulk Update owners: " + FormatLead(BulkUpdateTimings.TopOwners, BulkUpdateTimings.IsEnabled), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label($"  Coroutine starts: {CoroutineTimings.FrameTotal}  {FormatLead(CoroutineTimings.Top5, CoroutineTimings.IsEnabled)}", labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("  Harmony patches: " + ModDetector.GetAllModLabels(), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("  Custom timings: " + FormatLead(CustomMarkerTimings.TimingTop5, DataRecorder.IsRecording), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label("  Custom counters: " + FormatLead(CustomMarkerTimings.CounterTop5, DataRecorder.IsRecording), labelStyle, Array.Empty<GUILayoutOption>());
		}

		private static string FormatLead(string value, bool enabled)
		{
			if (!enabled)
			{
				return "(disabled)";
			}
			if (!string.IsNullOrEmpty(value))
			{
				return value;
			}
			return "(none this frame)";
		}

		private void DrawTooltip()
		{
			if (!string.IsNullOrEmpty(GUI.tooltip))
			{
				GUILayout.Label("Tip: " + GUI.tooltip, tooltipStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void LoadWindowSize()
		{
			windowRect.width = ClampWindowWidth(PlayerPrefs.GetFloat(PrefWindowWidth, GetDefaultWindowWidth()));
			windowRect.height = ClampWindowHeight(PlayerPrefs.GetFloat(PrefWindowHeight, GetDefaultWindowHeight()));
			windowRect = ClampToScreen(windowRect);
		}

		private void SaveWindowSize()
		{
			PlayerPrefs.SetFloat(PrefWindowWidth, windowRect.width);
			PlayerPrefs.SetFloat(PrefWindowHeight, windowRect.height);
			PlayerPrefs.Save();
		}

		private void NormalizeWindowRect()
		{
			windowRect.width = ClampWindowWidth(windowRect.width);
			windowRect.height = ClampWindowHeight(windowRect.height);
		}

		private static float GetDefaultWindowWidth()
		{
			return ClampWindowWidth(WindowDefaultWidth);
		}

		private static float GetDefaultWindowHeight()
		{
			return ClampWindowHeight(WindowDefaultHeight);
		}

		private static float ClampWindowWidth(float width)
		{
			float max = Mathf.Max(120f, (float)Screen.width - WindowMargin * 2f);
			float min = Mathf.Min(WindowMinWidth, max);
			return Mathf.Clamp(width, min, max);
		}

		private static float ClampWindowHeight(float height)
		{
			float max = Mathf.Max(160f, (float)Screen.height - WindowMargin * 2f);
			float min = Mathf.Min(WindowMinHeight, max);
			return Mathf.Clamp(height, min, max);
		}

		private void DrawResizeHandle()
		{
			EnsureResizeHandleTexture();
			Rect handleRect = new Rect(Mathf.Max(0f, windowRect.width - ResizeHandleSize - 4f), Mathf.Max(22f, windowRect.height - ResizeHandleSize - 4f), ResizeHandleSize, ResizeHandleSize);
			int controlId = GUIUtility.GetControlID("OniProfiler.ResizeHandle".GetHashCode(), (FocusType)2, handleRect);
			GUI.Label(handleRect, ResizeHandleContent, GUIStyle.none);
			if (Event.current != null && Event.current.type == EventType.Repaint && (UnityEngine.Object)(object)resizeHandleTex != (UnityEngine.Object)null)
			{
				GUI.DrawTexture(handleRect, resizeHandleTex);
			}
			Event current = Event.current;
			if (current == null)
			{
				return;
			}
			EventType typeForControl = current.GetTypeForControl(controlId);
			if (typeForControl == EventType.MouseDown)
			{
				if (current.button == 0 && handleRect.Contains(current.mousePosition))
				{
					isResizing = true;
					resizeStartMouse = GUIUtility.GUIToScreenPoint(current.mousePosition);
					resizeStartSize = new Vector2(windowRect.width, windowRect.height);
					GUIUtility.hotControl = controlId;
					current.Use();
				}
			}
			else if (typeForControl == EventType.MouseDrag)
			{
				if (isResizing && GUIUtility.hotControl == controlId)
				{
					Vector2 vector = GUIUtility.GUIToScreenPoint(current.mousePosition) - resizeStartMouse;
					windowRect.width = ClampWindowWidth(resizeStartSize.x + vector.x);
					windowRect.height = ClampWindowHeight(resizeStartSize.y + vector.y);
					current.Use();
				}
			}
			else if (typeForControl == EventType.MouseUp && isResizing && GUIUtility.hotControl == controlId)
			{
				isResizing = false;
				GUIUtility.hotControl = 0;
				SaveWindowSize();
				current.Use();
			}
		}

		private void EnsureResizeHandleTexture()
		{
			if ((UnityEngine.Object)(object)resizeHandleTex != (UnityEngine.Object)null)
			{
				return;
			}
			const int num = 32;
			resizeHandleTex = new Texture2D(num, num, (TextureFormat)4, false);
			resizeHandleTex.hideFlags = (HideFlags)61;
			Color32[] array = new Color32[num * num];
			float num2 = (float)num * 1.55f;
			float num3 = (float)num * 1.25f;
			for (int i = 0; i < num; i++)
			{
				for (int j = 0; j < num; j++)
				{
					float num4 = 0f;
					if ((float)j > (float)num * 0.35f && (float)i > (float)num * 0.35f)
					{
						float num5 = (float)(j + i);
						float num6 = Mathf.Abs(num5 - num2);
						float num7 = Mathf.Abs(num5 - num3);
						num4 = Mathf.Max(Mathf.Clamp01(1f - num6 / 1.2f), Mathf.Clamp01(1f - num7 / 1.2f));
					}
					array[i * num + j] = new Color32(210, 210, 210, (byte)(num4 * 220f));
				}
			}
			resizeHandleTex.SetPixels32(array);
			resizeHandleTex.Apply();
		}

		private void ConsumeMouseEventsInsideWindow()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Invalid comparison between Unknown and I4
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			Event current = Event.current;
			if (current != null && current.type != EventType.Used && IsMouseEvent(current) && windowRect.Contains(current.mousePosition))
			{
				Event.current.Use();
			}
		}

		private static bool IsMouseEvent(Event e)
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0029: Expected I4, but got Unknown
			EventType type = e.type;
			switch ((int)type)
			{
			case 0:
			case 1:
			case 3:
			case 6:
				return true;
			default:
				return false;
			}
		}

		private void SetGameInputBlocked(bool blocked)
		{
			if (gameInputBlocked != blocked)
			{
				gameInputBlocked = blocked;
				if ((UnityEngine.Object)(object)CameraController.Instance != (UnityEngine.Object)null)
				{
					CameraController.Instance.DisableUserCameraControl = blocked;
				}
				if ((UnityEngine.Object)(object)KScreenManager.Instance != (UnityEngine.Object)null)
				{
					KScreenManager.Instance.DisableInput(blocked);
				}
			}
		}

		private bool IsMouseOverWindow()
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			Vector3 mousePosition = Input.mousePosition;
			return windowRect.Contains(new Vector2(mousePosition.x, (float)Screen.height - mousePosition.y));
		}

		private static Rect ClampToScreen(Rect rect)
		{
			//IL_0070: Unknown result type (might be due to invalid IL or missing references)
			float num = Mathf.Max(10f, (float)Screen.width - rect.width - 10f);
			float num2 = Mathf.Max(10f, (float)Screen.height - rect.height - 10f);
			rect.x = Mathf.Clamp(rect.x, 10f, num);
			rect.y = Mathf.Clamp(rect.y, 10f, num2);
			return rect;
		}

		private void EnsureStyles()
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Expected O, but got Unknown
			//IL_0055: Unknown result type (might be due to invalid IL or missing references)
			//IL_005a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0062: Unknown result type (might be due to invalid IL or missing references)
			//IL_0069: Unknown result type (might be due to invalid IL or missing references)
			//IL_0070: Unknown result type (might be due to invalid IL or missing references)
			//IL_0085: Unknown result type (might be due to invalid IL or missing references)
			//IL_0094: Expected O, but got Unknown
			//IL_009f: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c0: Unknown result type (might be due to invalid IL or missing references)
			//IL_00cf: Expected O, but got Unknown
			//IL_00da: Unknown result type (might be due to invalid IL or missing references)
			//IL_00df: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ee: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
			//IL_010a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0119: Expected O, but got Unknown
			if (windowStyle == null)
			{
				windowStyle = new GUIStyle(GUI.skin.window);
				windowStyle.normal.background = windowBgTex;
				windowStyle.onNormal.background = windowBgTex;
				GUIStyle val = new GUIStyle(GUI.skin.label)
				{
					fontSize = 12,
					richText = true,
					fontStyle = (FontStyle)1
				};
				val.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
				sectionStyle = val;
				GUIStyle val2 = new GUIStyle(GUI.skin.label)
				{
					fontSize = 11,
					richText = true,
					wordWrap = true
				};
				val2.normal.textColor = Color.white;
				labelStyle = val2;
				GUIStyle val3 = new GUIStyle(GUI.skin.box)
				{
					fontSize = 11,
					richText = true,
					wordWrap = true
				};
				val3.normal.textColor = new Color(1f, 0.95f, 0.75f);
				tooltipStyle = val3;
			}
		}
	}
}
