using Newtonsoft.Json;
using PeterHan.PLib.Options;

namespace OniProfiler.Config
{
	[JsonObject(/*Could not decode attribute arguments.*/)]
	[ModInfo("OniProfiler", "https://github.com/shikyo13/oni-profiler", false)]
	public sealed class OniProfilerOptions : SingletonOptions<OniProfilerOptions>
	{
		[Option("History Depth", "Number of frames to keep in the timing ring buffer.", "General")]
		[Limit(60.0, 600.0)]
		[JsonProperty]
		public int HistoryDepth { get; set; } = 300;

		[Option("Frame Time Alert (ms)", "Alert when frame time exceeds this value.", "Alerts")]
		[Limit(16.0, 100.0)]
		[JsonProperty]
		public float FrameTimeAlertMs { get; set; } = 33f;

		[Option("Sim Tick Alert (ms)", "Alert when sim tick exceeds this value.", "Alerts")]
		[Limit(5.0, 50.0)]
		[JsonProperty]
		public float SimTickAlertMs { get; set; } = 12f;

		[Option("Pickupable Count Alert", "Alert when the total number of Pickupable components exceeds this value. This includes loose and stored items.", "Alerts")]
		[Limit(100.0, 5000.0)]
		[JsonProperty]
		public int DebrisCountAlert { get; set; } = 500;

		[Option("Jet Suit Alert", "Alert when flying duplicants exceed this count.", "Alerts")]
		[Limit(1.0, 50.0)]
		[JsonProperty]
		public int JetSuitAlert { get; set; } = 8;

		[Option("Non-Dupe Brain Alert", "Alert when active Brain components excluding live duplicants exceed this value. This includes critters and other AI actors.", "Alerts")]
		[Limit(50.0, 1000.0)]
		[JsonProperty]
		public int CritterCountAlert { get; set; } = 200;

		[Option("Gen2 GC Alert", "Alert on Gen2 garbage collections (major stutter source).", "Alerts")]
		[JsonProperty]
		public bool Gen2GCAlert { get; set; } = true;

		[Option("Spike Threshold (ms)", "Frames slower than this are captured as spikes with full per-system breakdown.", "Alerts")]
		[Limit(16.0, 200.0)]
		[JsonProperty]
		public float SpikeThresholdMs { get; set; } = 33f;

		[Option("Deep Bulk Update Attribution", "Patch every remaining MonoBehaviour Update method for owner attribution. High overhead, use only during focused captures.", "Overhead")]
		[JsonProperty]
		public bool EnableBulkUpdateAttribution { get; set; }

		[Option("Detailed System Timings", "Patch ONI simulation, AI, world, and rendering methods. Keep disabled for low-overhead frame, GC, census, and PlayerLoop observation.", "Overhead")]
		[JsonProperty]
		public bool EnableSystemDetail { get; set; }

		[Option("Coroutine Attribution", "Patch StartCoroutine to count coroutine starts by IEnumerator type. Adds overhead when coroutines are created.", "Overhead")]
		[JsonProperty]
		public bool EnableCoroutineAttribution { get; set; }

		[Option("Per-System Allocation Tracking", "Use per-thread allocation counters around timed systems. Adds overhead and nested systems can overlap, so use it only for allocation investigations.", "Overhead")]
		[JsonProperty]
		public bool EnablePerSystemAllocationTracking { get; set; }

		[Option("Dump PlayerLoop On Open", "Write the Unity PlayerLoop tree to the log and profiler folder when the panel opens.", "Overhead")]
		[JsonProperty]
		public bool DumpPlayerLoopOnOpen { get; set; }
	}
}
