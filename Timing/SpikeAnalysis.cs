using System;

namespace OniProfiler.Timing
{
	public static class SpikeAnalysis
	{
		private static readonly LoopPhase[] TopLevelPhases = new LoopPhase[8]
		{
			LoopPhase.TimeUpdate,
			LoopPhase.Initialization,
			LoopPhase.EarlyUpdate,
			LoopPhase.FixedUpdate,
			LoopPhase.PreUpdate,
			LoopPhase.Update,
			LoopPhase.PreLateUpdate,
			LoopPhase.PostLateUpdate
		};

		public static bool TryGetUnaccountedMs(SpikeEvent spike, out double unaccountedMs)
		{
			unaccountedMs = 0.0;
			bool[] phaseObserved = spike.PhaseObserved ?? spike.PhaseAvailable;
			if (spike.PhaseMs == null || phaseObserved == null)
			{
				return false;
			}

			double measuredMs = 0.0;
			for (int i = 0; i < TopLevelPhases.Length; i++)
			{
				int phaseIndex = (int)TopLevelPhases[i];
				if (phaseIndex >= spike.PhaseMs.Length || phaseIndex >= phaseObserved.Length || !phaseObserved[phaseIndex])
				{
					return false;
				}
				measuredMs += Math.Max(0.0, spike.PhaseMs[phaseIndex]);
			}
			double toleranceMs = Math.Max(1.0, spike.TotalMs * 0.05);
			if (measuredMs > spike.TotalMs + toleranceMs)
			{
				return false;
			}
			unaccountedMs = Math.Max(0.0, spike.TotalMs - measuredMs);
			return true;
		}

		public static double GetObservedMainThreadContributorSumMs(SpikeEvent spike)
		{
			if (spike.SystemMs == null)
			{
				return 0.0;
			}

			double total = 0.0;
			int count = Math.Min(spike.SystemMs.Length, (int)TimingKey.COUNT);
			for (int i = 0; i < count; i++)
			{
				TimingKey key = (TimingKey)i;
				if (key == TimingKey.GameUpdate || key == TimingKey.GameLateUpdate || key == TimingKey.OniProfilerSelf || !TimingKeyMetadata.IsAdditiveToMainThreadContributorSum(key))
				{
					continue;
				}
				if (spike.TimingCallCounts != null && (i >= spike.TimingCallCounts.Length || spike.TimingCallCounts[i] <= 0))
				{
					continue;
				}
				total += Math.Max(0.0, spike.SystemMs[i]);
			}
			return total;
		}
	}
}
