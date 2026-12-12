# ROADMAP: SaaSFEA

> **Vision:** A 100% client-side C# (.NET 10) Blazor WebAssembly Finite Element Analysis & Structural Design platform hosted under **The Engineering Zone** (`/fea/` and `/beta/fea/`), unifying the workflows of **SAP2000**, **RISA-2D**, **RISA-3D**, and **STAAD.Pro** with bidirectional native file compatibility, spreadsheet-style inputs for every data type, and shared `theEngineeringZone` theme tokens.

---

## Phase 1: Solution Scaffolding, Theme Integration & Unit-Safe Foundation
- Create `SaaSFEA.sln` (`SaaSFEA.Core`, `SaaSFEA.IO`, `SaaSFEA.Web`, `SaaSFEA.Core.Tests`, `SaaSFEA.IO.Tests`) targeting `.NET 10`.
- Enforce `TreatWarningsAsErrors=true`, nullable reference types, and XML doc comments via `Directory.Build.props`.
- Wire `theEngineeringZone` shared theme CSS tokens (no duplicate theme CSS) and verify `/fea/` & `/beta/fea/` subpath routing + hardened Nginx container.
- Implement strongly-typed SI internal storage (`N`, `m`, `rad`, `Pa`, `kg`) with lossless display/input unit conversion (`kip-ft`, `kip-in`, `kN-m`, `N-mm`, `lb-ft`) and non-negative geometry guards.

## Phase 2: Core 1D/2D/3D Frame & Truss Solver + Benchmark Suite
- Implement canonical `StructuralModel` IR (Nodes, Materials, Sections, Frame/Truss Members, End Releases, Rigid Offsets, Supports/Springs, Load Cases, Load Combinations).
- Implement 2D/3D Truss and 2D/3D Frame (Euler-Bernoulli & Timoshenko shear deformation) element stiffness matrices, 3D local-to-global transformations (roll angle & K-node orientation), static condensation for end releases, rigid offsets, and fixed-end forces (point, uniform, trapezoidal, thermal, self-weight).
- Implement pure-C# CSR sparse matrix assembler, Reverse Cuthill-McKee (RCM) bandwidth reordering, and sparse $LDL^T$/Cholesky direct solver with stability/singularity diagnostics.
- Verify against published **SAP2000** (Ex. 1, 7, 10), **RISA-3D** (Probs. 1, 2, 3, 4), and **STAAD.Pro** closed-form frame/truss benchmarks ($\le 0.1\%$ tolerance).

## Phase 3: Intuitive Blazor WASM GUI, Spreadsheets & Interactive 2D/3D Viewport
- Build guided 10-step left workflow rail (Units -> Materials -> Sections -> Nodes/Grids -> Supports -> Members/Plates -> Loads/Combos -> Analyze -> Results -> Design) + 2D/3D mode toggle + Undo/Redo.
- Build virtualized **Spreadsheet Grid** components for *every* data type with Excel/CSV clipboard copy/paste, keyboard navigation, inline unit-aware validation, and UI tooltips.
- Integrate **Three.js** WebGL viewport via thin ES-module JS interop (main thread) reading `theEngineeringZone` CSS custom properties: orbit/pan/zoom, orthographic 2D lock, picking/drawing, extruded sections, scaled deflected shapes, N/V/M/T force diagrams, and reaction arrows.
- Implement client-side `.sfea.json` save/load and drag-and-drop file loading.

## Phase 4: Native File Format Compatibility (`.s2k`, `.r3d`/`.r2d`, `.std`) & Shape Libraries
- Embed compressed client-side JSON databases for **AISC v16.0** steel shapes, common CISC/EN steel shapes, NDS sawn/glulam lumber, and standard materials.
- Implement 100% client-side WASM parsers & exporters in `SaaSFEA.IO`:
  - **SAP2000** (`.s2k` / `$2k`) `TABLE:` block parser & exporter.
  - **RISA-3D / RISA-2D** (`.r3d` / `.r2d`) bracketed-section parser & exporter (including physical member auto-meshing).
  - **STAAD.Pro** (`.std`) free-format command interpreter & exporter (`UNIT` switching, `TO`/`BY`/`REPEAT` generators, `TABLE ST` lookups).
- Build Import Diagnostics Modal reporting mapped entities, unit conversions, and line-level warnings.
- Verify with automated round-trip and golden-file tests in `SaaSFEA.IO.Tests`.

## Phase 5: Plates/Shells, Nonlinearity, Dynamics & Web Worker Offloading
- Implement 3-node (DKT) and 4-node (DKQ / Mindlin-Reissner) Plate/Shell elements with membrane + bending + drilling stiffness, area pressure loads, and slab/wall auto-meshing.
- Implement iterative nonlinear solver: Second-order **P-Delta** ($K_E + K_G$), **Tension-Only / Compression-Only** members and soil springs, and **Rigid Diaphragms**.
- Implement **Modal Eigenvalue** (Subspace Iteration / Lanczos), **Response Spectrum** (CQC/SRSS), and **Linear Buckling** eigenvalue solvers.
- Offload heavy matrix solves to a dedicated Web Worker (typed arrays + progress/cancellation) while keeping Blazor + Three.js responsive on the main thread.
- Verify against **NAFEMS LE1 & FV12**, **MacNeal-Harder (1985)**, **SAP2000 Ex. 2, 13–17**, and **RISA-3D Probs. 8, 9, 12**.

## Phase 6: Structural Design Codes, Calculation Reports & `/tools/` Widgets
- Implement **ANSI/AISC 360-22 (LRFD & ASD)** steel design (Ch. D–H) verified against AISC v16.0 Design Examples PDF.
- Implement **ACI 318-19** reinforced concrete beam/column checks, **AWC NDS** wood design checks, and **AISI S100** cold-formed steel checks.
- Add interactive DCR / Unity Check 3D viewport coloring, governing load case tables, and printable/PDF calculation reports (with blank `Author / Checked By: _______________` blocks).
- Extract standalone `/tools/` widgets (2D Beam Calculator, Section Property Lookup, 2D Truss Solver) for `theEngineeringZone`.

## Phase 7: Unified Ecosystem Theme, Production Deploy & Advanced ACI 318-19 Concrete (`beta`)
- Resolve `[BUG-001]` sidebar navigation reactivity across `SpreadsheetDockPanel` and zero-parameter spreadsheets (`master`).
- Unify theme palette, typography (`Inter`, `Plus Jakarta Sans`, `JetBrains Mono`), ambient grid/glow, shared `tez_theme` Dark/Light toggle, and reactive Three.js viewport colors with `TheAlvisZone`, `theEngineeringZone`, and `SaaSBridge` (`master`).
- Publish production `/fea/` to `rp5` and `vps` via `alvis-stack` (`master` -> `deploy`).
- Expand ACI 318-19 Concrete Design (`beta` -> `deploy-beta`): Auto-rebar sizing & code limits (§9.6.1.2, §24.3.2), Biaxial column $P-M_x-M_y$ + slenderness magnification (§6.6.4), Torsion + shear interaction (§22.7), Cracked deflection $I_e$/$\lambda_\Delta$ (§24.2), Two-way slab Wood-Armer flexure & punching shear (§22.6), and interactive SVG P-M & RC Section Detailer UI.

---

## Authoritative Benchmark & Verification PDF Catalog
1. **SAP2000 Software Verification Manual (CSI)** — Ex. 1, 2 (Bathe & Wilson), 7, 10, 13, 14, 15, 16 (Scordelis-Lo), 17 (Hemispherical Shell), P-Delta, patch tests.
2. **RISA-3D / RISA-2D Verification Problems** — Probs. 1–5, 8–10, 12, 14–19.
3. **STAAD.Pro Verification Examples (Bentley)** — Frame/truss statics, plates, modal, P-Delta, code checks.
4. **NAFEMS Standard Benchmarks** — LE1 (Elliptic Membrane, $\sigma_{yy}=92.7\text{ MPa}$), FV12 (Free Thin Square Plate).
5. **MacNeal & Harder (1985)** — Straight/curved/twisted beam, rectangular plate, Scordelis-Lo roof, Raasch hook, distorted-mesh patch tests.
6. **AISC v16.0 Design Examples (ANSI/AISC 360-22)** — Official free PDF (`aisc.org/designexamples`) + v16.0 Shapes Database.
7. **ACI 318-19 / SP-17 Design Handbook** & **AWC Structural Wood Design Examples (NDS)**.
