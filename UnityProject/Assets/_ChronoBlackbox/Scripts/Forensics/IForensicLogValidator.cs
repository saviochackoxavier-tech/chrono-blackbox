using System.Collections.Generic;
using ChronoBlackbox.Core;

namespace ChronoBlackbox.Forensics
{
    public struct ForensicVerificationResult
    {
        public bool IsValid;
        public int TotalEntries;
        public int VerifiedEntries;
        public int FirstTamperedSeq;
        public string ChainRootHash;
    }

    public interface IForensicLogValidator
    {
        ForensicVerificationResult VerifyChain(string genesisHash, IReadOnlyList<ForensicLogEntryData> entries);
        string ComputeEntryHash(int seq, int tick, string actorId, string eventType, string payload, string prevHash);
    }
}
