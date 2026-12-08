import { verifyChain, runTamperProbe } from './forensics.js';
import { FixedPointTimelineEngine, SIMULATION_CONSTANTS } from './timeline_engine.js';
import { ArenaRenderer } from './arena_renderer.js';

const engine = new FixedPointTimelineEngine();
let renderer = null;
let loadedScenario = null;
let forensicReport = null;
let playing = false;
let lastTimeMs = 0;
let accumulator = 0;
let tamperMode = false;

const MAX_SCENARIO_BYTES = 2 * 1024 * 1024;
const MAX_LOG_ENTRIES = 10000;
const el = (id) => document.getElementById(id);

function validateScenarioInput(s) {
  if (!s || typeof s !== 'object' || Array.isArray(s)) throw new Error('Malformed scenario JSON.');
  if (s.tickRateHz !== 20 || s.totalTicks !== 200) throw new Error('Unsupported tickRateHz/totalTicks.');
  const b = s.vaultBounds;
  const c = s.corePosition;
  if (!b || !Number.isFinite(b.minX) || !Number.isFinite(b.maxX) || !Number.isFinite(b.minZ) || !Number.isFinite(b.maxZ) || b.minX >= b.maxX || b.minZ >= b.maxZ) {
    throw new Error('Invalid vaultBounds.');
  }
  if (!c || !Number.isFinite(c.x) || !Number.isFinite(c.z) || !Number.isFinite(s.coreRadius) || s.coreRadius <= 0 || !Number.isFinite(s.maxIntegrity) || s.maxIntegrity <= 0) {
    throw new Error('Invalid core/integrity parameters.');
  }
  if (!Array.isArray(s.agents) || s.agents.length === 0) throw new Error('Agents array required.');
  if (!Array.isArray(s.forensicLog) || s.forensicLog.length > MAX_LOG_ENTRIES) throw new Error('Invalid forensicLog.');
}

async function loadScenarioData(scenario) {
  validateScenarioInput(scenario);
  loadedScenario = scenario;
  forensicReport = tamperMode
    ? await runTamperProbe(scenario.genesisHash, scenario.forensicLog, 1, 'FORCED_TAMPER_PROBE')
    : await verifyChain(scenario.genesisHash, scenario.forensicLog);

  engine.loadScenario(scenario, forensicReport.isValid);
  renderer.initArena(engine);
  renderer.render(engine);
  renderLogTable();
  await updateHud(true);
}

let hudBusy = false;
async function updateHud(refreshHash = false) {
  if (!loadedScenario || !forensicReport) return;
  el('stat-tick').textContent = `${engine.currentTick} / ${engine.totalTicks}`;
  el('stat-integrity').textContent = `${(engine.integrity01 * 100).toFixed(1)}%`;
  el('stat-outcome').textContent = engine.computeOutcome();
  el('stat-intercepts').textContent = String(engine.interceptCount);
  el('stat-chain').textContent = forensicReport.isValid
    ? `VALID (${forensicReport.verifiedEntries}/${forensicReport.totalEntries})`
    : `TAMPERED @ seq ${forensicReport.firstTamperedSeq}`;
  el('stat-chain').className = forensicReport.isValid ? 'badge ok' : 'badge err';
  el('stat-root').textContent = forensicReport.chainRootHash || '-';
  if ((refreshHash || engine.isComplete || !playing) && !hudBusy) {
    hudBusy = true;
    try {
      el('stat-statehash').textContent = await engine.computeFinalStateHash();
    } finally {
      hudBusy = false;
    }
  }
}

function renderLogTable() {
  const tbody = el('log-tbody');
  tbody.replaceChildren();
  const entries = Array.isArray(loadedScenario?.forensicLog) ? loadedScenario.forensicLog : [];
  for (let i = 0; i < entries.length; i++) {
    const e = entries[i] || {};
    const tr = document.createElement('tr');
    if (!forensicReport.isValid && e.seq === forensicReport.firstTamperedSeq) {
      tr.className = 'tamper-row';
    }
    const hashPreview = typeof e.hash === 'string' ? `${e.hash.slice(0, 16)}…` : '-';
    const cells = [e.seq, e.tick, e.actorId ?? '', e.eventType ?? '', e.payload ?? '', hashPreview];
    for (let c = 0; c < cells.length; c++) {
      const td = document.createElement('td');
      if (c === 5) td.className = 'mono';
      td.textContent = String(cells[c] ?? '');
      tr.appendChild(td);
    }
    tbody.appendChild(tr);
  }
}

function frame(nowMs) {
  if (!lastTimeMs) lastTimeMs = nowMs;
  const dt = Math.min(0.25, (nowMs - lastTimeMs) * 0.001);
  lastTimeMs = nowMs;

  if (playing && loadedScenario && !engine.isComplete) {
    accumulator += dt;
    let stepped = false;
    while (accumulator >= SIMULATION_CONSTANTS.fixedDeltaSeconds && !engine.isComplete) {
      accumulator -= SIMULATION_CONSTANTS.fixedDeltaSeconds;
      if (engine.stepTick()) {
        renderer.recordTick(engine);
        stepped = true;
      }
    }
    if (stepped) {
      renderer.render(engine);
      updateHud();
    }
    if (engine.isComplete) playing = false;
  }
  requestAnimationFrame(frame);
}

async function exportSeed() {
  if (!loadedScenario || !forensicReport) return;
  const seed = await engine.exportRelicSeed(
    forensicReport.chainRootHash,
    forensicReport.verifiedEntries,
    forensicReport.firstTamperedSeq,
    new Date().toISOString()
  );
  const blob = new Blob([JSON.stringify(seed, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `${seed.seedId || 'relic_seed'}.json`;
  a.click();
  URL.revokeObjectURL(url);
}

window.addEventListener('DOMContentLoaded', async () => {
  renderer = new ArenaRenderer(el('arena-2d'), el('arena-3d'));

  el('btn-play').addEventListener('click', () => { playing = !playing; });
  el('btn-step').addEventListener('click', async () => {
    playing = false;
    if (engine.stepTick()) {
      renderer.recordTick(engine);
      renderer.render(engine);
      await updateHud();
    }
  });
  el('btn-reset').addEventListener('click', async () => {
    playing = false;
    if (loadedScenario) await loadScenarioData(loadedScenario);
  });
  el('btn-tamper').addEventListener('click', async () => {
    tamperMode = !tamperMode;
    if (loadedScenario) await loadScenarioData(loadedScenario);
  });
  el('btn-export').addEventListener('click', exportSeed);
  el('file-input').addEventListener('change', async (ev) => {
    const file = ev.target.files?.[0];
    if (!file) return;
    try {
      if (file.size > MAX_SCENARIO_BYTES) throw new Error('File exceeds 2 MB limit.');
      await loadScenarioData(JSON.parse(await file.text()));
    } catch (err) {
      el('stat-chain').textContent = err instanceof Error ? err.message : 'Invalid JSON file';
      el('stat-chain').className = 'badge err';
    }
  });

  try {
    const resp = await fetch('../SharedSchema/breach_01.json');
    if (resp.ok) await loadScenarioData(await resp.json());
  } catch {
    el('stat-chain').textContent = 'Load breach_01.json via file picker';
  }

  requestAnimationFrame(frame);
});
