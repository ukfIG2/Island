using System;

namespace ResortEmpire.Sim
{
    public enum NeedId
    {
        Rooms,
        Drinks,
        Food,
        Relax,
        OceanView
    }

    public enum BuildingId
    {
        Reception,
        Restaurant,
        BeachBar,
        Pool,
        Bungalows,
        Spa             // CAM-46: the VIP building; serves no wave need, has no seats and no Worker
    }

    // Spec (project rules §6): the calm state is AwaitingWave; the i-word is banned project-wide.
    public enum WavePhase
    {
        AwaitingWave,
        WaveIncoming,
        WaveActive,
        WaveResolving,
        WaveComplete
    }

    public enum NeedStatus
    {
        Locked,
        Ok,
        Bottleneck,
        Recovering,
        Satisfied
    }

    // CAM-31: what a growing line needs, so the player can pick the right fix.
    public enum QueueCause
    {
        None,
        NoWorker,       // the building is empty: a Worker fixes it
        TooFewSeats     // the building is staffed and full: only more seats fix it
    }

    // CAM-38: why the worst line of a finished wave grew, for the result screen.
    public enum BottleneckCause
    {
        None,
        Staffing,       // its building stood empty for most of the trouble: a Worker would have fixed it
        Capacity        // it was staffed but too small for the crowd: more seats would have
    }

    public static class BuildingNeeds
    {
        // CAM-46: the buildings that serve a wave need, in enum order. The Spa is not one of them.
        public static readonly BuildingId[] WaveBuildings =
            { BuildingId.Reception, BuildingId.Restaurant, BuildingId.BeachBar, BuildingId.Pool, BuildingId.Bungalows };

        public static bool IsWaveBuilding(BuildingId b) => b != BuildingId.Spa;

        // Build doc §4.5: Reception = hotel block -> Rooms; Bungalows = premium ocean huts -> OceanView.
        public static NeedId Serves(BuildingId building)
        {
            switch (building)
            {
                case BuildingId.Reception: return NeedId.Rooms;
                case BuildingId.Restaurant: return NeedId.Food;
                case BuildingId.BeachBar: return NeedId.Drinks;
                case BuildingId.Pool: return NeedId.Relax;
                case BuildingId.Bungalows: return NeedId.OceanView;
                // The Spa has no line: a caller that reaches here skipped its IsWaveBuilding check, and must not
                // quietly feed the Rooms line.
                default: throw new ArgumentException(building + " serves no wave need", nameof(building));
            }
        }

        // The wave building that serves a need (the inverse of Serves).
        public static BuildingId BuildingFor(NeedId need)
        {
            switch (need)
            {
                case NeedId.Rooms: return BuildingId.Reception;
                case NeedId.Food: return BuildingId.Restaurant;
                case NeedId.Drinks: return BuildingId.BeachBar;
                case NeedId.Relax: return BuildingId.Pool;
                default: return BuildingId.Bungalows;
            }
        }
    }
}
