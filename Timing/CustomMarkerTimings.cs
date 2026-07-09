using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using OniProfiler.Recording;

namespace OniProfiler.Timing
{
	public static class CustomMarkerTimings
	{
		private struct MarkerTotals
		{
			public double TimingMs;

			public int TimingCount;

			public double CounterValue;

			public int CounterCount;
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

		private const int MaxLabelPartLength = 64;

		private const int DefaultTopCount = 5;

		private static readonly object sync = new object();

		private static readonly Dictionary<string, MarkerTotals> current = new Dictionary<string, MarkerTotals>(StringComparer.Ordinal);

		private static readonly List<TaggedValue> scratch = new List<TaggedValue>(128);

		private static readonly double ticksToMs = 1000.0 / (double)Stopwatch.Frequency;

		public static bool IsEnabled => DataRecorder.IsRecording;

		public static string TimingTop5 { get; private set; } = string.Empty;

		public static string CounterTop5 { get; private set; } = string.Empty;

		public static long Begin(string owner, string marker)
		{
			if (!IsEnabled || !IsValid(owner) || !IsValid(marker))
			{
				return 0L;
			}
			return Stopwatch.GetTimestamp();
		}

		public static void End(string owner, string marker, long startTimestamp)
		{
			if (startTimestamp <= 0 || !IsEnabled || !IsValid(owner) || !IsValid(marker))
			{
				return;
			}
			double num = (double)(Stopwatch.GetTimestamp() - startTimestamp) * ticksToMs;
			if (num <= 0.0)
			{
				return;
			}
			string key = BuildLabel(owner, marker);
			lock (sync)
			{
				if (current.TryGetValue(key, out var value) || current.Count < 128)
				{
					value.TimingMs += num;
					value.TimingCount++;
					current[key] = value;
				}
			}
		}

		public static void AddValue(string owner, string marker, double value)
		{
			if (!IsEnabled || !IsValid(owner) || !IsValid(marker) || double.IsNaN(value) || double.IsInfinity(value))
			{
				return;
			}
			string key = BuildLabel(owner, marker);
			lock (sync)
			{
				if (current.TryGetValue(key, out var value2) || current.Count < 128)
				{
					value2.CounterValue += value;
					value2.CounterCount++;
					current[key] = value2;
				}
			}
		}

		public static void CommitFrame()
		{
			lock (sync)
			{
				TimingTop5 = BuildTop(useTiming: true, 5);
				CounterTop5 = BuildTop(useTiming: false, 5);
				current.Clear();
			}
		}

		public static void Reset()
		{
			lock (sync)
			{
				current.Clear();
				TimingTop5 = string.Empty;
				CounterTop5 = string.Empty;
			}
		}

		private static string BuildTop(bool useTiming, int maxCount)
		{
			scratch.Clear();
			foreach (KeyValuePair<string, MarkerTotals> item in current)
			{
				double num = (useTiming ? item.Value.TimingMs : item.Value.CounterValue);
				if (num > 0.0001)
				{
					scratch.Add(new TaggedValue(item.Key, num));
				}
			}
			if (scratch.Count == 0)
			{
				return string.Empty;
			}
			scratch.Sort((TaggedValue a, TaggedValue b) => b.Value.CompareTo(a.Value));
			int num2 = Math.Min(maxCount, scratch.Count);
			StringBuilder stringBuilder = new StringBuilder(num2 * 32);
			for (int num3 = 0; num3 < num2; num3++)
			{
				if (num3 > 0)
				{
					stringBuilder.Append('|');
				}
				stringBuilder.Append(scratch[num3].Label);
				stringBuilder.Append(':');
				stringBuilder.Append(scratch[num3].Value.ToString("F3", CultureInfo.InvariantCulture));
			}
			return stringBuilder.ToString();
		}

		private static bool IsValid(string value)
		{
			return !string.IsNullOrWhiteSpace(value);
		}

		private static string BuildLabel(string owner, string marker)
		{
			return SanitizePart(owner) + "." + SanitizePart(marker);
		}

		private static string SanitizePart(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
			{
				return "unknown";
			}
			int num = Math.Min(value.Length, 64);
			StringBuilder stringBuilder = new StringBuilder(num);
			for (int i = 0; i < num; i++)
			{
				char c = value[i];
				if (c == ',' || c == '|' || c == ':' || char.IsControl(c))
				{
					stringBuilder.Append('_');
				}
				else
				{
					stringBuilder.Append(c);
				}
			}
			return stringBuilder.ToString();
		}
	}
}
