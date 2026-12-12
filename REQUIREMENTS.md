# REQUIREMENTS & TRACEABILITY MATRIX: SaaSFEA

| ID | Requirement | Target | Phase | Status |
| :--- | :--- | :--- | :--- | :--- |
| `FR-1.1` | In-browser Blazor WASM execution with `/fea/` and `/beta/fea/` subpath routing (100% client-side compute) | `SaaSFEA.Web` | Phase 1 | Implemented |
| `FR-1.2` | Consume shared `theEngineeringZone` CSS theme tokens with zero duplicate theme stylesheets | `SaaSFEA.Web` | Phase 1 | Implemented |
| `FR-1.3` | Strongly-typed SI internal engine with live unit system switching (`kip-ft`, `kip-in`, `kN-m`, `N-mm`, `lb-ft`) | `SaaSFEA.Core` | Phase 1 | Implemented |
| `FR-1.4` | Guided 10-step logical workflow rail with 2D/3D mode lock and undo/redo history | `SaaSFEA.Web` | Phase 3 | Implemented |
| `FR-1.5` | Spreadsheet-style input grid for every data type (including Plate/Shells, Rigid Diaphragms, Area Loads, P-Delta/Modal/Buckling options, Convergence Logs, Shell Stresses, and Modes) with Excel/CSV clipboard paste and inline validation | `SaaSFEA.Web` | Phase 3 & 5 | Implemented |
| `FR-1.6` | Interactive Three.js 2D/3D WebGL viewport (picking, drawing, extruded sections, deflected shapes, N/V/M/T diagrams, reactions, Plate/Shell meshes, Von Mises & moment contours, and 60fps animated mode shapes) | `SaaSFEA.Web` | Phase 3 & 5 | Implemented |
| `FR-2.1` | 2D/3D Truss and Euler-Bernoulli/Timoshenko Frame linear static solver with end releases, rigid offsets, thermal & distributed loads | `SaaSFEA.Core` | Phase 2 | Implemented |
| `FR-2.2` | Pure-C# CSR sparse matrix assembler, RCM bandwidth reordering, and sparse $LDL^T$/Cholesky direct solver | `SaaSFEA.Core` | Phase 2 | Implemented |
| `FR-2.3` | Automated xUnit verification suite matching SAP2000, RISA-3D, and STAAD.Pro closed-form frame/truss benchmarks ($\le 0.1\%$) | `SaaSFEA.Core.Tests` | Phase 2 | Implemented |
| `FR-2.4` | 3-node (DKT) and 4-node (DKQ/Mindlin-Reissner) Plate/Shell elements verified against NAFEMS LE1/FV12 & MacNeal-Harder | `SaaSFEA.Core` | Phase 5 | Implemented |
| `FR-2.5` | Second-order P-Delta, Tension/Compression-only members & springs, and Rigid Diaphragms | `SaaSFEA.Core` | Phase 5 | Implemented |
| `FR-2.6` | Modal eigenvalue (Lanczos/Subspace), Response Spectrum (CQC/SRSS), and Linear Buckling solvers | `SaaSFEA.Core` | Phase 5 | Implemented |
| `FR-3.1` | Client-side SAP2000 (`.s2k` / `$2k`) bidirectional parser & exporter with diagnostics | `SaaSFEA.IO` | Phase 4 | Implemented |
| `FR-3.2` | Client-side RISA-3D / RISA-2D (`.r3d` / `.r2d`) bidirectional parser & exporter with physical member meshing | `SaaSFEA.IO` | Phase 4 | Implemented |
| `FR-3.3` | Client-side STAAD.Pro (`.std`) bidirectional parser & exporter with `UNIT` switching and `REPEAT`/`TO` expansion | `SaaSFEA.IO` | Phase 4 | Implemented |
| `FR-3.4` | Embedded AISC v16.0, CISC/EN, and NDS shape & material databases plus native `.sfea.json` serialization | `SaaSFEA.IO` | Phase 4 | Implemented |
| `FR-4.1` | ANSI/AISC 360-22 (LRFD & ASD) steel design checks (Ch. B, D–H) with structured calculation traces verified against AISC v16.0 Design Examples & RISA-3D Prob 5 ($\le 0.5\%$) | `SaaSFEA.Core` | Phase 6 | Implemented |
| `FR-4.2` | ACI 318-19 concrete (beam flexure/shear & column P-M interaction), AWC NDS wood (CD, CM, Ct, CL, CF, CP, Cr & combined bending/axial), and AISI S100 cold-formed steel design checks with structured calculation traces | `SaaSFEA.Core` | Phase 6 | Implemented |
| `FR-4.3` | Printable/PDF engineering calculation reports with blank `Author / Checked By: _______________` blocks | `SaaSFEA.Web` | Phase 6 | Implemented |
| `FR-4.4` | Standalone `/tools/` widget extraction (2D Beam, Section Lookup, 2D Truss) | `SaaSFEA.Web` | Phase 6 | Implemented |
| `FR-4.5` | Advanced ACI 318-19 concrete design: auto-rebar sizing, biaxial $P-M_x-M_y$ & slenderness, torsion + shear, cracked deflection ($I_e, \lambda_\Delta$), Wood-Armer slab & punching shear, and interactive SVG P-M / rebar diagrams | `SaaSFEA.Core` & `SaaSFEA.Web` | Phase 7 | In Progress (Auto-Rebar Sizing, Biaxial Column $P-M_x-M_y$ / §6.6.4 Slenderness, Beam Torsion §22.7 / Cracked Deflection §24.2, and Two-Way Slab Wood-Armer / §22.6 Punching Shear Implemented on `beta`) |
| `FR-1.7` | Unified ecosystem theme (`TheAlvisZone`, `theEngineeringZone`, `SaaSBridge`) with `Inter`/`Plus Jakarta Sans`/`JetBrains Mono`, shared `tez_theme` Dark/Light toggle, and reactive Three.js palette | `SaaSFEA.Web` | Phase 7 | Implemented |
| `NFR-1.1` | Zero warnings under `dotnet build -p:TreatWarningsAsErrors=true` and 100% green `dotnet test` gate | Solution-wide | All | Active |
| `NFR-1.2` | Hardened static Nginx container (`read_only: true`, `cap_drop: [ALL]`) | `nginx.conf` | Phase 1 | Implemented |
| `NFR-1.3` | Dedicated Web Worker solver offloading (`BrowserSolverWorkerBridge` / `solverWorker.js` with binary typed-array transfer, live progress, and instant cancellation) to preserve 60fps main-thread WebGL rendering | `SaaSFEA.Web` | Phase 5 | Implemented |
| `NFR-1.4` | Zero personal names or PII in code, comments, commits, or calculation reports | Solution-wide | All | Active |
