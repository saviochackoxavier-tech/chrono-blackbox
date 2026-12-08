---
name: chrono-blackbox-dual-engine
description: >-
  Token-lean 5-pass loop for CHRONO-BLACKBOX across Unity C# (<2k tris primitive runtime) and
  Web Canvas/Three.js + Web Crypto, sharing one JSON contract and parity benchmark.
---

# CHRONO-BLACKBOX DUAL-ENGINE (TOKEN-LEAN EDITION)

## 1. OBJECTIVE
Build **CHRONO-BLACKBOX** across **two synchronized engines sharing one JSON contract** plus a **reproducible cross-engine determinism & tamper-detection benchmark**:
- **Engine B (Unity C#):** Ultra-light primitive/2D runtime (< 2k tris, zero external 3D models/Blender/MakeHuman, value-type structs, `FixedUpdate` / 20 Hz / 200-tick simulation, SHA-256 chain validation).
- **Engine A (Web Runtime):** Lightweight HTML5 Canvas + Three.js + Web Crypto (`crypto.subtle` SHA-256) browser simulator & Relic Vault showcase.
- **Research Output:** Deterministic cross-engine state hash & latency comparison (`benchmark_report.json` / CSV).

## 2. CONTEXT & HARD CONSTRAINTS
- **Hardware Guardrail (i3-1005G1, ~4 GB RAM, Intel UHD):** No heavy meshes, no Blender/MakeHuman pipelines, no large dependencies, zero per-frame allocations in hot loops.
- **Canonical SHA-256 Format:** UTF-8 string `"{seq}|{tick}|{actorId}|{eventType}|{payload}|{prevHash}"` encoded as 64 lowercase hex characters.
- **Token Budget Rule (Strict):**
  - Output **only** unified diffs or code for files created/modified in the current pass.
  - Omit repetitive boilerplate, long prose, and re-listing unchanged files.
  - Keep state summary to **≤ 4 short bullets** and score table to **4 compact rows**.

## 3. ACTION STEPS (1 PASS PER TURN)
- **Pass 2:** `ForensicLogValidator.cs` (`System.Security.Cryptography` SHA-256 chain audit, `firstTamperedSeq` detection, tamper test helper) + `/SharedSchema/breach_01.json` (sample log chain with planted tamper).
- **Pass 3:** `FixedPointTimelineEngine.cs` (20 Hz / 200-tick deterministic integer/fixed-point simulation for `Move`, `PhaseShift`, `Shield`, `EMPPulse`, `Decoy` + `relic_seed.json` hash export) & `PrimitiveArenaBootstrap.cs` (runtime primitives + `LineRenderer` only).
- **Pass 4:** Engine A Web app (`/WebApp/index.html`, `forensics.js`, `timeline_engine.js`, `arena_renderer.js`, `vault.js`) using fixed-point math matching Unity C#.
- **Pass 5:** `BreachValidatorWindow.cs` (Unity Editor validator) + `/Research/parity_benchmark.js` (verifies byte-identical hashes & logs benchmark metrics between Web and Unity).

## 4. INSPECTOR (GRADE 1–10 PER PASS)
1. **Parity & Determinism:** Fixed-point/canonical hashing matches across specs.
2. **Low-RAM Safety:** Zero heavy 3D assets, zero hot-loop GC churn.
3. **Spec & API Fit:** Clean C#/.asmdef/Web Crypto compliance.
4. **Token Economy:** Minimal tokens, high signal, zero fluff.
*(Rule: Any score < 8.5 triggers immediate fix before advancing.)*

## 5. STOP CONDITION
- Halt & finalize when **Passes 2–5** complete, all Inspector scores are **≥ 8.5**, and cross-engine hash parity is verified; **max 7 total turns** from Pass 2 (output blocker list with file:line if capped).
