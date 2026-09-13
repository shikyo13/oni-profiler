namespace OniProfiler.Timing
{
	public struct SpikeEvent
	{
		public long FrameId;

		public float ThresholdMs;

		public float WallTime;

		public double TotalMs;

		public double UnityUnscaledDeltaMs;

		public double[] SystemMs;

		public bool[] TimingAvailable;

		public bool[] TimingInstalled;

		public long[] TimingCallCounts;

		public double[] AllocKB;

		public bool AllocationAvailable;

		public bool[] AllocationKeyAvailable;

		public long[] AllocationObservationCounts;

		public bool CollectionCountDeltasAvailable;

		public int Gen0CollectionCountDelta;

		public int Gen1CollectionCountDelta;

		public int Gen2CollectionCountDelta;

		public int Gen0Collections
		{
			get => Gen0CollectionCountDelta;
			set => Gen0CollectionCountDelta = value;
		}

		public int Gen1Collections
		{
			get => Gen1CollectionCountDelta;
			set => Gen1CollectionCountDelta = value;
		}

		public int Gen2Collections
		{
			get => Gen2CollectionCountDelta;
			set => Gen2CollectionCountDelta = value;
		}

		public double GameUpdateGapMs;

		public bool GameUpdateGapAvailable;

		public int Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample;

		public bool Gen2CollectionCountWindowAvailable;

		public bool GCSinceGameUpdateStart
		{
			get => Gen2CollectionCountWindowAvailable && Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample > 0;
			set
			{
				Gen2CollectionCountWindowAvailable = true;
				Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample = value ? System.Math.Max(1, Gen2CollectionCountDeltaFromGameUpdateStartToFrameSample) : 0;
			}
		}

		public double[] PhaseMs;

		public bool[] PhaseAvailable;

		public bool[] PhaseInstalled;

		public bool[] PhaseObserved;

		public string BulkTop5;

		public string BulkOwners;

		public string HarmonyPatchOwners;

		public bool BulkAttributionAvailable;

		public int BulkObservedCalls;

		public int BulkDroppedCalls;

		public string CustomTimingTop5;

		public string CustomCounterTop5;

		public int CustomTimingObserved;

		public int CustomTimingDropped;

		public int CustomCounterObserved;

		public int CustomCounterDropped;

		public string CoroutineTop5;

		public int CoroutineTotal;

		public int CoroutineDroppedStarts;

		public bool CoroutineAttributionAvailable;
	}
}
