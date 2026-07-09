using OniProfiler.Timing;

namespace OniProfiler
{
	public static class CustomProfilerMarkers
	{
		public static bool IsEnabled => CustomMarkerTimings.IsEnabled;

		public static long Begin(string owner, string marker)
		{
			return CustomMarkerTimings.Begin(owner, marker);
		}

		public static void End(string owner, string marker, long startTimestamp)
		{
			CustomMarkerTimings.End(owner, marker, startTimestamp);
		}

		public static void Increment(string owner, string marker, double amount = 1.0)
		{
			CustomMarkerTimings.AddValue(owner, marker, amount);
		}

		public static void AddValue(string owner, string marker, double value)
		{
			CustomMarkerTimings.AddValue(owner, marker, value);
		}
	}
}
