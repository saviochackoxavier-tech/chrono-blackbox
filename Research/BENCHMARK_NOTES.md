# CHRONO-BLACKBOX // Cross-Engine Parity & Benchmark Notes

1. **Engine B (Unity):** Open `Chrono-Blackbox > Breach Validator` (`BreachValidatorWindow.cs`), click **Validate & Benchmark**, then **Export Seed & Benchmark** to write `Research/unity_relic_seed.json` and `Research/unity_benchmark.json`.
2. **Engine A (Web / Node 18+):** Run `node Research/parity_benchmark.js` from repo root to validate `SharedSchema/breach_01.json` (planted tamper `seq=3`), benchmark `forensics.js` + `timeline_engine.js`, verify `Schemas/relic_seed.schema.json`, and compare hashes against `Research/unity_benchmark.json` when present.
3. **Artifacts Generated:** `Research/benchmark_report.json`, `Research/benchmark_report.csv`, `Research/web_relic_seed.json`.
