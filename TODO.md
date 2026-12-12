# TODO: SaaSFEA

## Priority 1: Solution Scaffolding, Theme Integration & Unit-Safe Foundation (Phase 1)
- [x] Initialize `SaaSFEA` repository and living-documentation structure (`AGENTS.md`, `TODO.md`, `UserDecisions.md`, `BUGS.md`, `REQUIREMENTS.md`, `ROADMAP.md`, `run_overnight_tasks.txt`).
- [x] Configure `nginx.conf` and `wwwroot/index.html` dynamic `<base href>` (`/fea/` and `/beta/fea/`).
- [x] Create `Directory.Build.props` (`net10.0`, `Nullable=enable`, `TreatWarningsAsErrors=true`, XML docs) and `SaaSFEA.sln` with `src/SaaSFEA.Core`, `src/SaaSFEA.IO`, `src/SaaSFEA.Web`, `tests/SaaSFEA.Core.Tests`, and `tests/SaaSFEA.IO.Tests`.
- [x] Wire shared theme CSS tokens from `theEngineeringZone` in `src/SaaSFEA.Web/wwwroot/index.html` (no duplicate theme CSS; minimal localhost fallback variables).
- [x] Implement strongly-typed SI internal storage and `UnitSystem` converter (`kip-ft`, `kip-in`, `kN-m`, `N-mm`, `lb-ft`) with non-negative geometry guards and xUnit coverage.

## Priority 2: Core 1D/2D/3D Frame & Truss Solver + Benchmarks (Phase 2)
- [x] Implement canonical `StructuralModel` IR (Nodes, Materials, Sections, Frame/Truss Members, Releases, Offsets, Supports/Springs, Load Cases, ASCE 7 Load Combinations).
- [x] Implement pure-C# CSR sparse matrix structure, Reverse Cuthill-McKee (RCM) bandwidth reordering, and sparse $LDL^T$/Cholesky direct solver with singularity detection (`ArrayPool<T>`/`Span<T>` memory optimization for Blazor WASM per Q-004).
- [x] Implement 2D/3D Truss and 2D/3D Frame (Euler-Bernoulli & Timoshenko) stiffness matrices, local-to-global 3D transformation (roll angle & K-node), end-release static condensation, rigid offsets, and fixed-end forces (point, uniform, trapezoidal, thermal, self-weight).
- [x] Implement internal force/moment/deflection station recovery along members (N, Vy, Vz, T, My, Mz, u, v, w) and support reaction recovery.
- [x] Add automated xUnit benchmark suite verifying SAP2000 (Ex. 1, 7, 10), RISA-3D (Probs. 1, 2, 3, 4), and STAAD.Pro frame/truss problems within <= 0.1% tolerance.

## Priority 3: Intuitive Blazor WASM GUI, Spreadsheets & 2D/3D Viewport (Phase 3)
- [x] Build 10-step guided left-rail shell, top action toolbar (New/Open/Save/Import/Export/Undo/Redo/Units/2D-3D/Solve), and status bar using `theEngineeringZone` theme tokens.
- [x] Build reusable virtualized Spreadsheet Grid component for all data types (Nodes, Materials, Sections, Supports, Members, Releases, Loads, Combos, Results) with Excel clipboard copy/paste, keyboard navigation, inline validation, and tooltips.
- [x] Build Three.js ES-module JS interop viewport on main thread with minimal Blazor WASM marshaling overhead and typed-array transfers (per Q-003): orbit/pan/zoom, 2D orthographic lock, node/member picking & drawing, extruded section preview, deformed shape scaling, N/V/M/T force diagrams, and reaction arrows.
- [x] Implement client-side `.sfea.json` save/load and drag-and-drop file loading in Blazor WASM.

## Priority 4: Native File Format Compatibility & Shape Libraries (Phase 4)
- [x] Embed compressed client-side JSON shape & material catalogs (AISC v16.0 steel, common CISC/EN steel, NDS lumber, standard materials).
- [x] Implement SAP2000 (`.s2k` / `$2k`) bidirectional parser & exporter in `SaaSFEA.IO` with round-trip tests.
- [x] Implement RISA-3D / RISA-2D (`.r3d` / `.r2d`) bidirectional parser & exporter (including physical member auto-meshing) with round-trip tests.
- [x] Implement STAAD.Pro (`.std`) bidirectional parser & exporter (`UNIT` switching, `TO`/`BY`/`REPEAT` generators, `TABLE ST` lookups) with round-trip tests.
- [x] Wire client-side Import/Export UI workflow and Import Diagnostics Modal with line-level warning reporting.

## Priority 5: Plates/Shells, Nonlinearity, Dynamics & Web Worker (Phase 5)
- [x] Implement 3-node (DKT) and 4-node (DKQ / Mindlin-Reissner) Plate/Shell elements with area pressure loading, stress recovery, and slab/wall auto-meshing.
- [x] Implement iterative P-Delta ($K_E + K_G$), Tension-Only / Compression-Only members and soil springs, and Rigid Diaphragms.
- [x] Implement Modal Eigenvalue (Lanczos/Subspace), Response Spectrum (CQC/SRSS), and Linear Buckling solvers.
- [x] Offload heavy solver runs to a dedicated Web Worker with typed-array transfer, live progress, and cancellation. *(Added dedicated ES Module `.NET 10` Web Worker bridge with IEEE-754 binary codec, live progress streaming, termination cancellation, UI spreadsheets for Plate/Shells, Rigid Diaphragms, Area Loads, P-Delta/Modal/Buckling options, Convergence Logs, Shell Stresses, and Three.js overlays for stress/moment contours & 60fps animated mode shapes.)*
- [x] Verify against NAFEMS LE1 & FV12, MacNeal-Harder (1985), SAP2000 Ex. 2 & 13–17, and RISA-3D Probs. 8, 9, 12. *(Plate/shell static benchmarks verified: NAFEMS LE1, MacNeal-Harder patch & plate tests, SAP2000 Ex. 14 & 16, RISA-3D Prob. 8; nonlinear benchmarks verified: SAP2000 P-Delta portal frame, RISA-3D Prob. 12 P-Delta, tension-only X-bracing; modal/dynamic & buckling benchmarks verified: SAP2000 Ex. 2 Bathe & Wilson 9-story 10-bay frame, SAP2000 Ex. 15 cantilever plate, RISA-3D Prob. 9 coupled 3D modal/RSA, NAFEMS FV12 free thin square plate, and Euler column buckling.)*

## Priority 6: Structural Design Codes, Calc Reports & `/tools/` Widgets (Phase 6)
- [x] Implement ANSI/AISC 360-22 (LRFD & ASD) steel design checks (Ch. B, D–H) with structured step-by-step calculation traces, verified against published AISC v16.0 Design Examples and RISA-3D Prob 5 within <= 0.5% tolerance.
- [x] Implement ACI 318-19 concrete (beam flexure/shear & column P-M interaction), AWC NDS wood (CD, CM, Ct, CL, CF, CP, Cr & combined bending/axial), and AISI S100 cold-formed steel basic strength checks with structured calculation traces, verified against RISA-3D Prob 10 & Prob 14, ACI SP-17, and AWC NDS worked examples.
- [x] Add 3D DCR/Unity Check coloring, governing load case tables, and printable/PDF calc reports with blank Author/Checker blocks.
- [x] Extract standalone `/tools/` mini-calculators (2D Beam, Section Lookup, 2D Truss) for `theEngineeringZone`.
- [x] Add GitHub Actions CI/CD workflow (`.github/workflows/ci-cd.yml`) for self-hosted build/test, Docker Hub push, `deploy`/`deploy-beta` branch generation, `rp5`/`theengineeringzone.com/beta/fea/` sync per `alvis-stack`, and failure rollback reporting.

## Priority 7: Bug Fixes, Unified Theme, Production Deploy & Advanced ACI 318-19 Concrete (Overnight Queue)

### Master Branch (Bug Fix, Theme Unification & Production Deploy)
- [ ] **[BUG-001]** Fix sidebar navigation (`WorkflowRail.razor`) not immediately updating `SpreadsheetDockPanel.razor` and zero-parameter spreadsheets (`State.StateChanged` subscription + `IDisposable` + dock auto-expand + regression tests). *(Task 1)*
- [ ] Apply unified color scheme, fonts (`Inter`, `Plus Jakarta Sans`, `JetBrains Mono`), `#0b0f19` deep navy / `#3b82f6` blue / `#06b6d4` cyan + `TheAlvisZone` brand gradient, `.grid-pattern`/`.glow-overlay`, shared `tez_theme` Dark/Light toggle, `[BETA]` badge, and reactive Three.js viewport theme observer from `TheAlvisZone`, `theEngineeringZone`, and `SaaSBridge`. *(Task 2)*
- [ ] Publish `master` to `rp5` and `vps` via `alvis-stack-deploy` (`deploy` branch, `alvis-stack` compose/Caddyfile/scripts, `./update-stack.sh`, `docker restart caddy`, HTTP 200 verification). *(Task 3)*

### Beta Branch (Phase 7: Advanced ACI 318-19 Reinforced Concrete Design & Detailing)
- [ ] Implement ACI 318-19 Auto-Rebar Sizing (`Aci318RebarCatalog`, `Aci318BeamDesignSizer`: ASTM `#3`–`#18`, $A_{s,\text{req}}$, §9.6.1.2 $A_{s,\min}$, §24.3.2 crack control, §25.2.1 clear spacing) + ACI SP-17 benchmarks. *(Task 4)*
- [ ] Implement ACI 318-19 Biaxial Column $P-M_x-M_y$ (Bresler Load Contour / Reciprocal Load), §6.6.4 slenderness magnification ($\delta_{ns}, P_c, M_{2,\min}$), and $(\phi P_n, \phi M_n)$ curve export + ACI SP-17 benchmarks. *(Task 5)*
- [ ] Implement ACI 318-19 Beam Torsion + Shear Interaction (§22.7: $T_{th}, T_{cr}, A_t/s, A_\ell$) and Serviceability Cracked Deflection (§24.2: $M_{cr}$, Bischoff $I_e$, $\lambda_\Delta$) + benchmarks. *(Task 6)*
- [ ] Implement ACI 318-19 Two-Way Slab Wood-Armer Flexure ($M_x^*, M_y^*$) and §22.6 Punching Shear ($b_0, v_c, \gamma_v$) integrated with Plate/Shell FEA results + benchmarks. *(Task 7)*
- [ ] Build Step 10 Concrete UI: interactive SVG Column P-M Interaction Diagram (`ConcretePmDiagram.razor`), SVG RC Section Detailer (`ConcreteSectionSvg.razor`), per-member rebar overrides, and print report extensions with blank `Checked By: _______________` blocks. *(Task 8)*
- [ ] Living docs audit, zero-PII verification, and 100% green build & benchmark gate on `beta`. *(Task 9)*
- [ ] Publish verified `beta` branch to `/beta/fea/` on `rp5` and `vps` (`deploy-beta` branch via `alvis-stack-deploy`). *(Task 10)*
