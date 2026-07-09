namespace OniProfiler.Timing
{
	public struct SpikeEvent
	{
		public float WallTime;

		public double TotalMs;

		public double WallClockCycleMs;

		public double[] SystemMs;

		public double[] AllocKB;

		public bool Gen2GC;

		public double InterFrameGapMs;

		public bool GCDuringGameLogic;

		public double[] PhaseMs;

		public string BulkTop5;

		public string BulkOwners;

		public string CustomTimingTop5;

		public string CustomCounterTop5;

		public string CoroutineTop5;

		public int CoroutineTotal;
	}
}
