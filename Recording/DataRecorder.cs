using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KMod;
using OniProfiler.Census;
using OniProfiler.Core;
using OniProfiler.Memory;
using OniProfiler.Reporting;
using OniProfiler.Timing;
using UnityEngine;

namespace OniProfiler.Recording
{
	public static class DataRecorder
	{
		private const float Interval = 1f;

		private static StreamWriter writer;

		private static StreamWriter spikeWriter;

		private static float accumulator;

		private static bool isTimedCapture;

		private static bool isValidationCapture;

		private static float timedCaptureDurationSeconds;

		private static float timedCaptureElapsedSeconds;

		private static int frameCount;

		private static float fpsTimer;

		private static double currentFps;

		private static double intervalMinFrameMs = double.MaxValue;

		private static double intervalMaxFrameMs;

		private static readonly double[] intervalMax = new double[33];

		private static readonly double[] intervalAllocKB = new double[33];

		private static int intervalGen0;

		private static int intervalGen1;

		private static int intervalGen2;

		public static bool IsRecording { get; private set; }

		public static bool IsTimedCapture
		{
			get
			{
				if (IsRecording)
				{
					return isTimedCapture;
				}
				return false;
			}
		}

		public static bool IsValidationCapture
		{
			get
			{
				if (IsRecording)
				{
					return isValidationCapture;
				}
				return false;
			}
		}

		public static float TimedCaptureRemainingSeconds
		{
			get
			{
				if (!IsTimedCapture)
				{
					return 0f;
				}
				return Mathf.Max(0f, timedCaptureDurationSeconds - timedCaptureElapsedSeconds);
			}
		}

		public static string LastCsvPath { get; private set; }

		public static string LastSpikeCsvPath { get; private set; }

		public static string LastSessionInfoPath { get; private set; }

		public static string LastAnalysisPath { get; private set; }

	public static event System.Action<bool> RecordingStopped;

		public static void StartTimedCapture(float durationSeconds = 60f)
		{
			StartTimedCaptureInternal(durationSeconds, validationCapture: false);
		}

		public static void StartValidationCapture(float durationSeconds = 60f)
		{
			StartTimedCaptureInternal(durationSeconds, validationCapture: true);
		}

		private static void StartTimedCaptureInternal(float durationSeconds, bool validationCapture)
		{
			if (!IsRecording)
			{
				isTimedCapture = true;
				isValidationCapture = validationCapture;
				timedCaptureDurationSeconds = Mathf.Max(1f, durationSeconds);
				timedCaptureElapsedSeconds = 0f;
				StartRecording();
				if (!IsRecording)
				{
					isTimedCapture = false;
					isValidationCapture = false;
					timedCaptureDurationSeconds = 0f;
					timedCaptureElapsedSeconds = 0f;
				}
			}
		}

		public static void StartRecording()
		{
			if (IsRecording)
			{
				return;
			}
			try
			{
				string outputDirectory = ProfilerPaths.GetOutputDirectory();
				Directory.CreateDirectory(outputDirectory);
				string text = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
				string text2 = Path.Combine(outputDirectory, "profiler_" + text + ".csv");
				string text3 = Path.Combine(outputDirectory, "profiler_" + text + ".txt");
				string text4 = Path.Combine(outputDirectory, "profiler_" + text + "_spikes.csv");
				LastCsvPath = text2;
				LastSessionInfoPath = text3;
				LastSpikeCsvPath = text4;
				LastAnalysisPath = null;
				WriteSessionInfo(text3);
				writer = new StreamWriter(text2, append: false, Encoding.UTF8);
				WriteColumnHeader();
				writer.Flush();
				spikeWriter = new StreamWriter(text4, append: false, Encoding.UTF8);
				WriteSpikeHeader();
				spikeWriter.Flush();
				accumulator = 0f;
				frameCount = 0;
				fpsTimer = 0f;
				currentFps = 0.0;
				intervalMinFrameMs = double.MaxValue;
				intervalMaxFrameMs = 0.0;
				intervalGen0 = 0;
				intervalGen1 = 0;
				intervalGen2 = 0;
				for (int i = 0; i < 33; i++)
				{
					intervalMax[i] = 0.0;
					intervalAllocKB[i] = 0.0;
				}
				IsRecording = true;
				Debug.Log((object)("[OniProfiler] Recording started: " + text2));
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to start recording: " + ex.Message));
				writer?.Dispose();
				writer = null;
				spikeWriter?.Dispose();
				spikeWriter = null;
			}
		}

		public static void StopRecording()
		{
			StopRecordingInternal(IsTimedCapture, timedCaptureElapsedSeconds >= timedCaptureDurationSeconds);
		}

		private static void StopRecordingInternal(bool wasTimedCapture, bool completedTimedCapture)
		{
			if (!IsRecording)
			{
				return;
			}
			bool flag = isValidationCapture;
			IsRecording = false;
			try
			{
				writer?.Flush();
				writer?.Dispose();
				spikeWriter?.Flush();
				spikeWriter?.Dispose();
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Error closing recording: " + ex.Message));
			}
			writer = null;
			spikeWriter = null;
			isTimedCapture = false;
			isValidationCapture = false;
			timedCaptureDurationSeconds = 0f;
			timedCaptureElapsedSeconds = 0f;
			Debug.Log((object)"[OniProfiler] Recording stopped.");
			if (wasTimedCapture)
			{
				string text = ((!completedTimedCapture) ? AttributionReporter.WriteReport(flag ? "controlled validation capture stopped early" : "timed capture stopped early") : AttributionReporter.WriteReport(flag ? "controlled validation capture complete" : "60-second capture complete"));
				if (flag && !string.IsNullOrEmpty(text))
				{
					ControlledValidationReporter.WriteValidationReport(text);
				}
				if (!string.IsNullOrEmpty(text))
				{
					LastAnalysisPath = CaptureAnalysisReporter.WriteAnalysisReport(text, flag);
				}
			}
			try
			{
				DataRecorder.RecordingStopped?.Invoke(flag);
			}
			catch (Exception ex2)
			{
				Debug.LogWarning((object)("[OniProfiler] Recording stop listener failed: " + ex2.Message));
			}
		}

		public static void RecordFrame(float deltaTime)
		{
			if (!IsRecording)
			{
				return;
			}
			frameCount++;
			fpsTimer += deltaTime;
			FrameTimings instance = FrameTimings.Instance;
			for (int i = 0; i < 33; i++)
			{
				double currentMs = instance.GetCurrentMs((TimingKey)i);
				if (currentMs > intervalMax[i])
				{
					intervalMax[i] = currentMs;
				}
				intervalAllocKB[i] += instance.GetCurrentAllocKB((TimingKey)i);
			}
			double num = (double)deltaTime * 1000.0;
			if (num < intervalMinFrameMs)
			{
				intervalMinFrameMs = num;
			}
			if (num > intervalMaxFrameMs)
			{
				intervalMaxFrameMs = num;
			}
			GCData current = GCMonitor.Current;
			intervalGen0 += current.Gen0Delta;
			intervalGen1 += current.Gen1Delta;
			intervalGen2 += current.Gen2Delta;
			if (fpsTimer >= 0.25f)
			{
				currentFps = (float)frameCount / fpsTimer;
				frameCount = 0;
				fpsTimer = 0f;
			}
			if (IsRecording && SpikeTracker.HasNewSpike)
			{
				WriteSpikeRow();
			}
		}

		public static void Tick(float deltaTime)
		{
			if (IsRecording)
			{
				if (IsTimedCapture)
				{
					timedCaptureElapsedSeconds += deltaTime;
				}
				accumulator += deltaTime;
				if (accumulator >= 1f)
				{
					accumulator -= 1f;
					WriteRow();
				}
				if (IsTimedCapture && timedCaptureElapsedSeconds >= timedCaptureDurationSeconds)
				{
					StopRecordingInternal(wasTimedCapture: true, completedTimedCapture: true);
				}
			}
		}

		private static void WriteSessionInfo(string path)
		{
			try
			{
				string[] obj = new string[14]
				{
					"OniProfiler Recording\n",
					$"Date: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n",
					"Game: ",
					Application.version,
					"\n",
					null,
					null,
					null,
					null,
					null,
					null,
					null,
					null,
					null
				};
				GameClock instance = GameClock.Instance;
				obj[5] = $"Cycle: {((instance != null) ? instance.GetCycle() : 0)}\n";
				obj[6] = "Mods: ";
				obj[7] = GetActiveModList();
				obj[8] = "\n";
				obj[9] = $"GC_Incremental: {GCMonitor.IsIncrementalAvailable}\n";
				obj[10] = "GC_Mode: ";
				obj[11] = GCMonitor.GetCurrentGCMode();
				obj[12] = "\n";
				obj[13] = $"GC_SliceMs: {GCMonitor.IncrementalSliceMs:F3}\n";
				File.WriteAllText(path, string.Concat(obj));
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Failed to write session info: " + ex.Message));
			}
		}

		private static string GetActiveModList()
		{
			try
			{
				Manager val = Global.Instance?.modManager;
				if (val == null)
				{
					return "(unavailable)";
				}
				IEnumerable<string> values = from m in val.mods
					where m.IsActive()
					select m.title into t
					where t != "OniProfiler"
					select t;
				string text = string.Join(", ", values);
				return string.IsNullOrEmpty(text) ? "(none)" : text;
			}
			catch
			{
				return "(unavailable)";
			}
		}

		private static void WriteColumnHeader()
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("Timestamp,Cycle,FPS,FrameMs_min,FrameMs_max");
			for (int i = 0; i < 33; i++)
			{
				stringBuilder.Append($",{(TimingKey)i}_ms");
				stringBuilder.Append($",{(TimingKey)i}_max");
			}
			stringBuilder.Append(",Dupes,Critters,Debris,Buildings");
			stringBuilder.Append(",GasPipes,LiquidPipes,Conveyors");
			stringBuilder.Append(",JetSuits,Walkers");
			stringBuilder.Append(",Sim200msSubs,Sim1000msSubs");
			for (int j = 0; j < 33; j++)
			{
				stringBuilder.Append($",{(TimingKey)j}_alloc_kb");
			}
			stringBuilder.Append(",HeapMB,AllocRateKBps,GC_Gen0,GC_Gen1,GC_Gen2");
			writer.WriteLine(stringBuilder.ToString());
		}

		private static void WriteSpikeHeader()
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("WallTime,FrameMs,GC_Gen2,Unaccounted_ms,InterFrame_ms,GC_InGameLogic");
			for (int i = 0; i < 33; i++)
			{
				stringBuilder.Append($",{(TimingKey)i}_ms");
			}
			for (int j = 0; j < 33; j++)
			{
				stringBuilder.Append($",{(TimingKey)j}_alloc_kb");
			}
			for (int k = 0; k < 10; k++)
			{
				stringBuilder.Append(",Phase_" + PlayerLoopTimings.GetPhaseName((LoopPhase)k) + "_ms");
			}
			stringBuilder.Append(",BulkUpdateTop5,CoroutineStarts,CoroutineTop5,HarmonyPatchMods,BulkUpdateOwners,CustomTimingTop5,CustomCounterTop5,WallClockCycle_ms");
			spikeWriter.WriteLine(stringBuilder.ToString());
		}

		private static void WriteSpikeRow()
		{
			SpikeEvent? lastSpike = SpikeTracker.GetLastSpike();
			if (!lastSpike.HasValue || spikeWriter == null)
			{
				return;
			}
			SpikeEvent value = lastSpike.Value;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(System.DateTime.Now.ToString("HH:mm:ss.fff"));
			stringBuilder.Append(',').Append(value.TotalMs.ToString("F3"));
			stringBuilder.Append(',').Append(value.Gen2GC ? 1 : 0);
			double num = 0.0;
			for (int i = 0; i < 33; i++)
			{
				if (!IsWrapper((TimingKey)i))
				{
					num += value.SystemMs[i];
				}
			}
			stringBuilder.Append(',').Append((value.TotalMs - num).ToString("F3"));
			stringBuilder.Append(',').Append(value.InterFrameGapMs.ToString("F3"));
			stringBuilder.Append(',').Append(value.GCDuringGameLogic ? 1 : 0);
			for (int j = 0; j < 33; j++)
			{
				stringBuilder.Append(',').Append(value.SystemMs[j].ToString("F3"));
			}
			for (int k = 0; k < 33; k++)
			{
				stringBuilder.Append(',').Append((value.AllocKB != null) ? value.AllocKB[k].ToString("F1") : "0");
			}
			for (int l = 0; l < 10; l++)
			{
				stringBuilder.Append(',').Append((value.PhaseMs != null) ? value.PhaseMs[l].ToString("F3") : "0");
			}
			stringBuilder.Append(',').Append(value.BulkTop5 ?? "");
			stringBuilder.Append(',').Append(value.CoroutineTotal);
			stringBuilder.Append(',').Append(value.CoroutineTop5 ?? "");
			stringBuilder.Append(',').Append(ModDetector.GetSpikeAttribution(value));
			stringBuilder.Append(',').Append(value.BulkOwners ?? BulkUpdateTimings.TopOwners ?? "");
			stringBuilder.Append(',').Append(value.CustomTimingTop5 ?? "");
			stringBuilder.Append(',').Append(value.CustomCounterTop5 ?? "");
			stringBuilder.Append(',').Append(value.WallClockCycleMs.ToString("F3"));
			try
			{
				spikeWriter.WriteLine(stringBuilder.ToString());
				spikeWriter.Flush();
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Spike write failed: " + ex.Message));
			}
		}

		private static bool IsWrapper(TimingKey k)
		{
			if (k != TimingKey.GameUpdate && k != TimingKey.GameLateUpdate && k != TimingKey.BrainAdvance && k != TimingKey.SMRender && k != TimingKey.SMRenderEveryTick && k != TimingKey.GlobalLateUpdate)
			{
				return k == TimingKey.KCompSpawnUpdate;
			}
			return true;
		}

		private static void WriteRow()
		{
			FrameTimings instance = FrameTimings.Instance;
			EntityCensusData current = EntityCensus.Current;
			GCData current2 = GCMonitor.Current;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(System.DateTime.Now.ToString("HH:mm:ss"));
			StringBuilder stringBuilder2 = stringBuilder.Append(',');
			GameClock instance2 = GameClock.Instance;
			stringBuilder2.Append((instance2 != null) ? instance2.GetCycle() : 0);
			stringBuilder.Append(',').Append(currentFps.ToString("F1"));
			stringBuilder.Append(',').Append((intervalMinFrameMs < double.MaxValue) ? intervalMinFrameMs.ToString("F3") : "0");
			stringBuilder.Append(',').Append(intervalMaxFrameMs.ToString("F3"));
			for (int i = 0; i < 33; i++)
			{
				stringBuilder.Append(',').Append(instance.GetCurrentMs((TimingKey)i).ToString("F3"));
				stringBuilder.Append(',').Append(intervalMax[i].ToString("F3"));
			}
			stringBuilder.Append(',').Append(current.DupeCount);
			stringBuilder.Append(',').Append(current.CritterCount);
			stringBuilder.Append(',').Append(current.DebrisCount);
			stringBuilder.Append(',').Append(current.BuildingCount);
			stringBuilder.Append(',').Append(current.GasPipeSegments);
			stringBuilder.Append(',').Append(current.LiquidPipeSegments);
			stringBuilder.Append(',').Append(current.ConveyorSegments);
			stringBuilder.Append(',').Append(current.JetSuitCount);
			stringBuilder.Append(',').Append(current.WalkerCount);
			stringBuilder.Append(',').Append(current.Sim200msSubscribers);
			stringBuilder.Append(',').Append(current.Sim1000msSubscribers);
			for (int j = 0; j < 33; j++)
			{
				stringBuilder.Append(',').Append(intervalAllocKB[j].ToString("F1"));
			}
			stringBuilder.Append(',').Append(current2.HeapSizeMB.ToString("F1"));
			stringBuilder.Append(',').Append(current2.AllocationRateKBps.ToString("F0"));
			stringBuilder.Append(',').Append(intervalGen0);
			stringBuilder.Append(',').Append(intervalGen1);
			stringBuilder.Append(',').Append(intervalGen2);
			intervalMinFrameMs = double.MaxValue;
			intervalMaxFrameMs = 0.0;
			intervalGen0 = 0;
			intervalGen1 = 0;
			intervalGen2 = 0;
			for (int k = 0; k < 33; k++)
			{
				intervalMax[k] = 0.0;
				intervalAllocKB[k] = 0.0;
			}
			try
			{
				writer.WriteLine(stringBuilder.ToString());
				writer.Flush();
			}
			catch (Exception ex)
			{
				Debug.LogWarning((object)("[OniProfiler] Write failed, stopping: " + ex.Message));
				StopRecording();
			}
		}
	}
}
