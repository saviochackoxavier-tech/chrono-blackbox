# Legal, Licensing, and Compliance Notice

## 1. License & AS-IS Disclaimer
This repository is licensed under the [MIT License](./LICENSE). The software, schemas, sample scenarios, and benchmark outputs are provided **"AS IS"**, without warranty of any kind, express or implied, including merchantability, fitness for a particular purpose, or non-infringement.

## 2. Research & Engineering Artifact Disclaimer
CHRONO-BLACKBOX is an experimental **simulation and deterministic hash-chain verification tool** for software engineering and research benchmarking.
- Generated artifacts (`relic_seed.json`, `benchmark_report.json`, `benchmark_report.csv`) are **not** certified digital forensic evidence, legal proof, compliance audits, or legal advice.
- Do not rely on this project as a standalone legal chain-of-custody system without independent accredited tooling and qualified legal/forensic review.

## 3. Cryptography & Data Privacy Notice
- **Cryptography:** Uses only standard, publicly documented **SHA-256** message digests for deterministic integrity verification. It implements no proprietary ciphers, bulk encryption, or key-management escrow.
- **Zero Telemetry & Local Processing:** All scenario loading, hashing, and simulation run locally in the user's browser, Node.js runtime, or Unity Editor. No personal data or telemetry is collected or transmitted by the software. (Optional Three.js visualization loads from `cdn.jsdelivr.net` only when online; offline execution falls back to local HTML5 2D Canvas.)

## 4. Authorized Use & Statutory Awareness (India + International)
Users are solely responsible for ensuring lawful, authorized use under all applicable local and international laws:
- **Authorized Testing Only:** Run forensic verification, tamper probes, and breach simulations strictly on systems, logs, and synthetic datasets you own or have explicit written authorization to test.
- **India Statutory Context:** Where used within India, users must comply with the **Information Technology Act, 2000** (including Section 43 and Section 66 prohibitions on unauthorized access or tampering with computer systems/data) and note that electronic record admissibility in legal proceedings is governed by the **Bharatiya Sakshya Adhiniyam, 2023** (including Section 63 requirements for electronic records and certification), which this research prototype does not replace.
- **Third-Party Assets:** If deploying the optional Three.js CDN integration, review Three.js MIT licensing terms independently.
