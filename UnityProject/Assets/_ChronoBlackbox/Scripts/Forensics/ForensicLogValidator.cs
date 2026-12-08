using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using ChronoBlackbox.Core;

namespace ChronoBlackbox.Forensics
{
    public sealed class ForensicLogValidator : IForensicLogValidator, IDisposable
    {
        private const int MaxFieldLength = 2048;
        private readonly SHA256 _sha256 = SHA256.Create();
        private readonly StringBuilder _canonicalBuffer = new StringBuilder(256);
        private readonly byte[] _hashBuffer = new byte[32];
        private readonly char[] _hexChars = new char[64];
        private byte[] _utf8Buffer = new byte[512];
        private bool _disposed;

        public ForensicVerificationResult VerifyChain(string genesisHash, IReadOnlyList<ForensicLogEntryData> entries)
        {
            var result = new ForensicVerificationResult
            {
                IsValid = false,
                TotalEntries = entries != null ? entries.Count : 0,
                VerifiedEntries = 0,
                FirstTamperedSeq = -1,
                ChainRootHash = string.Empty
            };

            if (!IsValidHex64(genesisHash))
            {
                result.FirstTamperedSeq = 0;
                return result;
            }

            string expectedPrev = NormalizeHex64(genesisHash);
            if (entries == null || entries.Count == 0)
            {
                result.IsValid = true;
                result.ChainRootHash = expectedPrev;
                return result;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                ForensicLogEntryData entry = entries[i];
                if (entry == null ||
                    entry.seq != i ||
                    entry.tick < 0 ||
                    entry.tick > SimulationConstants.TotalTicks ||
                    entry.actorId == null || entry.actorId.Length > MaxFieldLength ||
                    string.IsNullOrEmpty(entry.eventType) || entry.eventType.Length > MaxFieldLength ||
                    entry.payload == null || entry.payload.Length > MaxFieldLength ||
                    !IsValidHex64(entry.prevHash) ||
                    !IsValidHex64(entry.hash))
                {
                    result.FirstTamperedSeq = i;
                    result.ChainRootHash = expectedPrev;
                    return result;
                }

                if (!string.Equals(entry.prevHash, expectedPrev, StringComparison.OrdinalIgnoreCase))
                {
                    result.FirstTamperedSeq = i;
                    result.ChainRootHash = expectedPrev;
                    return result;
                }

                string computed = ComputeEntryHash(
                    entry.seq,
                    entry.tick,
                    entry.actorId ?? string.Empty,
                    entry.eventType ?? string.Empty,
                    entry.payload ?? string.Empty,
                    expectedPrev);

                if (!string.Equals(entry.hash, computed, StringComparison.OrdinalIgnoreCase))
                {
                    result.FirstTamperedSeq = i;
                    result.ChainRootHash = expectedPrev;
                    return result;
                }

                expectedPrev = computed;
                result.VerifiedEntries = i + 1;
            }

            result.IsValid = true;
            result.ChainRootHash = expectedPrev;
            return result;
        }

        public string ComputeEntryHash(int seq, int tick, string actorId, string eventType, string payload, string prevHash)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ForensicLogValidator));

            _canonicalBuffer.Clear();
            _canonicalBuffer.Append(seq);
            _canonicalBuffer.Append('|');
            _canonicalBuffer.Append(tick);
            _canonicalBuffer.Append('|');
            _canonicalBuffer.Append(actorId ?? string.Empty);
            _canonicalBuffer.Append('|');
            _canonicalBuffer.Append(eventType ?? string.Empty);
            _canonicalBuffer.Append('|');
            _canonicalBuffer.Append(payload ?? string.Empty);
            _canonicalBuffer.Append('|');
            _canonicalBuffer.Append(NormalizeHex64(prevHash));

            string canonical = _canonicalBuffer.ToString();
            int maxBytes = Encoding.UTF8.GetMaxByteCount(canonical.Length);
            if (_utf8Buffer.Length < maxBytes)
            {
                _utf8Buffer = new byte[maxBytes];
            }

            int byteCount = Encoding.UTF8.GetBytes(canonical, 0, canonical.Length, _utf8Buffer, 0);
#if NETSTANDARD2_1_OR_GREATER || NETCOREAPP
            if (!_sha256.TryComputeHash(_utf8Buffer.AsSpan(0, byteCount), _hashBuffer, out _))
            {
                byte[] fallback = _sha256.ComputeHash(_utf8Buffer, 0, byteCount);
                Buffer.BlockCopy(fallback, 0, _hashBuffer, 0, 32);
            }
#else
            byte[] computedBytes = _sha256.ComputeHash(_utf8Buffer, 0, byteCount);
            Buffer.BlockCopy(computedBytes, 0, _hashBuffer, 0, 32);
#endif
            return BytesToLowerHex(_hashBuffer, _hexChars);
        }

        public ForensicVerificationResult RunTamperProbe(string genesisHash, IReadOnlyList<ForensicLogEntryData> entries, int targetSeq, string tamperedPayload)
        {
            if (entries == null || targetSeq < 0 || targetSeq >= entries.Count)
            {
                return VerifyChain(genesisHash, entries);
            }

            var probe = new List<ForensicLogEntryData>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                ForensicLogEntryData src = entries[i];
                probe.Add(new ForensicLogEntryData
                {
                    seq = src.seq,
                    tick = src.tick,
                    actorId = src.actorId,
                    eventType = src.eventType,
                    payload = i == targetSeq ? tamperedPayload : src.payload,
                    prevHash = src.prevHash,
                    hash = src.hash
                });
            }

            return VerifyChain(genesisHash, probe);
        }

        public static bool IsValidHex64(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length != 64) return false;
            for (int i = 0; i < 64; i++)
            {
                char c = value[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }

        private static string NormalizeHex64(string hex)
        {
            return string.IsNullOrEmpty(hex) ? string.Empty : hex.ToLowerInvariant();
        }

        private static string BytesToLowerHex(byte[] bytes, char[] chars)
        {
            const string HexAlphabet = "0123456789abcdef";
            for (int i = 0; i < 32; i++)
            {
                byte b = bytes[i];
                chars[i * 2] = HexAlphabet[b >> 4];
                chars[i * 2 + 1] = HexAlphabet[b & 0x0F];
            }
            return new string(chars);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _sha256.Dispose();
            _disposed = true;
        }
    }
}
