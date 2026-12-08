import { sha256Hex } from './forensics.js';

export const SIMULATION_CONSTANTS = Object.freeze({
  schemaVersion: '1.0.0',
  tickRateHz: 20,
  fixedDeltaSeconds: 0.05,
  durationSeconds: 10.0,
  totalTicks: 200,
  milliScale: 1000
});

export const ACTOR_ROLE = Object.freeze({ Investigator: 0, Ghost: 1, Sentinel: 2 });
export const GHOST_ACTION = Object.freeze({ None: 0, Move: 1, PhaseShift: 2, Shield: 3, EMPPulse: 4, Decoy: 5 });
export const ACTION_NAMES = ['None', 'Move', 'PhaseShift', 'Shield', 'EMPPulse', 'Decoy'];
export const STATE_FLAGS = Object.freeze({ None: 0, Phased: 1, Shielded: 2, EmpStunned: 4, Intercepted: 8, DecoyActive: 16 });

const PHASE_ACTIVE_TICKS = 10;
const EMP_STUN_TICKS = 20;
const DECOY_ACTIVE_TICKS = 40;
const HAZARD_DAMAGE_MILLI = 500;
const CORE_BREACH_DAMAGE_MILLI = 1000;

const MAX_MILLI_ABS = 1000000;

export function toMilli(v) {
  const num = Number(v);
  if (!Number.isFinite(num)) return 0;
  const scaled = Math.floor(num * 1000 + 0.5);
  return scaled < -MAX_MILLI_ABS ? -MAX_MILLI_ABS : (scaled > MAX_MILLI_ABS ? MAX_MILLI_ABS : scaled | 0);
}

export function iSqrt64(nBig) {
  if (nBig <= 0n) return 0n;
  let x = nBig;
  let y = (x + 1n) >> 1n;
  while (y < x) {
    x = y;
    y = (x + nBig / x) >> 1n;
  }
  return x;
}

function clamp(v, min, max) {
  return v < min ? min : (v > max ? max : v);
}

function mulDiv1000(a, b) {
  return Number((BigInt(a) * BigInt(b)) / 1000n) | 0;
}

function normalizeMilli(dx, dz, outPair) {
  const lenSq = BigInt(dx) * BigInt(dx) + BigInt(dz) * BigInt(dz);
  if (lenSq <= 0n) {
    outPair[0] = 0;
    outPair[1] = 0;
    return;
  }
  const len = iSqrt64(lenSq);
  outPair[0] = Number((BigInt(dx) * 1000n) / len) | 0;
  outPair[1] = Number((BigInt(dz) * 1000n) / len) | 0;
}

function parseRole(role) {
  const r = String(role || '').toLowerCase();
  if (r === 'ghost') return ACTOR_ROLE.Ghost;
  if (r === 'sentinel') return ACTOR_ROLE.Sentinel;
  return ACTOR_ROLE.Investigator;
}

function parseAction(action) {
  const a = String(action || '').toLowerCase();
  if (a === 'move') return GHOST_ACTION.Move;
  if (a === 'phaseshift') return GHOST_ACTION.PhaseShift;
  if (a === 'shield') return GHOST_ACTION.Shield;
  if (a === 'emppulse') return GHOST_ACTION.EMPPulse;
  if (a === 'decoy') return GHOST_ACTION.Decoy;
  return GHOST_ACTION.None;
}

export class FixedPointTimelineEngine {
  constructor() {
    this.scenario = null;
    this.actors = [];
    this.hazards = [];
    this.commands = [];
    this.kfTick = new Int32Array(0);
    this.kfActor = new Int32Array(0);
    this.kfX = new Int32Array(0);
    this.kfZ = new Int32Array(0);
    this.kfAction = new Int32Array(0);
    this.kfFlags = new Int32Array(0);
    this.keyframeCount = 0;
    this._normScratch = new Int32Array(2);

    this.minXMilli = 0;
    this.maxXMilli = 0;
    this.minZMilli = 0;
    this.maxZMilli = 0;
    this.coreXMilli = 0;
    this.coreZMilli = 0;
    this.coreRadiusMilli = 1250;
    this.maxIntegrityMilli = 100000;
    this.integrityMilli = 100000;
    this.interceptCount = 0;
    this.currentTick = 0;
    this.commandCursor = 0;
    this.hashChainValid = true;
  }

  get totalTicks() {
    return this.scenario ? this.scenario.totalTicks : SIMULATION_CONSTANTS.totalTicks;
  }

  get isComplete() {
    return this.scenario !== null && this.currentTick >= this.scenario.totalTicks;
  }

  get integrity01() {
    return this.maxIntegrityMilli > 0 ? this.integrityMilli / this.maxIntegrityMilli : 0;
  }

  loadScenario(scenario, hashChainValid) {
    if (!scenario) throw new Error('Scenario is required.');
    this.scenario = scenario;
    this.hashChainValid = Boolean(hashChainValid);
    this.currentTick = 0;
    this.commandCursor = 0;
    this.keyframeCount = 0;
    this.interceptCount = 0;

    this.minXMilli = toMilli(scenario.vaultBounds.minX);
    this.maxXMilli = toMilli(scenario.vaultBounds.maxX);
    this.minZMilli = toMilli(scenario.vaultBounds.minZ);
    this.maxZMilli = toMilli(scenario.vaultBounds.maxZ);
    this.coreXMilli = toMilli(scenario.corePosition.x);
    this.coreZMilli = toMilli(scenario.corePosition.z);
    this.coreRadiusMilli = toMilli(scenario.coreRadius);
    this.maxIntegrityMilli = Math.max(1, toMilli(scenario.maxIntegrity));
    this.integrityMilli = this.maxIntegrityMilli;

    const agents = Array.isArray(scenario.agents) ? scenario.agents : [];
    this.actors = agents.map((cfg, i) => ({
      actorIndex: i,
      actorId: cfg.actorId || '',
      role: parseRole(cfg.role),
      xMilli: clamp(toMilli(cfg.startX), this.minXMilli, this.maxXMilli),
      zMilli: clamp(toMilli(cfg.startZ), this.minZMilli, this.maxZMilli),
      dirXMilli: 0,
      dirZMilli: 0,
      moveSpeedMilli: Math.max(0, toMilli(cfg.moveSpeed)),
      colliderRadiusMilli: Math.max(1, toMilli(cfg.colliderRadius)),
      phaseCooldownTicks: Math.max(0, cfg.phaseCooldownTicks | 0),
      shieldDurationTicks: Math.max(0, cfg.shieldDurationTicks | 0),
      empRadiusMilli: Math.max(0, toMilli(cfg.empRadius)),
      phaseTimer: 0,
      shieldTimer: 0,
      stunTimer: 0,
      phaseCooldownRemaining: 0,
      decoyTimer: 0,
      decoyXMilli: 0,
      decoyZMilli: 0,
      flags: STATE_FLAGS.None,
      lastAction: GHOST_ACTION.None
    }));

    const hazards = Array.isArray(scenario.hazards) ? scenario.hazards : [];
    this.hazards = hazards.map((hz) => ({
      xMilli: toMilli(hz.x),
      zMilli: toMilli(hz.z),
      radiusMilli: Math.max(1, toMilli(hz.radius)),
      activeFromTick: hz.activeFromTick | 0,
      activeToTick: hz.activeToTick | 0
    }));

    const rawCmds = Array.isArray(scenario.commandTimeline) ? scenario.commandTimeline : [];
    this.commands = [];
    for (let i = 0; i < rawCmds.length; i++) {
      const cmd = rawCmds[i];
      const actorIndex = this.actors.findIndex((a) => a.actorId === cmd.actorId);
      if (actorIndex < 0) continue;
      this.commands.push({
        tick: cmd.tick | 0,
        actorIndex,
        action: parseAction(cmd.action),
        dirXMilli: toMilli(cmd.dirX),
        dirZMilli: toMilli(cmd.dirZ)
      });
    }
    this.commands.sort((a, b) => (a.tick - b.tick) || (a.actorIndex - b.actorIndex));

    const cap = this.actors.length * Math.max(1, scenario.totalTicks | 0);
    if (this.kfTick.length < cap) {
      this.kfTick = new Int32Array(cap);
      this.kfActor = new Int32Array(cap);
      this.kfX = new Int32Array(cap);
      this.kfZ = new Int32Array(cap);
      this.kfAction = new Int32Array(cap);
      this.kfFlags = new Int32Array(cap);
    }
  }

  stepTick() {
    if (!this.scenario || this.currentTick >= this.scenario.totalTicks) return false;

    while (this.commandCursor < this.commands.length && this.commands[this.commandCursor].tick < this.currentTick) {
      this.commandCursor++;
    }
    while (this.commandCursor < this.commands.length && this.commands[this.commandCursor].tick === this.currentTick) {
      this._applyCommand(this.commands[this.commandCursor]);
      this.commandCursor++;
    }

    for (let i = 0; i < this.actors.length; i++) {
      this._advanceActor(this.actors[i]);
    }
    this._resolveInteractions();

    for (let i = 0; i < this.actors.length; i++) {
      const k = this.keyframeCount;
      if (k < this.kfTick.length) {
        const a = this.actors[i];
        this.kfTick[k] = this.currentTick;
        this.kfActor[k] = i;
        this.kfX[k] = a.xMilli;
        this.kfZ[k] = a.zMilli;
        this.kfAction[k] = a.lastAction;
        this.kfFlags[k] = a.flags;
        this.keyframeCount = k + 1;
      }
    }

    this.currentTick++;
    return true;
  }

  runToEnd() {
    while (this.stepTick()) {}
  }

  computeOutcome() {
    if (!this.hashChainValid) return 'Corrupted';
    return this.integrityMilli <= 0 ? 'Breached' : 'Secured';
  }

  async computeFinalStateHash() {
    if (!this.scenario) return '';
    let actorParts = '';
    for (let i = 0; i < this.actors.length; i++) {
      const a = this.actors[i];
      if (i > 0) actorParts += ';';
      actorParts += `${a.actorId}:${a.xMilli}:${a.zMilli}:${a.flags}`;
    }
    const canonical = `${this.scenario.scenarioId || ''}|${this.currentTick}|${this.integrityMilli}|${this.interceptCount}|${this.computeOutcome()}|${actorParts}`;
    return sha256Hex(canonical);
  }

  async exportRelicSeed(chainRootHash, verifiedEntries, firstTamperedSeq, exportedUtc) {
    if (!this.scenario) throw new Error('No scenario loaded.');
    const keyframes = new Array(this.keyframeCount);
    for (let i = 0; i < this.keyframeCount; i++) {
      keyframes[i] = {
        tick: this.kfTick[i],
        actorId: this.actors[this.kfActor[i]].actorId,
        x: this.kfX[i] / 1000,
        z: this.kfZ[i] / 1000,
        activeAction: ACTION_NAMES[this.kfAction[i]] || 'None',
        stateFlags: this.kfFlags[i]
      };
    }

    return {
      schemaVersion: SIMULATION_CONSTANTS.schemaVersion,
      seedId: `${this.scenario.scenarioId}-${this.scenario.rngSeed}`,
      scenarioId: this.scenario.scenarioId,
      exportedUtc: exportedUtc || '2026-01-01T00:00:00Z',
      tickRateHz: this.scenario.tickRateHz,
      totalTicks: this.scenario.totalTicks,
      rngSeed: this.scenario.rngSeed,
      timelineIntegrityScore: this.integrity01,
      hashChainValid: this.hashChainValid,
      finalStateHash: await this.computeFinalStateHash(),
      chainRootHash: chainRootHash || this.scenario.genesisHash,
      coreOutcome: this.computeOutcome(),
      interceptCount: this.interceptCount,
      keyframes,
      forensicSummary: {
        totalEntries: Array.isArray(this.scenario.forensicLog) ? this.scenario.forensicLog.length : 0,
        verifiedEntries,
        firstTamperedSeq
      },
      forensicLog: Array.isArray(this.scenario.forensicLog) ? this.scenario.forensicLog : []
    };
  }

  _applyCommand(cmd) {
    const actor = this.actors[cmd.actorIndex];
    if ((actor.flags & (STATE_FLAGS.EmpStunned | STATE_FLAGS.Intercepted)) !== 0) return;

    actor.lastAction = cmd.action;
    normalizeMilli(cmd.dirXMilli, cmd.dirZMilli, this._normScratch);
    const nx = this._normScratch[0];
    const nz = this._normScratch[1];

    switch (cmd.action) {
      case GHOST_ACTION.Move:
        actor.dirXMilli = nx;
        actor.dirZMilli = nz;
        break;
      case GHOST_ACTION.PhaseShift:
        if (actor.phaseCooldownRemaining === 0) {
          if (nx !== 0 || nz !== 0) {
            actor.dirXMilli = nx;
            actor.dirZMilli = nz;
          }
          const dashStep = Math.trunc(actor.moveSpeedMilli / SIMULATION_CONSTANTS.tickRateHz) * 3;
          actor.xMilli = clamp(actor.xMilli + mulDiv1000(actor.dirXMilli, dashStep), this.minXMilli, this.maxXMilli);
          actor.zMilli = clamp(actor.zMilli + mulDiv1000(actor.dirZMilli, dashStep), this.minZMilli, this.maxZMilli);
          actor.phaseTimer = PHASE_ACTIVE_TICKS;
          actor.phaseCooldownRemaining = actor.phaseCooldownTicks;
          actor.flags |= STATE_FLAGS.Phased;
        }
        break;
      case GHOST_ACTION.Shield:
        actor.shieldTimer = Math.max(actor.shieldTimer, actor.shieldDurationTicks);
        actor.flags |= STATE_FLAGS.Shielded;
        break;
      case GHOST_ACTION.EMPPulse:
        this._triggerEmpPulse(actor);
        break;
      case GHOST_ACTION.Decoy:
        actor.decoyXMilli = actor.xMilli;
        actor.decoyZMilli = actor.zMilli;
        actor.decoyTimer = DECOY_ACTIVE_TICKS;
        actor.flags |= STATE_FLAGS.DecoyActive;
        break;
      default:
        actor.dirXMilli = 0;
        actor.dirZMilli = 0;
        break;
    }
  }

  _triggerEmpPulse(source) {
    const radiusSq = BigInt(source.empRadiusMilli) * BigInt(source.empRadiusMilli);
    for (let i = 0; i < this.actors.length; i++) {
      if (i === source.actorIndex) continue;
      const target = this.actors[i];
      if ((target.flags & (STATE_FLAGS.Shielded | STATE_FLAGS.Phased)) !== 0) continue;
      const dx = BigInt(target.xMilli - source.xMilli);
      const dz = BigInt(target.zMilli - source.zMilli);
      if (dx * dx + dz * dz <= radiusSq) {
        target.stunTimer = EMP_STUN_TICKS;
        target.flags |= STATE_FLAGS.EmpStunned;
        target.dirXMilli = 0;
        target.dirZMilli = 0;
      }
    }
  }

  _advanceActor(actor) {
    if (actor.phaseCooldownRemaining > 0) actor.phaseCooldownRemaining--;
    if (actor.phaseTimer > 0 && --actor.phaseTimer === 0) actor.flags &= ~STATE_FLAGS.Phased;
    if (actor.shieldTimer > 0 && --actor.shieldTimer === 0) actor.flags &= ~STATE_FLAGS.Shielded;
    if (actor.stunTimer > 0 && --actor.stunTimer === 0) actor.flags &= ~STATE_FLAGS.EmpStunned;
    if (actor.decoyTimer > 0 && --actor.decoyTimer === 0) actor.flags &= ~STATE_FLAGS.DecoyActive;

    if ((actor.flags & (STATE_FLAGS.EmpStunned | STATE_FLAGS.Intercepted)) !== 0) return;
    if (actor.dirXMilli === 0 && actor.dirZMilli === 0) return;

    const step = Math.trunc(actor.moveSpeedMilli / SIMULATION_CONSTANTS.tickRateHz);
    actor.xMilli = clamp(actor.xMilli + mulDiv1000(actor.dirXMilli, step), this.minXMilli, this.maxXMilli);
    actor.zMilli = clamp(actor.zMilli + mulDiv1000(actor.dirZMilli, step), this.minZMilli, this.maxZMilli);
  }

  _resolveInteractions() {
    for (let i = 0; i < this.actors.length; i++) {
      const a = this.actors[i];
      const isProtected = (a.flags & (STATE_FLAGS.Phased | STATE_FLAGS.Shielded)) !== 0;

      if (!isProtected) {
        for (let h = 0; h < this.hazards.length; h++) {
          const hz = this.hazards[h];
          if (this.currentTick < hz.activeFromTick || this.currentTick > hz.activeToTick) continue;
          const r = BigInt(hz.radiusMilli + a.colliderRadiusMilli);
          const dx = BigInt(a.xMilli - hz.xMilli);
          const dz = BigInt(a.zMilli - hz.zMilli);
          if (dx * dx + dz * dz <= r * r) {
            this.integrityMilli = Math.max(0, this.integrityMilli - HAZARD_DAMAGE_MILLI);
          }
        }
      }

      if (a.role === ACTOR_ROLE.Ghost && (a.flags & STATE_FLAGS.Intercepted) === 0) {
        if ((a.flags & STATE_FLAGS.Phased) === 0) {
          for (let j = 0; j < this.actors.length; j++) {
            if (i === j) continue;
            const other = this.actors[j];
            if (other.role === ACTOR_ROLE.Ghost) continue;
            if ((other.flags & (STATE_FLAGS.Phased | STATE_FLAGS.EmpStunned)) !== 0) continue;
            const r = BigInt(a.colliderRadiusMilli + other.colliderRadiusMilli);
            const dx = BigInt(a.xMilli - other.xMilli);
            const dz = BigInt(a.zMilli - other.zMilli);
            if (dx * dx + dz * dz <= r * r) {
              a.flags |= STATE_FLAGS.Intercepted;
              this.interceptCount++;
              break;
            }
          }
        }

        if ((a.flags & STATE_FLAGS.Intercepted) === 0) {
          const coreR = BigInt(this.coreRadiusMilli + a.colliderRadiusMilli);
          const cx = BigInt(a.xMilli - this.coreXMilli);
          const cz = BigInt(a.zMilli - this.coreZMilli);
          if (cx * cx + cz * cz <= coreR * coreR) {
            this.integrityMilli = Math.max(0, this.integrityMilli - CORE_BREACH_DAMAGE_MILLI);
          }
        }
      }
    }
  }
}
