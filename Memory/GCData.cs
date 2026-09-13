namespace OniProfiler.Memory
{
	public struct GCData
	{
		public double HeapSizeMB;

		public float HeapSampleAgeSeconds;

		public double AllocationRateKBps;

		public long AllocatedBytesDelta;

		public bool AllocationRateAvailable;

		public bool CollectionCountDeltasAvailable;

		public int Gen0CollectionCountDelta;

		public int Gen1CollectionCountDelta;

		public int Gen2CollectionCountDelta;

		public int Gen0Delta
		{
			get => Gen0CollectionCountDelta;
			set => Gen0CollectionCountDelta = value;
		}

		public int Gen1Delta
		{
			get => Gen1CollectionCountDelta;
			set => Gen1CollectionCountDelta = value;
		}

		public int Gen2Delta
		{
			get => Gen2CollectionCountDelta;
			set => Gen2CollectionCountDelta = value;
		}

		public float SecondsSinceLastGen2CollectionCountIncreaseObserved;

		public float AverageSecondsBetweenGen2CollectionCountIncreaseObservations;

		public float TimeSinceLastGen2
		{
			get => SecondsSinceLastGen2CollectionCountIncreaseObserved;
			set => SecondsSinceLastGen2CollectionCountIncreaseObserved = value;
		}

		public float AvgGen2Interval
		{
			get => AverageSecondsBetweenGen2CollectionCountIncreaseObservations;
			set => AverageSecondsBetweenGen2CollectionCountIncreaseObservations = value;
		}
	}
}
