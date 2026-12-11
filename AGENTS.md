# AGENT PROTOCOL & OPERATIONAL DIRECTIVES: SaaSFEA

## 1. Operating Context & Agent Roles
- **Tier 1 (Workstation / Laptop):** Primary driver for architecture, core FEA solvers, and multi-arch Docker builds.
- **Tier 2 (Raspberry Pi 5 — `rp5`):** Headless background worker (`agy` CLI). No Docker builds or Native AOT builds on `rp5`; use `/tmp` or `/dev/shm` for temporary buffers.
- **Tier 3 (Cloud / Code-Only Agents):** Zero infrastructure access; operate strictly within `src/` and `tests/` and validate via `dotnet test`.

## 2. Strict Anonymity & Verification Rules
- **Author & Checker Blocks:** Must remain blank (`Checked By: _______________`). Zero personal names or PII in code, comments, or commits.
- **Green Test Gate:** Never finish a task with failing tests or alter benchmark assertions to match broken engine output.

## 3. The 4-Step Lifecycle Workflow (MANDATORY)
1. **Intake & Triage:** Check `UserDecisions.md` for answered `**User Decision:**` items, schedule them in `TODO.md`, and archive them. Log new defects/features in `BUGS.md` and non-blocking design forks as `[Q-xxx]` in `UserDecisions.md`.
2. **Implementation & In-Code Docs:** Implement with strict unit safety, non-negative geometry guards, XML doc comments, and UI tooltips.
3. **Verification:** Run `dotnet build -p:TreatWarningsAsErrors=true` and `dotnet test` (100% green).
4. **Session Wrap-Up Gate:** Update `UserDecisions.md`, `TODO.md`, `BUGS.md`, `REQUIREMENTS.md`, and `ROADMAP.md` before finishing.
