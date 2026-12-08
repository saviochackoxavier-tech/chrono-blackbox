import fs from 'node:fs';
import path from 'node:path';
import { performance } from 'node:perf_hooks';
import { fileURLToPath } from 'node:url';

async function ensureWebCrypto() {
  if (globalThis.crypto && globalThis.crypto.subtle) return true;
  try {
    const { webcrypto } = await import('node:crypto');
    if (webcrypto && webcrypto.subtle) {
      globalThis.crypto = webcrypto;
      return true;
    }
  } catch {
    return false;
  }
  return false;
}

function stats(samples) {
  const sorted = [...samples].sort((a, b) => a - b);
  const sum = samples.reduce((acc, v) => acc + v, 0);
  return {
    runs: samples.length,
    avgMs: Number((sum / samples.length).toFixed(4)),
    minMs: Number(sorted[0].toFixed(4)),
    maxMs: Number(sorted[sorted.length - 1].toFixed(4))
  };
}

function validateRelicSeedSchema(seed, schema) {
  const missing = schema.required.filter((k) => !(k in seed));
  const extra = Object.keys(seed).filter((k) => !(k in schema.properties));
  const hex64 = /^[0-9a-f]{64}$/;
  const validHashes = hex64.test(seed.finalStateHash) && hex64.test(seed.chainRootHash);
  return { ok: missing.length === 0 && extra.length === 0 && validHashes, missing, extra, validHashes };
}

async function main() {
  const cryptoOk = await ensureWebCrypto();
  if (!cryptoOk) {
    console.error('[parity_benchmark] WebCrypto subtle API unavailable in this Node environment.');
    process.exitCode = 2;
    return;
  }

  const { verifyChain, computeEntryHash } = await import('../WebApp/forensics.js');
  const { FixedPointTimelineEngine } = await import('../WebApp/timeline_engine.js');

  const rootDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
  const scenarioPath = path.join(rootDir, 'SharedSchema', 'breach_01.json');
  const relicSchemaPath = path.join(rootDir, 'Schemas', 'relic_seed.schema.json');
  const unityBenchPath = path.join(rootDir, 'Research', 'unity_benchmark.json');

  const scenario = JSON.parse(fs.readFileSync(scenarioPath, 'utf8'));
  const relicSchema = JSON.parse(fs.readFileSync(relicSchemaPath, 'utf8'));

  // 1. Tamper detection check on breach_01.json
  const verifySamples = [];
  let forensicRes = null;
  for (let i = 0; i < 20; i++) {
    const t0 = performance.now();
    forensicRes = await verifyChain(scenario.genesisHash, scenario.forensicLog);
    verifySamples.push(performance.now() - t0);
  }
  if (forensicRes.isValid || forensicRes.firstTamperedSeq !== 3) {
    throw new Error(`Expected planted tamper at seq 3, got isValid=${forensicRes.isValid}, seq=${forensicRes.firstTamperedSeq}`);
  }

  // 2. Clean-chain reconstruction check
  const cleanScenario = structuredClone(scenario);
  let prev = cleanScenario.genesisHash;
  for (const e of cleanScenario.forensicLog) {
    e.prevHash = prev;
    e.hash = await computeEntryHash(e.seq, e.tick, e.actorId, e.eventType, e.payload, prev);
    prev = e.hash;
  }
  const cleanRes = await verifyChain(cleanScenario.genesisHash, cleanScenario.forensicLog);
  if (!cleanRes.isValid || cleanRes.verifiedEntries !== cleanScenario.forensicLog.length) {
    throw new Error('Reconstructed clean chain failed verification.');
  }

  // 3. Fixed-point simulation benchmark (tampered scenario + clean scenario)
  const engine = new FixedPointTimelineEngine();
  const simSamples = [];
  let finalStateHash = '';
  for (let i = 0; i < 20; i++) {
    const t0 = performance.now();
    engine.loadScenario(scenario, forensicRes.isValid);
    engine.runToEnd();
    finalStateHash = await engine.computeFinalStateHash();
    simSamples.push(performance.now() - t0);
  }

  const seed = await engine.exportRelicSeed(
    forensicRes.chainRootHash,
    forensicRes.verifiedEntries,
    forensicRes.firstTamperedSeq,
    '2026-12-08T00:00:00Z'
  );
  const schemaCheck = validateRelicSeedSchema(seed, relicSchema);
  if (!schemaCheck.ok) {
    throw new Error(`Relic seed schema check failed: ${JSON.stringify(schemaCheck)}`);
  }

  // 4. Optional cross-engine comparison against Unity export
  let unityComparison = { available: false };
  if (fs.existsSync(unityBenchPath)) {
    const unity = JSON.parse(fs.readFileSync(unityBenchPath, 'utf8'));
    unityComparison = {
      available: true,
      finalStateHashMatch: unity.finalStateHash === seed.finalStateHash,
      chainRootHashMatch: unity.chainRootHash === seed.chainRootHash,
      firstTamperedSeqMatch: unity.firstTamperedSeq === forensicRes.firstTamperedSeq,
      integrityMilliMatch: unity.integrityMilli === engine.integrityMilli,
      interceptCountMatch: unity.interceptCount === engine.interceptCount,
      unityVerifyMs: unity.verifyMs,
      unitySimMs: unity.simMs
    };
  }

  const report = {
    scenarioId: scenario.scenarioId,
    tamperCheck: {
      expectedFirstTamperedSeq: 3,
      observedFirstTamperedSeq: forensicRes.firstTamperedSeq,
      chainRootHash: forensicRes.chainRootHash
    },
    cleanChainCheck: {
      isValid: cleanRes.isValid,
      verifiedEntries: cleanRes.verifiedEntries
    },
    engineAWeb: {
      totalTicks: engine.currentTick,
      integrityMilli: engine.integrityMilli,
      interceptCount: engine.interceptCount,
      coreOutcome: seed.coreOutcome,
      finalStateHash: seed.finalStateHash,
      verifyTiming: stats(verifySamples),
      simTiming: stats(simSamples)
    },
    schemaCheck,
    unityComparison
  };

  fs.writeFileSync(path.join(rootDir, 'Research', 'web_relic_seed.json'), JSON.stringify(seed, null, 2) + '\n', 'utf8');
  fs.writeFileSync(path.join(rootDir, 'Research', 'benchmark_report.json'), JSON.stringify(report, null, 2) + '\n', 'utf8');

  const csvRows = [
    'engine,scenario,ticks,integrity_milli,intercepts,outcome,first_tampered_seq,verify_avg_ms,sim_avg_ms,final_state_hash',
    `WebEngineA,${scenario.scenarioId},${engine.currentTick},${engine.integrityMilli},${engine.interceptCount},${seed.coreOutcome},${forensicRes.firstTamperedSeq},${report.engineAWeb.verifyTiming.avgMs},${report.engineAWeb.simTiming.avgMs},${seed.finalStateHash}`
  ];
  if (unityComparison.available) {
    const u = JSON.parse(fs.readFileSync(unityBenchPath, 'utf8'));
    csvRows.push(`UnityEngineB,${u.scenarioId},${u.totalTicks},${u.integrityMilli},${u.interceptCount},${u.coreOutcome},${u.firstTamperedSeq},${u.verifyMs},${u.simMs},${u.finalStateHash}`);
  }
  fs.writeFileSync(path.join(rootDir, 'Research', 'benchmark_report.csv'), csvRows.join('\n') + '\n', 'utf8');

  console.log(JSON.stringify(report, null, 2));
}

main().catch((err) => {
  console.error('[parity_benchmark] FAILED:', err);
  process.exitCode = 1;
});
