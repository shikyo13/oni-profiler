namespace OniProfiler.Census
{
	public struct EntityCensusData
	{
		public static EntityCensusData Unavailable => new EntityCensusData
		{
			DupeCount = -1,
			NonDupeBrainCount = -1,
			PickupableCount = -1,
			BuildingCount = -1,
			GasPipeSegments = -1,
			LiquidPipeSegments = -1,
			ConveyorSegments = -1,
			JetSuitCount = -1,
			NonHoverDupeCount = -1,
			Sim200msSubscribers = -1,
			Sim1000msSubscribers = -1
		};

		public int DupeCount;

		public int NonDupeBrainCount;

		public int PickupableCount;

		public int BuildingCount;

		public int GasPipeSegments;

		public int LiquidPipeSegments;

		public int ConveyorSegments;

		public int JetSuitCount;

		public int NonHoverDupeCount;

		public int Sim200msSubscribers;

		public int Sim1000msSubscribers;
	}
}
