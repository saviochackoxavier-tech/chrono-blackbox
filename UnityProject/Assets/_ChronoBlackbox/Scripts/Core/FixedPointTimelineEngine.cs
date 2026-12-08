using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ChronoBlackbox.Core
{
    public struct ActorSimState
    {
        public int ActorIndex;
        public string ActorId;
        public ActorRole Role;
        public int XMilli;
        public int ZMilli;
        public int DirXMilli;
        public int DirZMilli;
        public int MoveSpeedMilli;
        public int ColliderRadiusMilli;
        public int PhaseCooldownTicks;
        public int ShieldDurationTicks;
        public int EmpRadiusMilli;
        public int PhaseTimer;
        public int ShieldTimer;
        public int StunTimer;
        public int PhaseCooldownRemaining;
        public int DecoyTimer;
        public int DecoyXMilli;
        public int DecoyZMilli;
        public ActorStateFlags Flags;
        public GhostActionType LastAction;
    }

    public struct HazardSimState
    {
        public int XMilli;
        public int ZMilli;
        public int RadiusMilli;
        public int ActiveFromTick;
        public int ActiveToTick;
    }

    public struct TimelineCommandSlot
    {
        public int Tick;
        public int ActorIndex;
        public GhostActionType Action;
        public int DirXMilli;
        public int DirZMilli;
    }

    public struct KeyframeSlot
    {
        public int Tick;
        public int ActorIndex;
        public int XMilli;
        public int ZMilli;
        public GhostActionType Action;
        public int StateFlags;
    }

    public sealed class FixedPointTimelineEngine : IDisposable
    {
        private const int PhaseActiveTicks = 10;
        private const int EmpStunTicks = 20;
        private const int DecoyActiveTicks = 40;
        private const int HazardDamagePerTickMilli = 500;
        private const int CoreBreachDamagePerTickMilli = 1000;

        private readonly SHA256 _sha256 = SHA256.Create();
        private readonly StringBuilder _hashInput = new StringBuilder(512);
        private readonly byte[] _hashBytes = new byte[32];
        private readonly char[] _hexChars = new char[64];
        private byte[] _utf8Buffer = new byte[1024];

        private BreachScenarioData _scenario;
        private ActorSimState[] _actors = Array.Empty<ActorSimState>();
        private HazardSimState[] _hazards = Array.Empty<HazardSimState>();
        private TimelineCommandSlot[] _commands = Array.Empty<TimelineCommandSlot>();
        private KeyframeSlot[] _keyframes = Array.Empty<KeyframeSlot>();

        private int _actorCount;
        private int _hazardCount;
        private int _commandCount;
        private int _commandCursor;
        private int _keyframeCount;

        private int _minXMilli, _maxXMilli, _minZMilli, _maxZMilli;
        private int _coreXMilli, _coreZMilli, _coreRadiusMilli;
        private int _maxIntegrityMilli;
        private int _integrityMilli;
        private int _interceptCount;
        private int _currentTick;
        private bool _hashChainValid = true;
        private bool _disposed;

        public int CurrentTick => _currentTick;
        public int TotalTicks => _scenario != null ? _scenario.totalTicks : SimulationConstants.TotalTicks;
        public bool IsComplete => _scenario != null && _currentTick >= _scenario.totalTicks;
        public int IntegrityMilli => _integrityMilli;
        public int MaxIntegrityMilli => _maxIntegrityMilli;
        public int InterceptCount => _interceptCount;
        public int ActorCount => _actorCount;
        public int HazardCount => _hazardCount;
        public bool HashChainValid => _hashChainValid;

        public float Integrity01 => _maxIntegrityMilli > 0 ? (float)_integrityMilli / _maxIntegrityMilli : 0f;

        public void LoadScenario(BreachScenarioData scenario, bool hashChainValid)
        {
            _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
            _hashChainValid = hashChainValid;
            _currentTick = 0;
            _commandCursor = 0;
            _keyframeCount = 0;
            _interceptCount = 0;

            _minXMilli = ToMilli(scenario.vaultBounds.minX);
            _maxXMilli = ToMilli(scenario.vaultBounds.maxX);
            _minZMilli = ToMilli(scenario.vaultBounds.minZ);
            _maxZMilli = ToMilli(scenario.vaultBounds.maxZ);
            _coreXMilli = ToMilli(scenario.corePosition.x);
            _coreZMilli = ToMilli(scenario.corePosition.z);
            _coreRadiusMilli = ToMilli(scenario.coreRadius);
            _maxIntegrityMilli = Math.Max(1, ToMilli(scenario.maxIntegrity));
            _integrityMilli = _maxIntegrityMilli;

            _actorCount = scenario.agents != null ? scenario.agents.Count : 0;
            if (_actors.Length < _actorCount) _actors = new ActorSimState[_actorCount];

            for (int i = 0; i < _actorCount; i++)
            {
                AgentConfigData cfg = scenario.agents[i];
                _actors[i] = new ActorSimState
                {
                    ActorIndex = i,
                    ActorId = cfg.actorId ?? string.Empty,
                    Role = ParseRole(cfg.role),
                    XMilli = Clamp(ToMilli(cfg.startX), _minXMilli, _maxXMilli),
                    ZMilli = Clamp(ToMilli(cfg.startZ), _minZMilli, _maxZMilli),
                    MoveSpeedMilli = Math.Max(0, ToMilli(cfg.moveSpeed)),
                    ColliderRadiusMilli = Math.Max(1, ToMilli(cfg.colliderRadius)),
                    PhaseCooldownTicks = Math.Max(0, cfg.phaseCooldownTicks),
                    ShieldDurationTicks = Math.Max(0, cfg.shieldDurationTicks),
                    EmpRadiusMilli = Math.Max(0, ToMilli(cfg.empRadius)),
                    Flags = ActorStateFlags.None,
                    LastAction = GhostActionType.None
                };
            }

            _hazardCount = scenario.hazards != null ? scenario.hazards.Count : 0;
            if (_hazards.Length < _hazardCount) _hazards = new HazardSimState[_hazardCount];
            for (int i = 0; i < _hazardCount; i++)
            {
                HazardZoneData hz = scenario.hazards[i];
                _hazards[i] = new HazardSimState
                {
                    XMilli = ToMilli(hz.x),
                    ZMilli = ToMilli(hz.z),
                    RadiusMilli = Math.Max(1, ToMilli(hz.radius)),
                    ActiveFromTick = hz.activeFromTick,
                    ActiveToTick = hz.activeToTick
                };
            }

            int rawCmdCount = scenario.commandTimeline != null ? scenario.commandTimeline.Count : 0;
            if (_commands.Length < rawCmdCount) _commands = new TimelineCommandSlot[rawCmdCount];
            _commandCount = 0;
            for (int i = 0; i < rawCmdCount; i++)
            {
                TimelineCommandData cmd = scenario.commandTimeline[i];
                int actorIdx = FindActorIndex(cmd.actorId);
                if (actorIdx < 0) continue;
                _commands[_commandCount++] = new TimelineCommandSlot
                {
                    Tick = cmd.tick,
                    ActorIndex = actorIdx,
                    Action = ParseAction(cmd.action),
                    DirXMilli = ToMilli(cmd.dirX),
                    DirZMilli = ToMilli(cmd.dirZ)
                };
            }

            Array.Sort(_commands, 0, _commandCount, CommandComparer.Instance);

            int maxKeyframes = _actorCount * Math.Max(1, scenario.totalTicks);
            if (_keyframes.Length < maxKeyframes) _keyframes = new KeyframeSlot[maxKeyframes];
        }

        public void SetForensicIntegrity(bool valid) => _hashChainValid = valid;

        public ref readonly ActorSimState GetActor(int index) => ref _actors[index];
        public ref readonly HazardSimState GetHazard(int index) => ref _hazards[index];

        public bool StepTick()
        {
            if (_scenario == null || _currentTick >= _scenario.totalTicks) return false;

            while (_commandCursor < _commandCount && _commands[_commandCursor].Tick < _currentTick)
            {
                _commandCursor++;
            }

            while (_commandCursor < _commandCount && _commands[_commandCursor].Tick == _currentTick)
            {
                ApplyCommand(in _commands[_commandCursor]);
                _commandCursor++;
            }

            for (int i = 0; i < _actorCount; i++)
            {
                AdvanceActor(ref _actors[i]);
            }

            ResolveInteractions();

            for (int i = 0; i < _actorCount; i++)
            {
                if (_keyframeCount < _keyframes.Length)
                {
                    _keyframes[_keyframeCount++] = new KeyframeSlot
                    {
                        Tick = _currentTick,
                        ActorIndex = i,
                        XMilli = _actors[i].XMilli,
                        ZMilli = _actors[i].ZMilli,
                        Action = _actors[i].LastAction,
                        StateFlags = (int)_actors[i].Flags
                    };
                }
            }

            _currentTick++;
            return true;
        }

        public void RunToEnd()
        {
            while (StepTick()) { }
        }

        public CoreOutcome ComputeOutcome()
        {
            if (!_hashChainValid) return CoreOutcome.Corrupted;
            return _integrityMilli <= 0 ? CoreOutcome.Breached : CoreOutcome.Secured;
        }

        public string ComputeFinalStateHash()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FixedPointTimelineEngine));
            if (_scenario == null) return string.Empty;

            _hashInput.Clear();
            _hashInput.Append(_scenario.scenarioId ?? string.Empty);
            _hashInput.Append('|');
            _hashInput.Append(_currentTick);
            _hashInput.Append('|');
            _hashInput.Append(_integrityMilli);
            _hashInput.Append('|');
            _hashInput.Append(_interceptCount);
            _hashInput.Append('|');
            _hashInput.Append(OutcomeToString(ComputeOutcome()));
            _hashInput.Append('|');

            for (int i = 0; i < _actorCount; i++)
            {
                if (i > 0) _hashInput.Append(';');
                ref readonly ActorSimState a = ref _actors[i];
                _hashInput.Append(a.ActorId);
                _hashInput.Append(':');
                _hashInput.Append(a.XMilli);
                _hashInput.Append(':');
                _hashInput.Append(a.ZMilli);
                _hashInput.Append(':');
                _hashInput.Append((int)a.Flags);
            }

            return Sha256LowerHex(_hashInput);
        }

        public RelicSeedData ExportRelicSeed(string chainRootHash, int verifiedEntries, int firstTamperedSeq, string exportedUtc)
        {
            if (_scenario == null) throw new InvalidOperationException("No scenario loaded.");

            var seed = new RelicSeedData
            {
                schemaVersion = SimulationConstants.SchemaVersion,
                seedId = string.Concat(_scenario.scenarioId, "-", _scenario.rngSeed.ToString()),
                scenarioId = _scenario.scenarioId,
                exportedUtc = string.IsNullOrEmpty(exportedUtc) ? "2026-01-01T00:00:00Z" : exportedUtc,
                tickRateHz = _scenario.tickRateHz,
                totalTicks = _scenario.totalTicks,
                rngSeed = _scenario.rngSeed,
                timelineIntegrityScore = Integrity01,
                hashChainValid = _hashChainValid,
                finalStateHash = ComputeFinalStateHash(),
                chainRootHash = string.IsNullOrEmpty(chainRootHash) ? _scenario.genesisHash : chainRootHash,
                coreOutcome = OutcomeToString(ComputeOutcome()),
                interceptCount = _interceptCount,
                forensicSummary = new ForensicSummaryData
                {
                    totalEntries = _scenario.forensicLog != null ? _scenario.forensicLog.Count : 0,
                    verifiedEntries = verifiedEntries,
                    firstTamperedSeq = firstTamperedSeq
                }
            };

            for (int i = 0; i < _keyframeCount; i++)
            {
                ref readonly KeyframeSlot k = ref _keyframes[i];
                seed.keyframes.Add(new RelicKeyframeData
                {
                    tick = k.Tick,
                    actorId = _actors[k.ActorIndex].ActorId,
                    x = k.XMilli / 1000f,
                    z = k.ZMilli / 1000f,
                    activeAction = k.Action.ToString(),
                    stateFlags = k.StateFlags
                });
            }

            if (_scenario.forensicLog != null)
            {
                for (int i = 0; i < _scenario.forensicLog.Count; i++)
                {
                    seed.forensicLog.Add(_scenario.forensicLog[i]);
                }
            }

            return seed;
        }

        private void ApplyCommand(in TimelineCommandSlot cmd)
        {
            ref ActorSimState actor = ref _actors[cmd.ActorIndex];
            if ((actor.Flags & (ActorStateFlags.EmpStunned | ActorStateFlags.Intercepted)) != 0)
            {
                return;
            }

            actor.LastAction = cmd.Action;
            NormalizeMilli(cmd.DirXMilli, cmd.DirZMilli, out int nx, out int nz);

            switch (cmd.Action)
            {
                case GhostActionType.Move:
                    actor.DirXMilli = nx;
                    actor.DirZMilli = nz;
                    break;

                case GhostActionType.PhaseShift:
                    if (actor.PhaseCooldownRemaining == 0)
                    {
                        if (nx != 0 || nz != 0)
                        {
                            actor.DirXMilli = nx;
                            actor.DirZMilli = nz;
                        }
                        int dashStep = (actor.MoveSpeedMilli / SimulationConstants.TickRateHz) * 3;
                        actor.XMilli = Clamp(actor.XMilli + (int)(((long)actor.DirXMilli * dashStep) / 1000L), _minXMilli, _maxXMilli);
                        actor.ZMilli = Clamp(actor.ZMilli + (int)(((long)actor.DirZMilli * dashStep) / 1000L), _minZMilli, _maxZMilli);
                        actor.PhaseTimer = PhaseActiveTicks;
                        actor.PhaseCooldownRemaining = actor.PhaseCooldownTicks;
                        actor.Flags |= ActorStateFlags.Phased;
                    }
                    break;

                case GhostActionType.Shield:
                    actor.ShieldTimer = Math.Max(actor.ShieldTimer, actor.ShieldDurationTicks);
                    actor.Flags |= ActorStateFlags.Shielded;
                    break;

                case GhostActionType.EMPPulse:
                    TriggerEmpPulse(in actor);
                    break;

                case GhostActionType.Decoy:
                    actor.DecoyXMilli = actor.XMilli;
                    actor.DecoyZMilli = actor.ZMilli;
                    actor.DecoyTimer = DecoyActiveTicks;
                    actor.Flags |= ActorStateFlags.DecoyActive;
                    break;

                case GhostActionType.None:
                    actor.DirXMilli = 0;
                    actor.DirZMilli = 0;
                    break;
            }
        }

        private void TriggerEmpPulse(in ActorSimState source)
        {
            long radiusSq = (long)source.EmpRadiusMilli * source.EmpRadiusMilli;
            for (int i = 0; i < _actorCount; i++)
            {
                if (i == source.ActorIndex) continue;
                ref ActorSimState target = ref _actors[i];
                if ((target.Flags & (ActorStateFlags.Shielded | ActorStateFlags.Phased)) != 0) continue;

                long dx = target.XMilli - source.XMilli;
                long dz = target.ZMilli - source.ZMilli;
                if (dx * dx + dz * dz <= radiusSq)
                {
                    target.StunTimer = EmpStunTicks;
                    target.Flags |= ActorStateFlags.EmpStunned;
                    target.DirXMilli = 0;
                    target.DirZMilli = 0;
                }
            }
        }

        private void AdvanceActor(ref ActorSimState actor)
        {
            if (actor.PhaseCooldownRemaining > 0) actor.PhaseCooldownRemaining--;
            if (actor.PhaseTimer > 0 && --actor.PhaseTimer == 0) actor.Flags &= ~ActorStateFlags.Phased;
            if (actor.ShieldTimer > 0 && --actor.ShieldTimer == 0) actor.Flags &= ~ActorStateFlags.Shielded;
            if (actor.StunTimer > 0 && --actor.StunTimer == 0) actor.Flags &= ~ActorStateFlags.EmpStunned;
            if (actor.DecoyTimer > 0 && --actor.DecoyTimer == 0) actor.Flags &= ~ActorStateFlags.DecoyActive;

            if ((actor.Flags & (ActorStateFlags.EmpStunned | ActorStateFlags.Intercepted)) != 0) return;
            if (actor.DirXMilli == 0 && actor.DirZMilli == 0) return;

            int step = actor.MoveSpeedMilli / SimulationConstants.TickRateHz;
            actor.XMilli = Clamp(actor.XMilli + (int)(((long)actor.DirXMilli * step) / 1000L), _minXMilli, _maxXMilli);
            actor.ZMilli = Clamp(actor.ZMilli + (int)(((long)actor.DirZMilli * step) / 1000L), _minZMilli, _maxZMilli);
        }

        private void ResolveInteractions()
        {
            for (int i = 0; i < _actorCount; i++)
            {
                ref ActorSimState a = ref _actors[i];
                bool isProtected = (a.Flags & (ActorStateFlags.Phased | ActorStateFlags.Shielded)) != 0;

                if (!isProtected)
                {
                    for (int h = 0; h < _hazardCount; h++)
                    {
                        ref readonly HazardSimState hz = ref _hazards[h];
                        if (_currentTick < hz.ActiveFromTick || _currentTick > hz.ActiveToTick) continue;
                        long r = hz.RadiusMilli + a.ColliderRadiusMilli;
                        long dx = a.XMilli - hz.XMilli;
                        long dz = a.ZMilli - hz.ZMilli;
                        if (dx * dx + dz * dz <= r * r)
                        {
                            _integrityMilli = Math.Max(0, _integrityMilli - HazardDamagePerTickMilli);
                        }
                    }
                }

                if (a.Role == ActorRole.Ghost && (a.Flags & ActorStateFlags.Intercepted) == 0)
                {
                    if ((a.Flags & ActorStateFlags.Phased) == 0)
                    {
                        for (int j = 0; j < _actorCount; j++)
                        {
                            if (i == j) continue;
                            ref readonly ActorSimState other = ref _actors[j];
                            if (other.Role == ActorRole.Ghost) continue;
                            if ((other.Flags & (ActorStateFlags.Phased | ActorStateFlags.EmpStunned)) != 0) continue;

                            long r = a.ColliderRadiusMilli + other.ColliderRadiusMilli;
                            long dx = a.XMilli - other.XMilli;
                            long dz = a.ZMilli - other.ZMilli;
                            if (dx * dx + dz * dz <= r * r)
                            {
                                a.Flags |= ActorStateFlags.Intercepted;
                                _interceptCount++;
                                break;
                            }
                        }
                    }

                    if ((a.Flags & ActorStateFlags.Intercepted) == 0)
                    {
                        long coreR = _coreRadiusMilli + a.ColliderRadiusMilli;
                        long cx = a.XMilli - _coreXMilli;
                        long cz = a.ZMilli - _coreZMilli;
                        if (cx * cx + cz * cz <= coreR * coreR)
                        {
                            _integrityMilli = Math.Max(0, _integrityMilli - CoreBreachDamagePerTickMilli);
                        }
                    }
                }
            }
        }

        private int FindActorIndex(string actorId)
        {
            for (int i = 0; i < _actorCount; i++)
            {
                if (string.Equals(_actors[i].ActorId, actorId, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private string Sha256LowerHex(StringBuilder sb)
        {
            string s = sb.ToString();
            int maxBytes = Encoding.UTF8.GetMaxByteCount(s.Length);
            if (_utf8Buffer.Length < maxBytes) _utf8Buffer = new byte[maxBytes];
            int count = Encoding.UTF8.GetBytes(s, 0, s.Length, _utf8Buffer, 0);

#if NETSTANDARD2_1_OR_GREATER || NETCOREAPP
            if (!_sha256.TryComputeHash(_utf8Buffer.AsSpan(0, count), _hashBytes, out _))
            {
                byte[] fallback = _sha256.ComputeHash(_utf8Buffer, 0, count);
                Buffer.BlockCopy(fallback, 0, _hashBytes, 0, 32);
            }
#else
            byte[] computed = _sha256.ComputeHash(_utf8Buffer, 0, count);
            Buffer.BlockCopy(computed, 0, _hashBytes, 0, 32);
#endif
            const string Hex = "0123456789abcdef";
            for (int i = 0; i < 32; i++)
            {
                byte b = _hashBytes[i];
                _hexChars[i * 2] = Hex[b >> 4];
                _hexChars[i * 2 + 1] = Hex[b & 0x0F];
            }
            return new string(_hexChars);
        }

        private const int MaxMilliAbs = 1000000;

        public static int ToMilli(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
            double scaled = Math.Floor((double)value * SimulationConstants.MilliScale + 0.5);
            if (scaled < -MaxMilliAbs) return -MaxMilliAbs;
            if (scaled > MaxMilliAbs) return MaxMilliAbs;
            return (int)scaled;
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);

        private static void NormalizeMilli(int dx, int dz, out int nx, out int nz)
        {
            long lenSq = (long)dx * dx + (long)dz * dz;
            if (lenSq <= 0)
            {
                nx = 0;
                nz = 0;
                return;
            }

            long len = ISqrt64(lenSq);
            nx = (int)(((long)dx * 1000L) / len);
            nz = (int)(((long)dz * 1000L) / len);
        }

        public static long ISqrt64(long n)
        {
            if (n <= 0) return 0;
            long x = n;
            long y = (x + 1) >> 1;
            while (y < x)
            {
                x = y;
                y = (x + n / x) >> 1;
            }
            return x;
        }

        private static ActorRole ParseRole(string role)
        {
            if (string.Equals(role, "Ghost", StringComparison.OrdinalIgnoreCase)) return ActorRole.Ghost;
            if (string.Equals(role, "Sentinel", StringComparison.OrdinalIgnoreCase)) return ActorRole.Sentinel;
            return ActorRole.Investigator;
        }

        private static GhostActionType ParseAction(string action)
        {
            if (string.Equals(action, "Move", StringComparison.OrdinalIgnoreCase)) return GhostActionType.Move;
            if (string.Equals(action, "PhaseShift", StringComparison.OrdinalIgnoreCase)) return GhostActionType.PhaseShift;
            if (string.Equals(action, "Shield", StringComparison.OrdinalIgnoreCase)) return GhostActionType.Shield;
            if (string.Equals(action, "EMPPulse", StringComparison.OrdinalIgnoreCase)) return GhostActionType.EMPPulse;
            if (string.Equals(action, "Decoy", StringComparison.OrdinalIgnoreCase)) return GhostActionType.Decoy;
            return GhostActionType.None;
        }

        private static string OutcomeToString(CoreOutcome outcome)
        {
            switch (outcome)
            {
                case CoreOutcome.Breached: return "Breached";
                case CoreOutcome.Corrupted: return "Corrupted";
                default: return "Secured";
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _sha256.Dispose();
            _disposed = true;
        }

        private sealed class CommandComparer : IComparer<TimelineCommandSlot>
        {
            public static readonly CommandComparer Instance = new CommandComparer();
            public int Compare(TimelineCommandSlot a, TimelineCommandSlot b)
            {
                int cmp = a.Tick.CompareTo(b.Tick);
                return cmp != 0 ? cmp : a.ActorIndex.CompareTo(b.ActorIndex);
            }
        }
    }
}
