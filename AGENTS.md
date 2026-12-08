# CHRONO-BLACKBOX // Workspace Rules (Lean Dual-Engine)

- Active pipeline skill: `.antigravity/skills/chrono-blackbox-dual-engine/SKILL.md` (discovered via `.agents/skills.json`).
- **Engine B (Unity C#):** Primitive/2D runtime (`< 2k` tris, zero Blender/MakeHuman assets, `20 Hz` / `200`-tick fixed-point simulation, zero hot-loop GC allocations).
- **Engine A (Web):** Static HTML5 Canvas + Three.js + Web Crypto (`crypto.subtle` SHA-256) matching Unity's fixed-point math and canonical hash format (`"{seq}|{tick}|{actorId}|{eventType}|{payload}|{prevHash}"`).
- Enforce 1 pass per turn; halt self-correction if any Inspector metric `< 8.5 / 10`.
