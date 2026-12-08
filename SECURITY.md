# Security Policy

## Supported Scope
Security fixes apply to the active dual-engine components on `main`:
- `WebApp/*` (Engine A static browser simulator & Web Crypto verifier)
- `UnityProject/Assets/_ChronoBlackbox/*` (Engine B C# core, forensics, and Editor validator)
- `Research/parity_benchmark.js` and `Schemas/*.schema.json`

## Threat Model & Built-In Input Guardrails
CHRONO-BLACKBOX executes **client-side / offline** on user-supplied JSON scenarios. No backend server, database, authentication store, or network telemetry exists. Built-in boundaries include:
- **XSS Prevention:** `WebApp/vault.js` renders all untrusted JSON log fields strictly via `textContent` (zero `innerHTML` interpolation).
- **Resource & DoS Caps:** Scenario JSON files are capped at `2 MB`, forensic logs at `10,000` entries, log string fields (`actorId`, `eventType`, `payload`) at `2,048` characters, and simulation ticks strictly to `0..200`.
- **Numeric Overflow Guards:** Fixed-point `ToMilli` / `toMilli` rejects `NaN`/`Infinity` and clamps values to `±1,000,000` milli-units (`±1000 m`) to prevent `int32` wraparound.
- **Cryptographic Primitive:** Standard **SHA-256** (`System.Security.Cryptography.SHA256` in C#; `crypto.subtle.digest('SHA-256', ...)` in Web/Node) over canonical UTF-8 strings for integrity/tamper detection (not encryption or key secrecy).

## Reporting a Vulnerability
Please do **not** open public GitHub issues for unpatched security vulnerabilities. Report privately via GitHub Security Advisories on `saviochackoxavier-tech/chrono-blackbox` with:
1. Affected file path and line numbers.
2. Minimal malformed JSON or reproduction steps.
3. Observed vs. expected behavior.
