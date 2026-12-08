using System;
using System.Collections.Generic;

namespace ChronoBlackbox.Core
{
    public static class SimulationConstants
    {
        public const string SchemaVersion = "1.0.0";
        public const int TickRateHz = 20;
        public const float FixedDeltaSeconds = 1f / TickRateHz;
        public const float DurationSeconds = 10f;
        public const int TotalTicks = 200;
        public const int MilliScale = 1000;
    }

    public enum GhostActionType : byte
    {
        None = 0,
        Move = 1,
        PhaseShift = 2,
        Shield = 3,
        EMPPulse = 4,
        Decoy = 5
    }

    public enum ActorRole : byte
    {
        Investigator = 0,
        Ghost = 1,
        Sentinel = 2
    }

    public enum CoreOutcome : byte
    {
        Secured = 0,
        Breached = 1,
        Corrupted = 2
    }

    [Flags]
    public enum ActorStateFlags : int
    {
        None = 0,
        Phased = 1 << 0,
        Shielded = 1 << 1,
        EmpStunned = 1 << 2,
        Intercepted = 1 << 3,
        DecoyActive = 1 << 4
    }

    [Serializable]
    public struct VaultBoundsData
    {
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;
    }

    [Serializable]
    public struct Vec3Data
    {
        public float x;
        public float y;
        public float z;
    }

    [Serializable]
    public sealed class AgentConfigData
    {
        public string actorId;
        public string role;
        public float startX;
        public float startZ;
        public float moveSpeed;
        public float colliderRadius;
        public int phaseCooldownTicks;
        public int shieldDurationTicks;
        public float empRadius;
    }

    [Serializable]
    public sealed class HazardZoneData
    {
        public string hazardId;
        public float x;
        public float z;
        public float radius;
        public int activeFromTick;
        public int activeToTick;
    }

    [Serializable]
    public sealed class TimelineCommandData
    {
        public int tick;
        public string actorId;
        public string action;
        public float dirX;
        public float dirZ;
    }

    [Serializable]
    public sealed class ForensicLogEntryData
    {
        public int seq;
        public int tick;
        public string actorId;
        public string eventType;
        public string payload;
        public string prevHash;
        public string hash;
    }

    [Serializable]
    public sealed class BreachScenarioData
    {
        public string schemaVersion = SimulationConstants.SchemaVersion;
        public string scenarioId;
        public string title;
        public int tickRateHz = SimulationConstants.TickRateHz;
        public float durationSeconds = SimulationConstants.DurationSeconds;
        public int totalTicks = SimulationConstants.TotalTicks;
        public int rngSeed;
        public VaultBoundsData vaultBounds;
        public Vec3Data corePosition;
        public float coreRadius = 1.25f;
        public float maxIntegrity = 100f;
        public string genesisHash;
        public List<AgentConfigData> agents = new List<AgentConfigData>();
        public List<HazardZoneData> hazards = new List<HazardZoneData>();
        public List<TimelineCommandData> commandTimeline = new List<TimelineCommandData>();
        public List<ForensicLogEntryData> forensicLog = new List<ForensicLogEntryData>();
    }

    [Serializable]
    public sealed class RelicKeyframeData
    {
        public int tick;
        public string actorId;
        public float x;
        public float z;
        public string activeAction;
        public int stateFlags;
    }

    [Serializable]
    public sealed class ForensicSummaryData
    {
        public int totalEntries;
        public int verifiedEntries;
        public int firstTamperedSeq = -1;
    }

    [Serializable]
    public sealed class RelicSeedData
    {
        public string schemaVersion = SimulationConstants.SchemaVersion;
        public string seedId;
        public string scenarioId;
        public string exportedUtc;
        public int tickRateHz = SimulationConstants.TickRateHz;
        public int totalTicks = SimulationConstants.TotalTicks;
        public int rngSeed;
        public float timelineIntegrityScore;
        public bool hashChainValid;
        public string finalStateHash;
        public string chainRootHash;
        public string coreOutcome;
        public int interceptCount;
        public List<RelicKeyframeData> keyframes = new List<RelicKeyframeData>();
        public ForensicSummaryData forensicSummary = new ForensicSummaryData();
        public List<ForensicLogEntryData> forensicLog = new List<ForensicLogEntryData>();
    }
}
