namespace OniProfiler.Memory
{
	public struct GCData
	{
		public double HeapSizeMB;

		public double AllocationRateKBps;

		public int Gen0Delta;

		public int Gen1Delta;

		public int Gen2Delta;

		public float TimeSinceLastGen2;

		public float AvgGen2Interval;
	}
}
