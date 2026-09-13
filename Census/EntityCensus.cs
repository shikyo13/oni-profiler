using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniProfiler.Census
{
    public static class EntityCensus
    {
		private const float UpdateIntervalSeconds = 0.5f;

        private static readonly FieldInfo solidSoaField =
            AccessTools.Field(typeof(SolidConduitFlow), "soaInfo");

		private static readonly FieldInfo sim200UpdaterField =
			AccessTools.Field(typeof(SimAndRenderScheduler), "sim200ms");

		private static readonly FieldInfo sim1000UpdaterField =
			AccessTools.Field(typeof(SimAndRenderScheduler), "sim1000ms");

		private static readonly FieldInfo sim200HandlesField = FindUpdaterHandlesField(sim200UpdaterField);

		private static readonly FieldInfo sim1000HandlesField = FindUpdaterHandlesField(sim1000UpdaterField);

		private static float nextUpdateTime;

        public static EntityCensusData Current { get; private set; }

		public static int Version { get; private set; }

        public static void Update()
        {
			float now = Time.realtimeSinceStartup;
			if (now < nextUpdateTime)
			{
				return;
			}
			nextUpdateTime = now + UpdateIntervalSeconds;

            var data = EntityCensusData.Unavailable;
            var game = Game.Instance;
            if (game == null)
            {
                Current = data;
				Version++;
                return;
            }

            var liveMinions = Components.LiveMinionIdentities.Items;
            data.DupeCount = liveMinions?.Count ?? -1;

            int totalBrains = Components.Brains.Items?.Count ?? -1;
            if (totalBrains >= 0 && data.DupeCount >= 0)
            {
                data.NonDupeBrainCount = Math.Max(0, totalBrains - data.DupeCount);
            }

            data.PickupableCount = Components.Pickupables.Items?.Count ?? -1;
            data.BuildingCount = Components.BuildingCompletes.Items?.Count ?? -1;
            data.GasPipeSegments = game.gasConduitFlow?.soaInfo?.NumEntries ?? -1;
            data.LiquidPipeSegments = game.liquidConduitFlow?.soaInfo?.NumEntries ?? -1;
            data.ConveyorSegments = GetSolidConduitCount(game.solidConduitFlow);
			if (data.DupeCount >= 0 && NavTypeBreakdown.TryCountFlyers(liveMinions, out int flyerCount))
			{
				data.JetSuitCount = flyerCount;
				data.NonHoverDupeCount = Math.Max(0, data.DupeCount - flyerCount);
			}
			SimAndRenderScheduler scheduler = SimAndRenderScheduler.instance;
			data.Sim200msSubscribers = GetUpdaterCount(scheduler, sim200UpdaterField, sim200HandlesField);
			data.Sim1000msSubscribers = GetUpdaterCount(scheduler, sim1000UpdaterField, sim1000HandlesField);

            Current = data;
			Version++;
        }

		public static void Reset()
		{
			nextUpdateTime = 0f;
			Current = EntityCensusData.Unavailable;
			Version++;
		}

        private static int GetSolidConduitCount(SolidConduitFlow flow)
        {
            if (flow == null || solidSoaField == null)
                return -1;

            var soaInfo = solidSoaField.GetValue(flow) as SolidConduitFlow.SOAInfo;
            return soaInfo?.NumEntries ?? 0;
        }

		private static FieldInfo FindUpdaterHandlesField(FieldInfo updaterField)
		{
			Type updaterType = updaterField?.FieldType;
			return updaterType?.BaseType == null ? null : AccessTools.Field(updaterType.BaseType, "updaterHandles");
		}

		private static int GetUpdaterCount(SimAndRenderScheduler scheduler, FieldInfo updaterField, FieldInfo handlesField)
		{
			if (scheduler == null || updaterField == null || handlesField == null)
			{
				return -1;
			}

			object updater = updaterField.GetValue(scheduler);
			ICollection handles = updater == null ? null : handlesField.GetValue(updater) as ICollection;
			return handles?.Count ?? -1;
		}
    }
}
