# USER DECISIONS & ASYNCHRONOUS QUESTION QUEUE: SaaSFEA

> **How this works:**
> 1. **Agents** log pending non-blocking questions under **"Pending Questions for User Decision"**.
> 2. **You (the User)** type your decision in the `**User Decision:**` line.
> 3. **Agents** ingest answered decisions, schedule tasks in `TODO.md`, and move the item to **"Resolved Decisions Archive"**.

---

## ❓ Pending Questions for User Decision

### [Q-001] `theEngineeringZone` Shared Theme CSS Path
- **Context:** `SaaSFEA.Web` must consume `theEngineeringZone` theme tokens without duplicating theme CSS.
- **Safe Non-Blocking Default:** Link `/css/theme.css` in `src/SaaSFEA.Web/wwwroot/index.html` and provide a minimal CSS-variable fallback block for standalone `localhost` development.
- **Options:** Confirm `/css/theme.css`, or specify an alternate stylesheet URL / shared package path.
- **User Decision:** look on ez.local or theengineeringzone.com for the color scheme if you cant find it...go for the fallack

### [Q-002] Phase 6 Structural Design Code Priority Order
- **Context:** Multiple design codes are planned for Phase 6 (AISC 360-22, ACI 318-19, AWC NDS, AISI S100, Eurocode).
- **Safe Non-Blocking Default:** Implement **ANSI/AISC 360-22 (LRFD & ASD)** hot-rolled steel first, followed by **ACI 318-19** concrete, **AWC NDS** wood, and **AISI S100** cold-formed steel.
- **Options:** Confirm default order or specify an alternate first code.
- **User Decision:** default is good :)

### [Q-003] 3D WebGL Viewport Engine Choice
- **Context:** Phase 3 requires an interactive 2D/3D viewport in Blazor WASM on the main thread.
- **Safe Non-Blocking Default:** **Three.js** via thin ES-module Blazor JS interop (lightweight, CAD/diagram friendly, reads CSS custom properties at runtime).
- **Options:** Confirm Three.js, or switch to Babylon.js.
- **User Decision:** as blazor-wasm native as possible and as speedy as possible...use best library for performance 

### [Q-004] Sparse Linear Solver Strategy in WASM
- **Context:** Phase 2 requires a fast, reliable sparse direct solver that compiles cleanly to .NET 10 Blazor WebAssembly without native C/Fortran linking issues.
- **Safe Non-Blocking Default:** Pure managed C# CSR sparse matrix engine (`SaaSFEA.Core.Numerics` with Reverse Cuthill-McKee reordering and $LDL^T$/Cholesky factorization).
- **Options:** Confirm pure managed C# CSR solver, or specify a NuGet package preference (e.g., `CSparse`).
- **User Decision:** pure C# csr solver with best memory management...blazor-wasm needs every sliver of optimization it can get...

---

## ✅ Resolved Decisions Archive
