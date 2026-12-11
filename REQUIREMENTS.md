# REQUIREMENTS & TRACEABILITY MATRIX: SaaSFEA

| ID | Requirement | Target | Status |
| :--- | :--- | :--- | :--- |
| `FR-1.1` | In-browser Blazor WASM execution with `/fea/` and `/beta/fea/` subpath routing | `SaaSFEA.Web` | In Progress |
| `NFR-1.1` | Zero warnings under `dotnet build -p:TreatWarningsAsErrors=true` | Solution-wide | Planned |
| `NFR-1.2` | Hardened static Nginx container (`read_only: true`, `cap_drop: [ALL]`) | `nginx.conf` | In Progress |
