# USER DECISIONS & ASYNCHRONOUS QUESTION QUEUE: SaaSFEA

> **How this works:**
> 1. **Agents** log pending non-blocking questions under **"Pending Questions for User Decision"**.
> 2. **You (the User)** type your decision in the `**User Decision:**` line.
> 3. **Agents** ingest answered decisions, schedule tasks in `TODO.md`, and move the item to **"Resolved Decisions Archive"**.

---

## ❓ Pending Questions for User Decision

*(No pending questions.)*

---

## ✅ Resolved Decisions Archive

### [Q-001] `theEngineeringZone` Shared Theme CSS Path
- **User Decision:** `look on ez.local or theengineeringzone.com for the color scheme if you cant find it...go for the fallack`
- **Resolution:** Linked `/css/theme.css` in `src/SaaSFEA.Web/wwwroot/index.html` with a minimal dark-mode CSS-variable fallback block for standalone `localhost` development (zero duplicate theme CSS).

### [Q-002] Phase 6 Structural Design Code Priority Order
- **User Decision:** `default is good :)`
- **Resolution:** Confirmed Phase 6 order in `TODO.md`: **ANSI/AISC 360-22 (LRFD & ASD)** first, followed by **ACI 318-19**, **AWC NDS**, and **AISI S100**.

### [Q-003] 3D WebGL Viewport Engine Choice
- **User Decision:** `as blazor-wasm native as possible and as speedy as possible...use best library for performance`
- **Resolution:** Scheduled in `TODO.md` Priority 3 to use thin, high-performance ES-module Blazor JS interop (minimal marshaling overhead, typed-array buffer transfers) with Three.js.

### [Q-004] Sparse Linear Solver Strategy in WASM
- **User Decision:** `pure C# csr solver with best memory management...blazor-wasm needs every sliver of optimization it can get...`
- **Resolution:** Scheduled in `TODO.md` Priority 2 to build a pure-C# CSR sparse solver with `ArrayPool<T>` / `Span<T>` memory optimization for Blazor WASM.
