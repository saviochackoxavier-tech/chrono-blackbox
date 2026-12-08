# System & Software Requirements

## Minimum Hardware Target
- **CPU:** Dual-core x86_64 (tested target profile: Intel Core i3-1005G1)
- **RAM:** 4 GB system memory (close heavy background browsers when running Unity Editor)
- **GPU:** Integrated graphics (Intel UHD / WebGL 1 or HTML5 2D Canvas)
- **Storage:** < 20 MB for repo source (`WebApp/`, `SharedSchema/`, `Research/`, Unity scripts)

## Software Runtimes
| Component | Minimum Version | Purpose |
| :--- | :--- | :--- |
| **Modern Browser** | Chrome 90+, Edge 90+, Firefox 90+, Safari 15+ | Runs `WebApp/` (`ES Modules` + `Web Crypto API` `crypto.subtle` + HTML5 Canvas) |
| **Node.js** | v18.0+ (with `node:crypto` `webcrypto`) | Runs `Research/parity_benchmark.js` and `npm run serve` / `npm run benchmark` |
| **Python** *(Optional)* | Python 3.9+ (stdlib only) | Runs local static server (`python -m http.server 8080`) or optional SHA-256 cross-checks |
| **Unity Editor** *(Optional for Engine B)* | Unity 2021.3 LTS / 2022.3 LTS / Unity 6 (URP or Built-in) | Compiles `UnityProject/Assets/_ChronoBlackbox/` and runs `BreachValidatorWindow` |

## Zero Third-Party Runtime Packages
- **npm dependencies:** None (`0` packages in `package.json`).
- **Python dependencies:** None (`requirements.txt` uses stdlib only).
- **Unity packages:** Standard Unity core + optional `Universal RP` (`com.unity.render-pipelines.universal`) with automatic `Unlit/Color` fallback.
