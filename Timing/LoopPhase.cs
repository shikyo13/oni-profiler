namespace OniProfiler.Timing
{
	public enum LoopPhase
	{
		Initialization,
		EarlyUpdate,
		FixedUpdate,
		PreUpdate,
		Update,
		PreLateUpdate,
		PostLateUpdate,
		UpdateScriptRun,
		UpdateDirector,
		UpdateCoroutines,
		TimeUpdate,
		COUNT
	}
}
