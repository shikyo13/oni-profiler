using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using OniProfiler.Recording;

namespace OniProfiler.Timing
{
	public static class CustomMarkerTimings
	{
		private struct MarkerKey : IEquatable<MarkerKey>
		{
			public readonly string Owner;

			public readonly string Marker;

			public MarkerKey(string owner, string marker)
			{
				Owner = owner;
				Marker = marker;
			}

			public bool Equals(MarkerKey other)
			{
				return string.Equals(Owner, other.Owner, StringComparison.Ordinal)
					&& string.Equals(Marker, other.Marker, StringComparison.Ordinal);
			}

			public override bool Equals(object obj)
			{
				return obj is MarkerKey other && Equals(other);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					int hash = Owner == null ? 0 : StringComparer.Ordinal.GetHashCode(Owner);
					return (hash * 397) ^ (Marker == null ? 0 : StringComparer.Ordinal.GetHashCode(Marker));
				}
			}
		}

		private struct MarkerTotals
		{
			public string Label;

			public double TimingMs;

			public int TimingCount;

			public double CounterValue;

			public int CounterCount;
		}

		private struct TimingToken
		{
			public readonly long StartTimestamp;

			public readonly int Generation;

			public readonly MarkerKey Key;

			public TimingToken(long startTimestamp, int generation, MarkerKey key)
			{
				StartTimestamp = startTimestamp;
				Generation = generation;
				Key = key;
			}
		}

		private struct TaggedValue
		{
			public readonly string Label;

			public readonly double Value;

			public TaggedValue(string label, double value)
			{
				Label = label;
				Value = value;
			}
		}

		private const int MaxMarkersPerFrame = 128;

		private const int MaxActiveTimings = 1024;

		private const int MaxCachedLabels = 256;

		private const int MaxLabelPartLength = 64;

		private const int MaxLabelLength = 128;

		private const int DefaultTopCount = 5;

		private static readonly object sync = new object();

		private static readonly Dictionary<MarkerKey, MarkerTotals> current = new Dictionary<MarkerKey, MarkerTotals>(MaxMarkersPerFrame);

		private static readonly Dictionary<MarkerKey, string> labelCache = new Dictionary<MarkerKey, string>(MaxCachedLabels);

		private static readonly Dictionary<long, TimingToken> activeTimings = new Dictionary<long, TimingToken>(64);

		private static readonly List<TaggedValue> scratch = new List<TaggedValue>(MaxMarkersPerFrame);

		private static readonly StringBuilder output = new StringBuilder(256);

		private static readonly double ticksToMs = 1000.0 / Stopwatch.Frequency;

		private static bool recordingActive;

		private static int recordingGeneration;

		private static long nextToken;

		private static int currentTimingObservedCount;

		private static int currentTimingDroppedCount;

		private static int currentCounterObservedCount;

		private static int currentCounterDroppedCount;

		static CustomMarkerTimings()
		{
			recordingActive = DataRecorder.IsRecording;
			recordingGeneration = recordingActive ? 1 : 0;
			DataRecorder.RecordingStopped += OnRecordingStopped;
		}

		public static bool IsEnabled => DataRecorder.IsRecording;

		public static int RecordingGeneration
		{
			get
			{
				lock (sync)
				{
					RefreshRecordingStateLocked();
					return recordingGeneration;
				}
			}
		}

		public static int TimingObservedCount { get; private set; }

		public static int TimingDroppedCount { get; private set; }

		public static int CounterObservedCount { get; private set; }

		public static int CounterDroppedCount { get; private set; }

		public static int ObservedCount => TimingObservedCount + CounterObservedCount;

		public static int DroppedCount => TimingDroppedCount + CounterDroppedCount;

		public static int FrameObservedCount => ObservedCount;

		public static int FrameDroppedCount => DroppedCount;

		public static string TimingTop5 { get; private set; } = string.Empty;

		public static string CounterTop5 { get; private set; } = string.Empty;

		public static long Begin(string owner, string marker)
		{
			if (!IsEnabled)
			{
				return 0L;
			}

			lock (sync)
			{
				if (!RefreshRecordingStateLocked())
				{
					return 0L;
				}
				if (!IsValid(owner) || !IsValid(marker) || activeTimings.Count >= MaxActiveTimings)
				{
					currentTimingDroppedCount++;
					return 0L;
				}

				long token = GetNextTokenLocked();
				activeTimings.Add(token, new TimingToken(Stopwatch.GetTimestamp(), recordingGeneration, new MarkerKey(owner, marker)));
				return token;
			}
		}

		public static void End(string owner, string marker, long timingToken)
		{
			if (timingToken <= 0L || !IsEnabled)
			{
				return;
			}

			lock (sync)
			{
				if (!RefreshRecordingStateLocked())
				{
					return;
				}

				if (!activeTimings.TryGetValue(timingToken, out TimingToken token))
				{
					currentTimingDroppedCount++;
					return;
				}
				activeTimings.Remove(timingToken);

				MarkerKey key = new MarkerKey(owner, marker);
				if (token.Generation != recordingGeneration || !token.Key.Equals(key) || !IsValid(owner) || !IsValid(marker))
				{
					currentTimingDroppedCount++;
					return;
				}

				long elapsedTicks = Stopwatch.GetTimestamp() - token.StartTimestamp;
				if (elapsedTicks <= 0L || !TryGetTotalsLocked(key, out MarkerTotals totals))
				{
					currentTimingDroppedCount++;
					return;
				}

				totals.TimingMs += elapsedTicks * ticksToMs;
				totals.TimingCount++;
				current[key] = totals;
				currentTimingObservedCount++;
			}
		}

		public static void AddValue(string owner, string marker, double value)
		{
			if (!IsEnabled)
			{
				return;
			}

			lock (sync)
			{
				if (!RefreshRecordingStateLocked())
				{
					return;
				}
				if (!IsValid(owner) || !IsValid(marker) || double.IsNaN(value) || double.IsInfinity(value))
				{
					currentCounterDroppedCount++;
					return;
				}

				MarkerKey key = new MarkerKey(owner, marker);
				if (!TryGetTotalsLocked(key, out MarkerTotals totals))
				{
					currentCounterDroppedCount++;
					return;
				}
				totals.CounterValue += value;
				totals.CounterCount++;
				current[key] = totals;
				currentCounterObservedCount++;
			}
		}

		public static void CommitFrame()
		{
			lock (sync)
			{
				RefreshRecordingStateLocked();
				TimingTop5 = BuildTop(useTiming: true, DefaultTopCount);
				CounterTop5 = BuildTop(useTiming: false, DefaultTopCount);
				TimingObservedCount = currentTimingObservedCount;
				TimingDroppedCount = currentTimingDroppedCount;
				CounterObservedCount = currentCounterObservedCount;
				CounterDroppedCount = currentCounterDroppedCount;
				currentTimingObservedCount = 0;
				currentTimingDroppedCount = 0;
				currentCounterObservedCount = 0;
				currentCounterDroppedCount = 0;
				current.Clear();
			}
		}

		public static void Reset()
		{
			lock (sync)
			{
				current.Clear();
				activeTimings.Clear();
				currentTimingObservedCount = 0;
				currentTimingDroppedCount = 0;
				currentCounterObservedCount = 0;
				currentCounterDroppedCount = 0;
				TimingObservedCount = 0;
				TimingDroppedCount = 0;
				CounterObservedCount = 0;
				CounterDroppedCount = 0;
				TimingTop5 = string.Empty;
				CounterTop5 = string.Empty;
			}
		}

		private static bool TryGetTotalsLocked(MarkerKey key, out MarkerTotals totals)
		{
			if (current.TryGetValue(key, out totals))
			{
				return true;
			}
			if (current.Count >= MaxMarkersPerFrame || !TryGetLabelLocked(key, out string label))
			{
				return false;
			}
			totals = new MarkerTotals { Label = label };
			return true;
		}

		private static bool TryGetLabelLocked(MarkerKey key, out string label)
		{
			if (labelCache.TryGetValue(key, out label))
			{
				return true;
			}
			if (labelCache.Count >= MaxCachedLabels)
			{
				label = null;
				return false;
			}
			label = BuildLabel(key.Owner, key.Marker);
			labelCache.Add(key, label);
			return true;
		}

		private static string BuildTop(bool useTiming, int maxCount)
		{
			scratch.Clear();
			foreach (KeyValuePair<MarkerKey, MarkerTotals> item in current)
			{
				double value = useTiming ? item.Value.TimingMs : item.Value.CounterValue;
				if ((useTiming && value > 0.0001) || (!useTiming && Math.Abs(value) > 0.0001))
				{
					scratch.Add(new TaggedValue(item.Value.Label, value));
				}
			}
			if (scratch.Count == 0)
			{
				return string.Empty;
			}
			scratch.Sort((TaggedValue a, TaggedValue b) => Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)));
			int count = Math.Min(maxCount, scratch.Count);
			output.Clear();
			for (int i = 0; i < count; i++)
			{
				if (i > 0)
				{
					output.Append('|');
				}
				output.Append(scratch[i].Label);
				output.Append(':');
				output.Append(scratch[i].Value.ToString("F3", CultureInfo.InvariantCulture));
			}
			return output.ToString();
		}

		private static bool RefreshRecordingStateLocked()
		{
			bool isRecording = DataRecorder.IsRecording;
			if (isRecording && !recordingActive)
			{
				recordingGeneration = recordingGeneration == int.MaxValue ? 1 : recordingGeneration + 1;
				recordingActive = true;
				activeTimings.Clear();
				current.Clear();
				currentTimingObservedCount = 0;
				currentTimingDroppedCount = 0;
				currentCounterObservedCount = 0;
				currentCounterDroppedCount = 0;
			}
			else if (!isRecording && recordingActive)
			{
				recordingActive = false;
				activeTimings.Clear();
			}
			return isRecording;
		}

		private static void OnRecordingStopped(bool wasValidationCapture)
		{
			lock (sync)
			{
				recordingActive = false;
				activeTimings.Clear();
				current.Clear();
				currentTimingObservedCount = 0;
				currentTimingDroppedCount = 0;
				currentCounterObservedCount = 0;
				currentCounterDroppedCount = 0;
			}
		}

		private static long GetNextTokenLocked()
		{
			do
			{
				nextToken = nextToken == long.MaxValue ? 1L : nextToken + 1L;
			}
			while (activeTimings.ContainsKey(nextToken));
			return nextToken;
		}

		private static bool IsValid(string value)
		{
			return !string.IsNullOrWhiteSpace(value);
		}

		private static string BuildLabel(string owner, string marker)
		{
			StringBuilder identity = new StringBuilder(owner.Length + marker.Length + 24);
			identity.Append(owner.Length).Append('#').Append(owner).Append(marker.Length).Append('#').Append(marker);
			string hash = ComputeStableHash(identity.ToString());
			int prefixLimit = MaxLabelLength - hash.Length - 1;
			StringBuilder label = new StringBuilder(MaxLabelLength);
			AppendSafePart(label, owner, Math.Min(MaxLabelPartLength, prefixLimit - 2));
			label.Append('.');
			AppendSafePart(label, marker, Math.Min(MaxLabelPartLength, prefixLimit - label.Length));
			label.Append('~').Append(hash);
			return label.ToString();
		}

		private static void AppendSafePart(StringBuilder builder, string value, int maxCharacters)
		{
			int count = Math.Min(value.Length, Math.Max(0, maxCharacters));
			for (int i = 0; i < count; i++)
			{
				char c = value[i];
				builder.Append(IsLabelDelimiter(c) ? '_' : c);
			}
		}

		private static bool IsLabelDelimiter(char c)
		{
			return c == ',' || c == '|' || c == ':' || c == ';' || c == '=' || char.IsControl(c);
		}

		private static string ComputeStableHash(string value)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(value);
			byte[] digest;
			using (SHA256 sha = SHA256.Create())
			{
				digest = sha.ComputeHash(bytes);
			}
			const string hex = "0123456789ABCDEF";
			char[] result = new char[24];
			for (int i = 0; i < result.Length / 2; i++)
			{
				result[i * 2] = hex[digest[i] >> 4];
				result[i * 2 + 1] = hex[digest[i] & 15];
			}
			return new string(result);
		}
	}
}
