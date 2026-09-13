namespace OniProfiler.Timing
{
	public enum TimingContributionKind
	{
		MainThread,
		AsyncWorkerNonAdditive
	}

	public enum TimingKey
	{
		GameUpdate,
		GameLateUpdate,
		Sim200ms,
		GasConduit,
		LiquidConduit,
		SolidConduit,
		CircuitFirst,
		CircuitLast,
		EnergySim,
		PathProbe,
		PathProbe_Async,
		NavGridUpdate,
		GroupProberRebuild,
		PathfindingUpdate,
		BrainAdvance,
		FindNextChore,
		FetchUpdatePickups,
		SensorUpdate,
		RoomProber,
		DecorRecalc,
		GameScheduler,
		SMRender,
		SMRenderEveryTick,
		OverlayRefresh,
		GlobalLateUpdate,
		AnimBatchUpdate,
		WorldLateUpdate,
		PropertyTexUpdate,
		KCompSpawnUpdate,
		GlobalUpdate,
		OnDemandUpdate,
		GridVisAreaUpdate,
		OniProfilerSelf,
		COUNT
	}

	public static class TimingKeyMetadata
	{
		public static TimingContributionKind GetContributionKind(TimingKey key)
		{
			return key == TimingKey.PathProbe_Async
				? TimingContributionKind.AsyncWorkerNonAdditive
				: TimingContributionKind.MainThread;
		}

		public static bool IsAsyncWorker(TimingKey key)
		{
			return GetContributionKind(key) == TimingContributionKind.AsyncWorkerNonAdditive;
		}

		public static bool IsAdditiveToMainThreadContributorSum(TimingKey key)
		{
			return !IsAsyncWorker(key);
		}
	}
}
