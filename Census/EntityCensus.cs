using System.Reflection;
using HarmonyLib;

namespace OniProfiler.Census
{
    public static class EntityCensus
    {
        private static readonly FieldInfo solidSoaField =
            AccessTools.Field(typeof(SolidConduitFlow), "soaInfo");

        public static EntityCensusData Current { get; private set; }

        public static void Update()
        {
            var data = new EntityCensusData();
            var game = Game.Instance;
            if (game == null)
            {
                Current = data;
                return;
            }

            var liveMinions = Components.LiveMinionIdentities.Items;
            data.DupeCount = liveMinions?.Count ?? 0;

            int totalBrains = Components.Brains.Items?.Count ?? 0;
            data.CritterCount = totalBrains > data.DupeCount
                ? totalBrains - data.DupeCount
                : 0;

            data.DebrisCount = Components.Pickupables.Items?.Count ?? 0;
            data.BuildingCount = Components.BuildingCompletes.Items?.Count ?? 0;
            data.GasPipeSegments = game.gasConduitFlow?.soaInfo?.NumEntries ?? 0;
            data.LiquidPipeSegments = game.liquidConduitFlow?.soaInfo?.NumEntries ?? 0;
            data.ConveyorSegments = GetSolidConduitCount(game.solidConduitFlow);
            data.JetSuitCount = NavTypeBreakdown.CountFlyers(liveMinions);
            data.WalkerCount = data.DupeCount - data.JetSuitCount;

            Current = data;
        }

        private static int GetSolidConduitCount(SolidConduitFlow flow)
        {
            if (flow == null || solidSoaField == null)
                return 0;

            var soaInfo = solidSoaField.GetValue(flow) as SolidConduitFlow.SOAInfo;
            return soaInfo?.NumEntries ?? 0;
        }
    }
}
