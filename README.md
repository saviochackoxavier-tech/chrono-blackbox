# CHRONO-BLACKBOX // Dual-Engine Forensic Vault

A deterministic **20 Hz / 200-tick** forensic tactical simulator and **SHA-256 log-chain verifier** built across two synchronized runtimes sharing one JSON contract:
- **Engine A (Web Runtime):** Zero-dependency HTML5 Canvas + optional Three.js + Web Crypto (`crypto.subtle`) browser simulator (`/WebApp/`).
- **Engine B (Unity C#):** Ultra-light native-primitive runtime (`< 2k` tris, zero external 3D rigs/meshes) with an Editor validation window (`/UnityProject/`).
- **Research Harness:** Automated Node.js parity & latency benchmark (`/Research/parity_benchmark.js`) exporting JSON/CSV reports.

---

## Why It Was Built & Problems Solved

| Problem | How CHRONO-BLACKBOX Solves It |
| :--- | :--- |
| **Silent Audit Log Tampering** | Sequential SHA-256 hash chaining (`"{seq}\|{tick}\|{actorId}\|{eventType}\|{payload}\|{prevHash}"`) pinpoints the exact `firstTamperedSeq` on load. |
| **Cross-Runtime Float Drift** | Pure integer `x1000` milli-unit fixed-point arithmetic (`ToMilli`, `iSqrt64`, `Math.trunc` / `int64` division) guarantees byte-identical state hashes across C# and JS. |
| **Heavy 3D Overhead on 4 GB RAM** | Eliminates external rigs, Blender pipelines, and per-tick heap allocations; renders via pre-allocated typed arrays and `< 2k`-triangle Unity primitives / 2D Canvas. |

---

## Architecture & Module Map

| Module | Path | Responsibility |
| :--- | :--- | :--- |
| **Shared Contracts & Sample** | `Schemas/`, `SharedSchema/breach_01.json` | Draft 2020-12 JSON schemas (`breach_scenario`, `relic_seed`) and 6-entry sample scenario with planted tamper at `seq = 3`. |
| **Engine A — Forensics** | `WebApp/forensics.js` | Web Crypto SHA-256 chain verifier, `0..200` tick & `2048`-char field validation, `runTamperProbe`. |
| **Engine A — Fixed-Point Sim** | `WebApp/timeline_engine.js` | `Int32`/`BigInt` `x1000` 20 Hz simulator (`Move`, `PhaseShift`, `Shield`, `EMPPulse`, `Decoy`) and `relic_seed.json` exporter. |
| **Engine A — Renderer & UI** | `WebApp/arena_renderer.js`, `WebApp/vault.js`, `WebApp/index.html` | Typed-array 2D Canvas + optional low-power Three.js view, XSS-safe (`textContent`) log table, `2 MB` JSON upload guard. |
| **Engine B — Unity Core & Forensics** | `UnityProject/Assets/_ChronoBlackbox/Scripts/` | `SimulationContracts.cs`, `FixedPointTimelineEngine.cs`, `ForensicLogValidator.cs`, `PrimitiveArenaBootstrap.cs`. |
| **Engine B — Unity Editor** | `UnityProject/Assets/_ChronoBlackbox/Editor/BreachValidatorWindow.cs` | Headless `Chrono-Blackbox > Breach Validator` window exporting `unity_relic_seed.json` & `unity_benchmark.json`. |
| **Research Parity Harness** | `Research/parity_benchmark.js` | Runs 20x verify/sim benchmarks, validates `relic_seed.schema.json`, and diffs Engine A vs Engine B hashes. |

### Pipeline 1 — SHA-256 Chain & Tamper Detection
```mermaid
flowchart LR
  A["Scenario JSON (<= 2 MB)"] --> B["Bounds & Field Guard (tick 0..200, len <= 2048)"]
  B --> C["Entry i: seq|tick|actorId|eventType|payload|prevHash"]
  C --> D["SHA-256 Digest (Web Crypto / .NET SHA256)"]
  D --> E{"hash == computed AND prevHash == expected?"}
  E -- Yes --> F["Advance expectedPrev, VerifiedEntries++"]
  E -- No --> G["Halt & Flag firstTamperedSeq = i (Corrupted)"]
```

### Pipeline 2 — Cross-Engine `x1000` Fixed-Point Parity
```mermaid
flowchart TD
  S["SharedSchema/breach_01.json"] --> W["Engine A: WebApp/timeline_engine.js (BigInt/Int32 x1000)"]
  S --> U["Engine B: FixedPointTimelineEngine.cs (int32/int64 x1000)"]
  W --> WH["finalStateHash + web_relic_seed.json"]
  U --> UH["finalStateHash + unity_relic_seed.json"]
  WH --> P["Research/parity_benchmark.js"]
  UH --> P
  P --> R["Research/benchmark_report.json & .csv"]
```

### Repository Tree
```text
chrono-blackbox/
├── .agents/skills.json
├── .antigravity/skills/chrono-blackbox-dual-engine/SKILL.md
├── AGENTS.md
├── Schemas/
│   ├── breach_scenario.schema.json
│   └── relic_seed.schema.json
├── SharedSchema/
│   └── breach_01.json
├── WebApp/
│   ├── index.html
│   ├── vault.js
│   ├── forensics.js
│   ├── timeline_engine.js
│   └── arena_renderer.js
├── UnityProject/Assets/_ChronoBlackbox/
│   ├── Editor/ (ChronoBlackbox.Editor.asmdef, BreachValidatorWindow.cs)
│   └── Scripts/
│       ├── Core/ (ChronoBlackbox.Core.asmdef, SimulationContracts.cs, FixedPointTimelineEngine.cs)
│       ├── Forensics/ (ChronoBlackbox.Forensics.asmdef, IForensicLogValidator.cs, ForensicLogValidator.cs)
│       └── QuantumCore/ (ChronoBlackbox.QuantumCore.asmdef, IQuantumCoreTelemetry.cs, PrimitiveArenaBootstrap.cs)
└── Research/
    ├── parity_benchmark.js
    ├── BENCHMARK_NOTES.md
    ├── benchmark_report.json
    ├── benchmark_report.csv
    └── web_relic_seed.json
```

---

## Real-World Case Studies

1. **Regulated Incident & Audit Log Forensics:** Security and compliance teams ingesting exported event timelines (up to `10,000` entries) need deterministic proof of *where* a log chain diverged. By linking each record's `prevHash` to the prior SHA-256 digest and capping field/tick ranges, `ForensicLogValidator` / `forensics.js` isolates `firstTamperedSeq` in `~1.65 ms` (20-run average) without server round-trips.
2. **Deterministic Multi-Platform Edge Verification:** Distributed tactical/robotics replays often diverge between C# native clients and browser dashboards due to IEEE-754 floating-point differences. Quantizing positions and velocities into `x1000` integer milli-units with `ISqrt64` normalization lets a 4 GB RAM laptop verify identical `finalStateHash` outputs across Web and Unity.

---

## Verified Walkthrough Examples

1. **Detecting Planted Tampering (`SharedSchema/breach_01.json`):**
   - Entry `seq = 3` alters `payload` to `"PhaseShift(9999,0);TAMPERED"`.
   - Both `forensics.js` and the Python SHA-256 audit halt at index `3`:
     `observedFirstTamperedSeq = 3`, `chainRootHash = f1e3ee47a8e649eec6f2465fa292e34f4f2a9277b18a50b888b15f9e97de45ff`.
   - In the WebApp HUD (`http://127.0.0.1:8080/WebApp/`), `stat-chain` renders `TAMPERED @ seq 3` with row `3` highlighted.
2. **Reconstructing Clean Chain & Verifying `finalStateHash`:**
   - Recomputing `seq 0..5` hashes in `Research/parity_benchmark.js` confirms `cleanChainCheck.isValid = true` (`verifiedEntries = 6`).
   - Running all `200` fixed ticks on `breach_01.json` (with `hashChainValid = false`) yields:
     `totalTicks = 200`, `integrityMilli = 41000`, `interceptCount = 1`, `coreOutcome = "Corrupted"`,
     `finalStateHash = ba470306a39689b31fe476fbfa5c3ec9095ace7ff7f81485c88f541f6e2d46f1` (verified byte-identical between Node Engine A and independent Python `x1000` reference; `simTiming.avgMs = 1.1361`).
3. **Exporting `relic_seed.json` & Running the Parity Benchmark:**
   ```bash
   node Research/parity_benchmark.js
   ```
   - Exports `Research/web_relic_seed.json` (`schemaCheck.ok = true` against `Schemas/relic_seed.schema.json`), `Research/benchmark_report.json`, and `Research/benchmark_report.csv`.

---

## Quickstart, Live Test & Deployment

- **Local WebApp Preview:**
  ```bash
  python -m http.server 8080 --bind 127.0.0.1
  # Open http://127.0.0.1:8080/WebApp/
  ```
- **Temporary External Tunnel:**
  ```bash
  cloudflared tunnel --url http://127.0.0.1:8080
  # Open <tunnel-url>/WebApp/
  ```
- **Static Deploy (GitHub Pages / Netlify):** Publish the repository root (`WebApp/` + `SharedSchema/`) and open `https://saviochackoxavier-tech.github.io/chrono-blackbox/WebApp/`.
- **Unity Engine B Validation:** Open `UnityProject/` in Unity Editor → `Chrono-Blackbox > Breach Validator` → **Validate & Benchmark** → **Export Seed & Benchmark**, then re-run `node Research/parity_benchmark.js`.

---

## Documentation & Governance
- [REQUIREMENTS.md](./REQUIREMENTS.md) — Runtime, browser, Unity, and hardware requirements.
- [SECURITY.md](./SECURITY.md) — Threat model, input caps, and reporting policy.
- [LEGAL_AND_COMPLIANCE.md](./LEGAL_AND_COMPLIANCE.md) — Terms, warranties, and India/international statutory notices.
- [LICENSE](./LICENSE) — MIT License.
