using System;
using System.Diagnostics;
using System.Reflection;
using OniProfiler.Census;
using OniProfiler.Core;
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

		private const float ValidationSpikeThresholdMs = 35f;

		private const float SchedulerStaleSeconds = 2f;

		private const string PrefWindowWidth = "OniProfiler.WindowWidth";

		private const string PrefWindowHeight = "OniProfiler.WindowHeight";

		private static readonly GUIContent ReportContent = new GUIContent("Report Now", "Write a snapshot report from the current profiler state and latest capture artifacts. This does not start or stop recording.");

		private static readonly GUIContent SixtySecondContent = new GUIContent("Capture 60s", "Start a bounded 60-second recording that stops itself and writes CSV, spike CSV, report, and analysis files.");

		private static readonly GUIContent ValidateContent = new GUIContent("Validate", "Run a controlled 60-second validation capture. Requires the enabled OniProfiler Validation Load dev mod, which remains dormant outside this capture.");

		private static readonly GUIContent RecordContent = new GUIContent("Record CSV", "Start an unbounded manual CSV recording. Use Stop when you have captured the interval you want to inspect.");

		private static readonly GUIContent StopContent = new GUIContent("Stop", "Stop the active recording. Timed captures write reports automatically when they stop.");

		private static readonly GUIContent BulkUpdateContent = new GUIContent("Bulk Update", "Attribute MonoBehaviour.Update time in mod assemblies to method and assembly owners. Useful for mod leads, but adds measurable overhead.");

		private static readonly GUIContent SystemDetailContent = new GUIContent("System Detail", "Time ONI simulation, AI, world, and rendering methods. Basic frame, Game.Update, Game.LateUpdate, PlayerLoop, GC, and census data remain available when this is off.");

		private static readonly GUIContent CoroutinesContent = new GUIContent("Coroutines", "Track StartCoroutine calls by assembly and IEnumerator method name. Enable only during short diagnostic captures.");

		private static readonly GUIContent AllocationsContent = new GUIContent("Allocations", "Record per-thread allocation deltas around timed systems. Nested systems can overlap. Useful for GC leads, but increases profiler overhead.");

		private static readonly GUIContent AllocationsUnavailableContent = new GUIContent("Allocations", "Unavailable: this ONI Mono runtime exposes the allocation-counter API but returns no allocation deltas. OniProfiler disables this probe to avoid false zero data.");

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

		private bool validationWorkloadActive;

		private bool validationThresholdOverrideActive;

		private string operationStatus;

		private ProfilerInputBlocker inputBlocker;

		private int capturedMouseButtons;

		private bool physicalMouseRoutingObserved;

		private bool validationFinalizationHandled;

		private bool recordingStopExpected;

		private float schedulerActivatedAt;

		private float lastFrameEndRealtime = -1f;

		private string recorderHealthText = "  Recorder: idle";

		private string schedulerHealthText = "  Scheduler: inactive";

		private bool handlingDisplayFailure;

		private string pendingFailureContext;

		private Exception pendingFailureException;

		private KButtonEvent lastClassifiedInputEvent;

		private bool lastClassifiedWasMouse;

		private KKeyCode lastClassifiedMouseKey;

		private static long lastFrameEndTs;

		private static readonly double ticksToMs = 1000.0 / (double)Stopwatch.Frequency;

		private GUIStyle recordBtnStyle;

		private float liveAttributionDisplayTimer;

		private string displayBulkTop5 = string.Empty;

		private string displayBulkOwners = string.Empty;

		private string displayBulkMethodsLine = string.Empty;

		private string displayBulkOwnersLine = string.Empty;

		private string displayCoroutineLine = string.Empty;

		private string displayHarmonyLine = string.Empty;

		private string displayCustomTimingLine = string.Empty;

		private string displayCustomCounterLine = string.Empty;

		private string displayInstrumentationLine = string.Empty;

		private int cachedOverlayDisplayVersion = -1;

		private int cachedCensusVersion = -1;

		private string cachedFrameKeysText = string.Empty;

		private string cachedProfilerSelfText = string.Empty;

		private readonly string[] cachedCensusLines = new string[4];

		private string cachedMemoryLine = string.Empty;

		private string cachedGcLine = string.Empty;

		private string cachedGcIntervalLine = string.Empty;

		private readonly string[] cachedPhaseLines = new string[(int)LoopPhase.COUNT];

		private bool suppressNextFrameAfterReset;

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
			inputBlocker = new ProfilerInputBlocker(base.transform);
			SubscribeRecorderEvents();
		}

		private void OnDisable()
		{
			if (IsVisible)
			{
				Hide();
			}
			StopControlledValidationWorkload();
			if (restoreProbeSettingsAfterValidation)
			{
				RestoreProbeSettingsAfterValidation();
			}
			ReleasePointerInput();
			inputBlocker?.Dispose();
			inputBlocker = null;
			barRenderer?.Dispose();
			if ((UnityEngine.Object)(object)windowBgTex != (UnityEngine.Object)null)
			{
				UnityEngine.Object.Destroy(windowBgTex);
				windowBgTex = null;
			}
			if ((UnityEngine.Object)(object)resizeHandleTex != (UnityEngine.Object)null)
			{
				UnityEngine.Object.Destroy(resizeHandleTex);
				resizeHandleTex = null;
			}
			windowStyle = null;
			sectionStyle = null;
			labelStyle = null;
			tooltipStyle = null;
			recordBtnStyle = null;
			UnsubscribeRecorderEvents();
			Instance = null;
		}

		private void Update()
		{
			if (!IsVisible)
			{
				return;
			}
			if (pendingFailureException != null)
			{
				Exception failure = pendingFailureException;
				string context = pendingFailureContext;
				pendingFailureException = null;
				pendingFailureContext = null;
				FailClosed(context, failure);
				return;
			}

			try
			{
				inputBlocker?.Sync(windowRect);
				spikePanel.Update();
				RefreshLifecycleStatus();
				liveAttributionDisplayTimer += Time.unscaledDeltaTime;
				if (liveAttributionDisplayTimer >= 0.25f)
				{
					RefreshLiveAttributionDisplay();
				}
			}
			catch (Exception ex)
			{
				FailClosed("overlay update", ex);
			}
		}

		internal static void OnFrameEnd()
		{
			if ((UnityEngine.Object)(object)Instance == (UnityEngine.Object)null || !Instance.IsVisible)
			{
				return;
			}
			if (Instance.suppressNextFrameAfterReset)
			{
				Instance.suppressNextFrameAfterReset = false;
				Instance.ResetRuntimeData(resetFrameClock: false, suppressTransitionFrame: false);
				lastFrameEndTs = Stopwatch.GetTimestamp();
				return;
			}
			long timestamp = Stopwatch.GetTimestamp();
			try
			{
				long timestamp2 = timestamp;
				double num = ((lastFrameEndTs > 0) ? ((double)(timestamp2 - lastFrameEndTs) * ticksToMs) : ((double)Time.unscaledDeltaTime * 1000.0));
				lastFrameEndTs = timestamp2;
				double unityUnscaledDeltaMs = (double)Time.unscaledDeltaTime * 1000.0;
				float deltaTime = (float)(num / 1000.0);
				GCMonitor.Update();
				FrameTimings.Instance.RecordFrameEnd(num);
				BulkUpdateTimings.CommitFrame();
				CoroutineTimings.CommitFrame();
				CustomMarkerTimings.CommitFrame();
				PlayerLoopTimings.CommitFrame();
				SpikeTracker.CheckFrame(num, unityUnscaledDeltaMs);
				EntityCensus.Update();
				DataRecorder.RecordFrame(deltaTime);
				if (DataRecorder.IsRecording)
				{
					if (DataRecorder.IsTimedCapture && DataRecorder.TimedCaptureRemainingSeconds <= 0f)
					{
						Instance.recordingStopExpected = true;
						if (DataRecorder.IsValidationCapture)
						{
							Instance.OnRecordingFinalizing(wasValidationCapture: true);
						}
					}
					DataRecorder.Tick();
				}
				Instance.lastFrameEndRealtime = Time.realtimeSinceStartup;
			}
			catch (Exception ex)
			{
				Instance.QueueFailure("frame-end scheduler", ex);
			}
			finally
			{
				try
				{
					RecordSelfOverhead(timestamp);
				}
				catch (Exception ex)
				{
					Instance.QueueFailure("self-overhead recording", ex);
				}
			}
		}

		private void Show()
		{
			operationStatus = null;
			pendingFailureException = null;
			pendingFailureContext = null;
			IsVisible = true;
			try
			{
				LoadWindowSize();
				inputBlocker?.Sync(windowRect);
				inputBlocker?.SetVisible(visible: true);
				if (IsPointerInsideWindow())
				{
					CancelActiveGameMouseInteractions();
				}
				var options = alertPanel.RefreshOptions();
				FrameTimings.Instance.SetHistoryDepth(options.HistoryDepth);
				ResetRuntimeData(resetFrameClock: true, suppressTransitionFrame: true);
				schedulerActivatedAt = Time.realtimeSinceStartup;
				lastFrameEndRealtime = -1f;
				PlayerLoopTimings.SetFrameEndCallback(OnFrameEnd);
				TimingPatchManager.ApplyPatches();
				ModDetector.Scan();
				liveAttributionDisplayTimer = 0.25f;
				RefreshLiveAttributionDisplay();
				RefreshLifecycleStatus();
			}
			catch (Exception ex)
			{
				FailClosed("overlay activation", ex);
			}
		}

		private void ResetRuntimeData(bool resetFrameClock, bool suppressTransitionFrame)
		{
			if (resetFrameClock)
			{
				lastFrameEndTs = 0L;
			}
			SpikeTracker.Reset();
			SpikeTracker.RefreshThreshold();
			FrameTimings.Instance.Reset(preserveFrameBoundary: !resetFrameClock && suppressTransitionFrame);
			CustomMarkerTimings.Reset();
			BulkUpdateTimings.Reset();
			CoroutineTimings.Reset();
			GCMonitor.Reset();
			EntityCensus.Reset();
			suppressNextFrameAfterReset = suppressTransitionFrame;
		}

		private void Hide()
		{
			if (DataRecorder.IsRecording)
			{
				recordingStopExpected = true;
				OnRecordingFinalizing(DataRecorder.IsValidationCapture);
				DataRecorder.StopRecording();
			}
			StopControlledValidationWorkload();
			if (restoreProbeSettingsAfterValidation)
			{
				pendingProbeSettingsRestore = true;
			}
			IsVisible = false;
			inputBlocker?.SetVisible(visible: false);
			CancelResize();
			ReleasePointerInput();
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
			if (pendingProbeSettingsRestore && !DataRecorder.IsRecording)
			{
				try
				{
					RestoreProbeSettingsAfterValidation();
				}
				catch (Exception ex)
				{
					FailClosed("validation probe restore", ex);
				}
			}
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
				inputBlocker?.Sync(windowRect);
				ConsumeMouseEventsInsideWindow();
			}
			catch (Exception ex)
			{
				FailClosed("overlay display", ex);
			}
			finally
			{
				try
				{
					RecordSelfOverhead(timestamp);
				}
				catch (Exception ex)
				{
					QueueFailure("overlay overhead recording", ex);
				}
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
			RefreshCachedDisplayText(instance, current);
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
			double displayCurrentMs = timings.GetDisplayFrameCycleMs();
			double displayFps = timings.GetDisplayFps();
			object arg = displayCurrentMs;
			object arg2 = displayFps;
			GameClock instance = GameClock.Instance;
			GUILayout.Label(new GUIContent($"Frame: {arg:F1}ms | FPS: {arg2:F0} | Cycle: {((instance != null) ? instance.GetCycle() : 0)}", "Live display values. CSV recording also writes frame min/max, every timing key, census, memory, GC, and attribution columns."), Array.Empty<GUILayoutOption>());
			GUILayout.FlexibleSpace();
			if (GUILayout.Button(ReportContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(84f) }))
			{
				operationStatus = null;
				try
				{
					string reportPath = AttributionReporter.WriteReport();
					operationStatus = string.IsNullOrEmpty(reportPath) ? "Report error: no report was written. Check Player.log." : "Snapshot report written to the OniProfiler output folder.";
				}
				catch (Exception ex)
				{
					operationStatus = "Report error: " + ex.Message;
					UnityEngine.Debug.LogWarning((object)("[OniProfiler] " + operationStatus));
				}
			}
			GUILayout.EndHorizontal();
			GUILayout.BeginHorizontal(Array.Empty<GUILayoutOption>());
			GUILayout.FlexibleSpace();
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
				if (GUILayout.Button(StopContent, recordBtnStyle, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(72f) }))
				{
					operationStatus = "Recorder finalizing capture files.";
					recordingStopExpected = true;
					OnRecordingFinalizing(DataRecorder.IsValidationCapture);
					DataRecorder.StopRecording();
				}
			}
			else
			{
				if (GUILayout.Button(SixtySecondContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(90f) }))
				{
					BeginRecordingOperation();
					DataRecorder.StartTimedCapture();
					if (DataRecorder.IsRecording)
					{
						operationStatus = "60-second capture recording.";
					}
					else
					{
						operationStatus = "Recorder error: timed capture did not start. Check Player.log.";
					}
				}
				if (GUILayout.Button(ValidateContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(72f) }))
				{
					StartControlledValidationCapture();
				}
				if (GUILayout.Button(RecordContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(84f) }))
				{
					BeginRecordingOperation();
					DataRecorder.StartRecording();
					if (DataRecorder.IsRecording)
					{
						operationStatus = "Manual CSV recording active.";
					}
					else
					{
						operationStatus = "Recorder error: manual recording did not start. Check Player.log.";
					}
				}
			}
			GUILayout.EndHorizontal();
		}

		private void StartControlledValidationCapture()
		{
			BeginRecordingOperation();
			probeSettingsBeforeValidation = TimingPatchManager.CurrentProbeSettings;
			restoreProbeSettingsAfterValidation = false;
			pendingProbeSettingsRestore = false;
			try
			{
				if (!ControlledValidationBridge.SetActive(active: true, out string error))
				{
					operationStatus = "Validation unavailable: " + error;
					UnityEngine.Debug.LogWarning((object)("[OniProfiler] " + operationStatus));
					return;
				}

				validationWorkloadActive = true;
				SpikeTracker.SetThresholdOverride(ValidationSpikeThresholdMs);
				validationThresholdOverrideActive = true;
				restoreProbeSettingsAfterValidation = true;
				TimingPatchManager.ProbeSettings settings = probeSettingsBeforeValidation;
				settings.EnableBulkUpdateAttribution = true;
				settings.EnableCoroutineAttribution = true;
				settings.EnablePerSystemAllocationTracking = GCMonitor.ThreadAllocationCounterSupported;
				TimingPatchManager.SetProbeSettings(settings, OnFrameEnd);
				ModDetector.Scan();
				ResetRuntimeData(resetFrameClock: false, suppressTransitionFrame: true);
				DataRecorder.StartValidationCapture();
				if (DataRecorder.IsRecording)
				{
					operationStatus = $"Controlled validation recording. Spike threshold temporarily {ValidationSpikeThresholdMs:F0}ms.";
					return;
				}

				operationStatus = "Validation could not start recording. Check Player.log.";
			}
			catch (Exception ex)
			{
				operationStatus = "Validation setup failed: " + ex.Message;
				UnityEngine.Debug.LogWarning((object)("[OniProfiler] " + operationStatus));
			}

			StopControlledValidationWorkload();
			pendingProbeSettingsRestore = restoreProbeSettingsAfterValidation;
			RestoreProbeSettingsAfterValidation();
		}

		private void BeginRecordingOperation()
		{
			operationStatus = null;
			recordingStopExpected = false;
			validationFinalizationHandled = false;
		}

		private void OnRecordingFinalizing(bool wasValidationCapture)
		{
			if (!wasValidationCapture || validationFinalizationHandled)
			{
				return;
			}

			validationFinalizationHandled = true;
			StopControlledValidationWorkload();
			pendingProbeSettingsRestore = restoreProbeSettingsAfterValidation;
		}

		private void OnRecordingStopped(bool wasValidationCapture)
		{
			if (wasValidationCapture)
			{
				OnRecordingFinalizing(wasValidationCapture: true);
				pendingProbeSettingsRestore = true;
			}

			RefreshLifecycleStatus();
			if (!handlingDisplayFailure)
			{
				if (TryGetRecorderIssue(out string recorderIssue))
				{
					operationStatus = recorderIssue;
				}
				else if (!recordingStopExpected)
				{
					operationStatus = "Recorder degraded: recording stopped unexpectedly. Inspect Player.log and capture files.";
				}
				else
				{
					operationStatus = wasValidationCapture ? "Validation capture stopped. Final reports were written." : "Recording stopped. Capture files were written.";
				}
			}
			recordingStopExpected = false;
			validationFinalizationHandled = false;
		}

		private void SubscribeRecorderEvents()
		{
			DataRecorder.RecordingFinalizing += OnRecordingFinalizing;
			DataRecorder.RecordingStopped += OnRecordingStopped;
		}

		private void UnsubscribeRecorderEvents()
		{
			DataRecorder.RecordingFinalizing -= OnRecordingFinalizing;
			DataRecorder.RecordingStopped -= OnRecordingStopped;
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
					ResetRuntimeData(resetFrameClock: false, suppressTransitionFrame: true);
				}
			}
		}

		private void DrawProbeControls()
		{
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Expected O, but got Unknown
			TimingPatchManager.ProbeSettings currentProbeSettings = TimingPatchManager.CurrentProbeSettings;
			bool changed = false;
			GUILayout.BeginHorizontal(Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent("<b>Deep Probes</b>", "Optional high-detail probes. Toggle during a run, but keep them off for normal low-overhead observation."), (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(88f) });
			bool systemDetail = GUILayout.Toggle(currentProbeSettings.EnableSystemDetail, SystemDetailContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(100f) });
			if (systemDetail != currentProbeSettings.EnableSystemDetail)
			{
				currentProbeSettings.EnableSystemDetail = systemDetail;
				changed = true;
			}
			bool bulkUpdate = GUILayout.Toggle(currentProbeSettings.EnableBulkUpdateAttribution, BulkUpdateContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(104f) });
			if (bulkUpdate != currentProbeSettings.EnableBulkUpdateAttribution)
			{
				currentProbeSettings.EnableBulkUpdateAttribution = bulkUpdate;
				changed = true;
			}
			bool coroutines = GUILayout.Toggle(currentProbeSettings.EnableCoroutineAttribution, CoroutinesContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(96f) });
			if (coroutines != currentProbeSettings.EnableCoroutineAttribution)
			{
				currentProbeSettings.EnableCoroutineAttribution = coroutines;
				changed = true;
			}
			GUILayout.EndHorizontal();
			GUILayout.BeginHorizontal(Array.Empty<GUILayoutOption>());
			GUILayout.Space(88f);
			bool previousGuiEnabled = GUI.enabled;
			bool allocationSupported = GCMonitor.ThreadAllocationCounterSupported;
			GUI.enabled = previousGuiEnabled && allocationSupported;
			bool allocations = GUILayout.Toggle(currentProbeSettings.EnablePerSystemAllocationTracking, allocationSupported ? AllocationsContent : AllocationsUnavailableContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(96f) });
			GUI.enabled = previousGuiEnabled;
			if (allocations != currentProbeSettings.EnablePerSystemAllocationTracking)
			{
				currentProbeSettings.EnablePerSystemAllocationTracking = allocations;
				changed = true;
			}
			bool loopDump = GUILayout.Toggle(currentProbeSettings.DumpPlayerLoopOnOpen, LoopDumpContent, (GUILayoutOption[])(object)new GUILayoutOption[1] { GUILayout.Width(88f) });
			if (loopDump != currentProbeSettings.DumpPlayerLoopOnOpen)
			{
				currentProbeSettings.DumpPlayerLoopOnOpen = loopDump;
				changed = true;
			}
			GUILayout.EndHorizontal();
			if (changed)
			{
				DataRecorder.FlushInterval();
				if (TimingPatchManager.SetProbeSettings(currentProbeSettings, OnFrameEnd))
				{
					ModDetector.Scan();
					ResetRuntimeData(resetFrameClock: false, suppressTransitionFrame: true);
				}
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
			GUILayout.Label(recorderHealthText, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(schedulerHealthText, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent(cachedFrameKeysText, "Frame timing columns are exported as per-interval averages, maxima, and sample counts. Patched-method timings are inclusive, so nested rows can overlap and must not be summed. Update gap spans the prior Game.LateUpdate end to the current Game.Update start and is not additive to frame cycle."), labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(new GUIContent(cachedProfilerSelfText, "OniProfiler self time covers frame-end bookkeeping and visible overlay drawing, not every Harmony dispatch cost. It is committed after the frame snapshot, so the displayed value belongs to the prior frame and is not the exact cost of the current spike."), labelStyle, Array.Empty<GUILayoutOption>());
			if (!string.IsNullOrEmpty(operationStatus))
			{
				GUILayout.Label("  " + operationStatus, labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawCensus(EntityCensusData census)
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Entity Census</b>", "Counts written to the main CSV each interval."), sectionStyle, Array.Empty<GUILayoutOption>());
			for (int i = 0; i < cachedCensusLines.Length; i++)
			{
				GUILayout.Label(cachedCensusLines[i], labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawMemory()
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Memory / GC</b>", "Heap samples, allocation rate, and GC collection-count deltas written to recording rows. Counter increases indicate collections occurred within a sampling window; they do not measure pause duration or prove spike cause."), sectionStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(cachedMemoryLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(cachedGcLine, labelStyle, Array.Empty<GUILayoutOption>());
			if (!string.IsNullOrEmpty(cachedGcIntervalLine))
			{
				GUILayout.Label(cachedGcIntervalLine, labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawLoopPhases()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>PlayerLoop Phases</b>", "Current Unity PlayerLoop phase timings. Spike CSV rows export these as Phase_* columns."), sectionStyle, Array.Empty<GUILayoutOption>());
			for (int i = 0; i < (int)LoopPhase.COUNT; i++)
			{
				GUILayout.Label(cachedPhaseLines[i], labelStyle, Array.Empty<GUILayoutOption>());
			}
		}

		private void DrawLiveAttribution()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Expected O, but got Unknown
			GUILayout.Label(new GUIContent("<b>Live Attribution Leads</b>", "The same bounded top-list fields and observed/dropped counters exported to capture artifacts. These are diagnostic leads, not full call-stack proof; any dropped count means the list is incomplete."), sectionStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayInstrumentationLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayBulkMethodsLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayBulkOwnersLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayCoroutineLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayHarmonyLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayCustomTimingLine, labelStyle, Array.Empty<GUILayoutOption>());
			GUILayout.Label(displayCustomCounterLine, labelStyle, Array.Empty<GUILayoutOption>());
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
			const int textureSize = 32;
			resizeHandleTex = new Texture2D(textureSize, textureSize, (TextureFormat)4, false);
			resizeHandleTex.hideFlags = (HideFlags)61;
			Color32[] pixels = new Color32[textureSize * textureSize];
			float shortLine = (float)textureSize * 1.82f;
			float middleLine = (float)textureSize * 1.55f;
			float longLine = (float)textureSize * 1.28f;
			for (int textureY = 0; textureY < textureSize; textureY++)
			{
				// Texture rows run bottom-up. GUI coordinates run top-down.
				float guiY = (float)(textureSize - 1 - textureY);
				for (int x = 0; x < textureSize; x++)
				{
					float alpha = 0f;
					if ((float)x > (float)textureSize * 0.25f && guiY > (float)textureSize * 0.25f)
					{
						float diagonal = (float)x + guiY;
						float shortDistance = Mathf.Abs(diagonal - shortLine);
						float middleDistance = Mathf.Abs(diagonal - middleLine);
						float longDistance = Mathf.Abs(diagonal - longLine);
						alpha = Mathf.Max(Mathf.Clamp01(1f - shortDistance / 1.2f), Mathf.Max(Mathf.Clamp01(1f - middleDistance / 1.2f), Mathf.Clamp01(1f - longDistance / 1.2f)));
					}
					pixels[textureY * textureSize + x] = new Color32(210, 210, 210, (byte)(alpha * 220f));
				}
			}
			resizeHandleTex.SetPixels32(pixels);
			resizeHandleTex.Apply();
		}

		private void CancelResize()
		{
			if (!isResizing)
			{
				return;
			}
			isResizing = false;
			GUIUtility.hotControl = 0;
			SaveWindowSize();
		}

		private void RefreshLiveAttributionDisplay()
		{
			liveAttributionDisplayTimer = 0f;
			displayBulkTop5 = BulkUpdateTimings.IsEnabled ? BulkUpdateTimings.Top5 : string.Empty;
			displayBulkOwners = BulkUpdateTimings.IsEnabled ? BulkUpdateTimings.TopOwners : string.Empty;
			displayBulkMethodsLine = $"  Bulk Update methods (observed/dropped {BulkUpdateTimings.FrameObservedCount}/{BulkUpdateTimings.FrameDroppedCount}): " + FormatLead(displayBulkTop5, BulkUpdateTimings.IsEnabled);
			displayBulkOwnersLine = "  Bulk Update owners: " + FormatLead(displayBulkOwners, BulkUpdateTimings.IsEnabled);
			displayCoroutineLine = $"  StartCoroutine observed/dropped: {CoroutineTimings.FrameObservedCount}/{CoroutineTimings.FrameDroppedCount}  {FormatLead(CoroutineTimings.Top5, CoroutineTimings.IsEnabled)}";
			displayHarmonyLine = "  Harmony patches: " + ModDetector.GetAllModLabels();
			displayCustomTimingLine = $"  Custom timings observed/dropped: {CustomMarkerTimings.TimingObservedCount}/{CustomMarkerTimings.TimingDroppedCount}  " + FormatLead(CustomMarkerTimings.TimingTop5, enabled: true);
			displayCustomCounterLine = $"  Custom counters observed/dropped: {CustomMarkerTimings.CounterObservedCount}/{CustomMarkerTimings.CounterDroppedCount}  " + FormatLead(CustomMarkerTimings.CounterTop5, enabled: true);
			displayInstrumentationLine = $"  Instrumentation: {TimingPatchManager.PatchedMethodCount} timed methods, {BulkUpdateTimings.PatchCount} bulk methods, {CoroutineTimings.PatchCount}/3 coroutine overloads, {PlayerLoopTimings.AvailablePhaseCount}/{(int)LoopPhase.COUNT} loop phases";
		}

		private void RefreshCachedDisplayText(FrameTimings timings, EntityCensusData census)
		{
			if (cachedOverlayDisplayVersion != timings.DisplayVersion)
			{
				cachedOverlayDisplayVersion = timings.DisplayVersion;
				string updateGap = timings.GameUpdateGapAvailable ? $"{timings.GameUpdateGapMs:F2}ms" : "unavailable";
				cachedFrameKeysText = $"  Frame keys: Game.Update {FormatTimingState(timings, TimingKey.GameUpdate)}, Game.LateUpdate {FormatTimingState(timings, TimingKey.GameLateUpdate)}, update gap {updateGap}";
				string profilerSelfHistory = timings.WasObservedInDisplayHistory(TimingKey.OniProfilerSelf)
					? $"avg {timings.GetDisplayAvgMs(TimingKey.OniProfilerSelf):F3}ms max {timings.GetDisplayMaxMs(TimingKey.OniProfilerSelf):F3}ms"
					: "history unavailable";
				cachedProfilerSelfText = $"  Profiler self (prior-frame scoped sample): {FormatTimingState(timings, TimingKey.OniProfilerSelf, 3)}  {profilerSelfHistory}";
				GCData memory = GCMonitor.Current;
				string allocationRate = memory.AllocationRateAvailable ? $"{memory.AllocationRateKBps:F0} KB/s" : "unavailable on this runtime";
				cachedMemoryLine = $"  Heap: {memory.HeapSizeMB:F1} MB (sample age {memory.HeapSampleAgeSeconds:F2}s) | Main-thread alloc rate: {allocationRate}";
				cachedGcLine = memory.CollectionCountDeltasAvailable
					? $"  GC collection-count deltas at latest frame sample: gen0 {memory.Gen0CollectionCountDelta}  gen1 {memory.Gen1CollectionCountDelta}  gen2 {memory.Gen2CollectionCountDelta}"
					: "  GC collection-count deltas: unavailable";
				cachedGcIntervalLine = memory.AverageSecondsBetweenGen2CollectionCountIncreaseObservations > 0.01f
					? $"  Gen2 collection-count increases observed every ~{memory.AverageSecondsBetweenGen2CollectionCountIncreaseObservations:F1}s (last: {memory.SecondsSinceLastGen2CollectionCountIncreaseObserved:F1}s ago)"
					: string.Empty;
				for (int i = 0; i < cachedPhaseLines.Length; i++)
				{
					LoopPhase phase = (LoopPhase)i;
					string value = !PlayerLoopTimings.IsPhaseAvailable(phase) ? "unavailable"
						: (PlayerLoopTimings.IsPhaseObserved(phase) ? $"{PlayerLoopTimings.GetPhaseMs(phase):F2}ms" : "installed, not observed in latest frame");
					cachedPhaseLines[i] = $"  {PlayerLoopTimings.GetPhaseName(phase)}: {value}";
				}
			}

			if (cachedCensusVersion != EntityCensus.Version)
			{
				cachedCensusVersion = EntityCensus.Version;
				cachedCensusLines[0] = $"  Dupes: {FormatOptionalCount(census.DupeCount)}  Non-hover: {FormatOptionalCount(census.NonHoverDupeCount)}  Non-dupe brains: {FormatOptionalCount(census.NonDupeBrainCount)}";
				cachedCensusLines[1] = $"  Pickupables: {FormatOptionalCount(census.PickupableCount)}  Buildings: {FormatOptionalCount(census.BuildingCount)}";
				cachedCensusLines[2] = $"  Gas pipes: {FormatOptionalCount(census.GasPipeSegments)}  Liquid pipes: {FormatOptionalCount(census.LiquidPipeSegments)}  Conveyors: {FormatOptionalCount(census.ConveyorSegments)}";
				cachedCensusLines[3] = $"  Jet Suit flyers: {FormatOptionalCount(census.JetSuitCount)}  Sim200ms subscribers: {FormatOptionalCount(census.Sim200msSubscribers)}  Sim1000ms subscribers: {FormatOptionalCount(census.Sim1000msSubscribers)}";
			}
		}

		private static string FormatTimingState(FrameTimings timings, TimingKey key, int decimals = 2)
		{
			if (!TimingPatchManager.IsTimingKeyAvailable(key))
			{
				return "unavailable";
			}

			long calls = timings.GetDisplayCallCount(key);
			if (calls == 0)
			{
				return "idle/unobserved";
			}

			double value = timings.GetDisplayCurrentMs(key);
			double measuredZeroThreshold = 0.5 * Math.Pow(10.0, -decimals);
			if (value < measuredZeroThreshold)
			{
				return "measured <" + measuredZeroThreshold.ToString("F" + decimals) + "ms";
			}
			return value.ToString("F" + decimals) + "ms";
		}

		private static string FormatOptionalCount(int value)
		{
			return value >= 0 ? value.ToString() : "unavailable";
		}

		private void StopControlledValidationWorkload()
		{
			if (validationWorkloadActive)
			{
				if (!ControlledValidationBridge.SetActive(active: false, out string error))
				{
					UnityEngine.Debug.LogWarning((object)("[OniProfiler] Validation cleanup failed: " + error));
				}
				validationWorkloadActive = false;
			}
			if (validationThresholdOverrideActive)
			{
				SpikeTracker.SetThresholdOverride(null);
				validationThresholdOverrideActive = false;
			}
		}

		private void RefreshLifecycleStatus()
		{
			if (TryGetRecorderIssue(out string recorderIssue))
			{
				recorderHealthText = "  " + recorderIssue;
			}
			else
			{
				recorderHealthText = DataRecorder.IsRecording ? "  Recorder: active" : "  Recorder: idle";
			}

			float now = Time.realtimeSinceStartup;
			if (!TimingPatchManager.IsPatched || !PlayerLoopTimings.IsInjected)
			{
				schedulerHealthText = "  Scheduler: unhealthy - PlayerLoop callback is not injected";
			}
			else if (lastFrameEndRealtime < 0f)
			{
				float startupAge = now - schedulerActivatedAt;
				schedulerHealthText = startupAge > SchedulerStaleSeconds ? $"  Scheduler: stale - no frame-end callback for {startupAge:F1}s" : "  Scheduler: starting - awaiting first frame-end callback";
			}
			else
			{
				float callbackAge = now - lastFrameEndRealtime;
				schedulerHealthText = callbackAge > SchedulerStaleSeconds ? $"  Scheduler: stale - last frame-end callback {callbackAge:F1}s ago" : "  Scheduler: healthy";
			}
		}

		private static bool TryGetRecorderIssue(out string issue)
		{
			issue = null;
			object health = GetRecorderProperty("RecorderHealth", "HealthStatus", "Health", "State");
			if (health == null)
			{
				return false;
			}

			string state = health.ToString();
			string normalized = state.ToLowerInvariant();
			if (!normalized.Contains("degrad") && !normalized.Contains("error") && !normalized.Contains("fail") && !normalized.Contains("unhealthy"))
			{
				return false;
			}

			object detail = GetRecorderProperty("HealthMessage", "StatusMessage", "LastError", "LastFailure");
			string message = detail == null ? string.Empty : detail.ToString();
			string prefix = normalized.Contains("degrad") ? "Recorder degraded" : "Recorder error";
			issue = string.IsNullOrEmpty(message) ? prefix + ": " + state : prefix + ": " + message;
			return true;
		}

		private static object GetRecorderProperty(params string[] names)
		{
			for (int i = 0; i < names.Length; i++)
			{
				PropertyInfo property = typeof(DataRecorder).GetProperty(names[i], BindingFlags.Public | BindingFlags.Static);
				if (property != null && property.GetIndexParameters().Length == 0)
				{
					try
					{
						return property.GetValue(null, null);
					}
					catch (Exception)
					{
						return null;
					}
				}
			}
			return null;
		}

		private void QueueFailure(string context, Exception exception)
		{
			if (pendingFailureException == null)
			{
				pendingFailureContext = context;
				pendingFailureException = exception;
			}
		}

		private void FailClosed(string context, Exception exception)
		{
			if (handlingDisplayFailure)
			{
				return;
			}

			handlingDisplayFailure = true;
			string detail = exception == null ? "unknown error" : exception.Message;
			UnityEngine.Debug.LogError((object)("[OniProfiler] " + context + " failed; overlay and timing patches are being deactivated: " + exception));
			bool wasValidationCapture = DataRecorder.IsValidationCapture;
			IsVisible = false;
			try
			{
				inputBlocker?.SetVisible(visible: false);
				CancelResize();
				ReleasePointerInput();
			}
			catch (Exception cleanupError)
			{
				UnityEngine.Debug.LogWarning((object)("[OniProfiler] Input cleanup failed: " + cleanupError.Message));
			}

			try
			{
				OnRecordingFinalizing(wasValidationCapture);
				if (DataRecorder.IsRecording)
				{
					DataRecorder.StopRecording();
				}
			}
			catch (Exception cleanupError)
			{
				UnityEngine.Debug.LogWarning((object)("[OniProfiler] Recorder cleanup failed: " + cleanupError.Message));
			}

			try
			{
				StopControlledValidationWorkload();
				PlayerLoopTimings.SetFrameEndCallback(null);
				TimingPatchManager.RemovePatches();
			}
			catch (Exception cleanupError)
			{
				UnityEngine.Debug.LogError((object)("[OniProfiler] Timing patch cleanup failed: " + cleanupError));
			}

			try
			{
				if (restoreProbeSettingsAfterValidation)
				{
					RestoreProbeSettingsAfterValidation();
				}
			}
			catch (Exception cleanupError)
			{
				UnityEngine.Debug.LogWarning((object)("[OniProfiler] Probe setting cleanup failed: " + cleanupError.Message));
			}

			operationStatus = "Overlay disabled after " + context + " error: " + detail;
			pendingFailureContext = null;
			pendingFailureException = null;
			handlingDisplayFailure = false;
		}

		private void ConsumeMouseEventsInsideWindow()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Invalid comparison between Unknown and I4
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			Event current = Event.current;
			if (current != null && current.type != EventType.Used && IsMouseEvent(current) && IsPointerInsideWindow())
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

		internal static bool TryConsumeGameMouseEvent(KButtonEvent e, bool isDown)
		{
			ProfilerOverlay instance = Instance;
			if ((UnityEngine.Object)(object)instance == (UnityEngine.Object)null || !instance.IsVisible || e == null)
			{
				return false;
			}

			return !instance.physicalMouseRoutingObserved && instance.ShouldConsumeGameMouseEvent(e, isDown);
		}

		internal static bool TryConsumeGameMouseEvent(KKeyCode key, bool isDown)
		{
			ProfilerOverlay instance = Instance;
			if ((UnityEngine.Object)(object)instance == (UnityEngine.Object)null || !instance.IsVisible)
			{
				return false;
			}

			instance.physicalMouseRoutingObserved = true;
			return instance.ShouldConsumePhysicalMouseEvent(key, isDown);
		}

		internal static bool IsPointerOverVisibleWindow()
		{
			ProfilerOverlay instance = Instance;
			return (UnityEngine.Object)(object)instance != (UnityEngine.Object)null && instance.IsVisible && instance.IsPointerInsideWindow();
		}

		internal static bool IsPhysicalScreenPointOverVisibleWindow(Vector2 screenPoint)
		{
			ProfilerOverlay instance = Instance;
			return (UnityEngine.Object)(object)instance != (UnityEngine.Object)null && instance.IsVisible && instance.ContainsPhysicalScreenPoint(screenPoint);
		}

		internal static bool TryHandleToggle(KButtonEvent e)
		{
			ProfilerOverlay instance = Instance;
			if ((UnityEngine.Object)(object)instance == (UnityEngine.Object)null || e == null || OniProfilerMod.ToggleAction == null || !e.IsAction(OniProfilerMod.ToggleAction.GetKAction()))
			{
				return false;
			}
			if (e.Consumed)
			{
				return true;
			}

			if (instance.IsVisible)
			{
				instance.Hide();
			}
			else
			{
				instance.Show();
			}
			UnityEngine.Debug.Log((object)("[OniProfiler] Toggle action received; overlay " + (instance.IsVisible ? "shown." : "hidden.")));
			return true;
		}

		private bool ShouldConsumeGameMouseEvent(KButtonEvent e, bool isDown)
		{
			if (!TryGetMouseKey(e, out KKeyCode key))
			{
				return false;
			}

			return ShouldConsumePhysicalMouseEvent(key, isDown);
		}

		private bool ShouldConsumePhysicalMouseEvent(KKeyCode key, bool isDown)
		{
			bool pointerInside = IsPointerInsideWindow();
			if (key == KKeyCode.MouseScrollDown || key == KKeyCode.MouseScrollUp)
			{
				return pointerInside;
			}

			int buttonIndex = GetMouseButtonIndex(key);
			if (buttonIndex < 0)
			{
				return false;
			}

			int buttonMask = 1 << buttonIndex;
			bool wasCaptured = (capturedMouseButtons & buttonMask) != 0;
			if (isDown && pointerInside)
			{
				capturedMouseButtons |= buttonMask;
				CancelActiveGameMouseInteractions();
				return true;
			}
			if (!isDown && wasCaptured)
			{
				capturedMouseButtons &= ~buttonMask;
				return true;
			}

			return false;
		}

		private bool TryGetMouseKey(KButtonEvent e, out KKeyCode key)
		{
			if (ReferenceEquals(lastClassifiedInputEvent, e))
			{
				key = lastClassifiedMouseKey;
				return lastClassifiedWasMouse;
			}

			key = KKeyCode.None;
			KInputController controller = e.Controller;
			bool isMouse = controller != null && !controller.IsGamepad;
			if (isMouse)
			{
				global::Action action = e.GetAction();
				if (action != global::Action.NumActions)
				{
					key = controller.GetInputForAction(action);
					isMouse = GetMouseButtonIndex(key) >= 0 || key == KKeyCode.MouseScrollDown || key == KKeyCode.MouseScrollUp;
				}
				else
				{
					isMouse = false;
				}
			}

			lastClassifiedInputEvent = e;
			lastClassifiedWasMouse = isMouse;
			lastClassifiedMouseKey = key;
			return isMouse;
		}

		internal static bool IsMouseInputKey(KKeyCode key)
		{
			return IsMouseButtonKey(key) || key == KKeyCode.MouseScrollDown || key == KKeyCode.MouseScrollUp;
		}

		internal static bool IsMouseButtonKey(KKeyCode key)
		{
			return GetMouseButtonIndex(key) >= 0;
		}

		private static int GetMouseButtonIndex(KKeyCode key)
		{
			switch (key)
			{
			case KKeyCode.Mouse0:
				return 0;
			case KKeyCode.Mouse1:
				return 1;
			case KKeyCode.Mouse2:
				return 2;
			case KKeyCode.Mouse3:
				return 3;
			case KKeyCode.Mouse4:
				return 4;
			case KKeyCode.Mouse5:
				return 5;
			case KKeyCode.Mouse6:
				return 6;
			default:
				return -1;
			}
		}

		private static void CancelActiveGameMouseInteractions()
		{
			if ((UnityEngine.Object)(object)PlayerController.Instance != (UnityEngine.Object)null)
			{
				PlayerController.Instance.CancelDragging();
			}

			CameraController camera = CameraController.Instance;
			if ((UnityEngine.Object)(object)camera != (UnityEngine.Object)null && !camera.DisableUserCameraControl)
			{
				camera.DisableUserCameraControl = true;
				camera.DisableUserCameraControl = false;
			}
		}

		private void ReleasePointerInput()
		{
			capturedMouseButtons = 0;
			physicalMouseRoutingObserved = false;
			lastClassifiedInputEvent = null;
			lastClassifiedWasMouse = false;
			lastClassifiedMouseKey = KKeyCode.None;
		}

		internal bool IsPointerInsideWindow()
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			Vector3 mousePosition = Input.mousePosition;
			return ContainsPhysicalScreenPoint(new Vector2(mousePosition.x, mousePosition.y));
		}

		private bool ContainsPhysicalScreenPoint(Vector2 screenPoint)
		{
			return windowRect.Contains(new Vector2(screenPoint.x, (float)Screen.height - screenPoint.y));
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
