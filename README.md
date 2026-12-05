# Capital Projects Delivery & Controls

Version 0.1.0 · P01 — Scope project and controls masters · Developer validation; reviewer acceptance pending.

## Current implementation

The ASP.NET Core 10 application uses PostgreSQL and EF Core. P01 adds tenant, portfolio, project and package identities, separate business parties and actors, scoped grants, versioned project/package/party and WBS/CBS masters, historical mappings, revisions and durable audit records. Protected APIs support scoped reads and writes, revision downloads and controls exports. The browser remains the foundation status page; full business workspaces are not commissioned in P01.

The original P00 contracts are retained: `/health/live`, `/api/v1/platform` (including its historical `P00` / `foundation` metadata), static assets and the reserved unscoped `/api/v1/projects` route returning 404. P01 readiness is exposed at `/health/ready`. P01 business APIs are under `/api/v1/tenants/{tenantId}`. Approved baselines, measured progress and financial effects are outside this phase.

## Prerequisites and configuration

- .NET SDK 10.0.404 (see `global.json`), local EF tool 10.0.15, PostgreSQL 17.12 in the tested environment, Python 3, Bash and curl for validation. Docker Desktop/WSL 2 and the official Linux SDK were used because native Windows EF execution was blocked by Smart App Control; no operating-system security bypass was used.
- Supply `ConnectionStrings__CapitalProjects` externally at process start. Do not commit connection strings containing credentials. Use `capitalprojects_migrator` for migration and `capitalprojects_app` for runtime, never the database administrator. Use separate strong passwords and restricted PostgreSQL host rules. Do not expose the validation database or validation authentication on public interfaces.
- Normal JWT bearer configuration uses `Authentication__Authority` and `Authentication__Audience`. Role permissions and delegation are external configuration (`Authorization:RolePermissions` and `Authorization:GrantDelegation`). No production identity provider or customer role policy is commissioned. Validation identities and roles are synthetic; they are not production defaults.
- `scripts/start_p01_validation.sh` is restricted to the isolated test environment. It uses database `capitalprojects_verify` at host `capital-projects-p01-verify-db`, which must resolve to the intended isolated database (e.g. the final validation Docker network alias). It prompts for the runtime password and generates a temporary signing key. Keep it bound to loopback. Never publish its key, credentials or tokens. A fresh validation database is required for seeding.

## Build, migrate and validate

From the exact source root in the approved Linux SDK environment:

```sh
dotnet --version
dotnet tool restore
dotnet build CapitalProjects.slnx -c Release
```

Create a dedicated test database and run the following SQL scripts using `psql -v ON_ERROR_STOP=1 -f <script>` against that database. Configure passwords separately using secure provisioning; these scripts do not supply passwords.

1. `scripts/database/01_provision_roles.sql` as the trusted database administrator.
2. Supply the migrator connection string for `dotnet ef database update --project src/CapitalProjects.Web/CapitalProjects.Web.csproj --configuration Release --no-build`. Confirm `dotnet ef migrations list` with the same project/configuration, then clear the connection variable. Both `20261127082113_P01_InitialDomain` and `20261205042518_P01_PortfolioScope` must be applied.
3. `scripts/database/02_runtime_permissions.sql` and `03_verify_permissions.sql` as the migrator.
4. `scripts/database/04_test_runtime_enforcement.sql` as the runtime role against the disposable `capitalprojects_verify` database. The enforcement transaction rolls back. Confirm empty domain/audit data before seeding.
5. `scripts/database/05_seed_p01_validation.sql` as the runtime role, only against an empty dedicated validation database. It creates two synthetic tenants and their scoped fixtures.

Start the validation host inside the Linux SDK container:

```sh
bash scripts/start_p01_validation.sh
```

In a second shell in that same container, run the following in order. Preserve each log and stop on failure. The workflow suites create persistent synthetic fixtures; do not run against a live/customer database or blindly rerun after partial failure.

```sh
curl -fsS http://127.0.0.1:5080/health/live
curl -fsS http://127.0.0.1:5080/health/ready
bash scripts/test_p01_security.sh
python3 scripts/test_p01_workflows.py > /tmp/p01-workflow-results.txt 2>&1
cat /tmp/p01-workflow-results.txt
python3 scripts/test_p01_evidence.py /tmp/p01-workflow-results.txt
python3 scripts/test_p01_masters.py
python3 scripts/test_p01_portfolio.py
python3 scripts/smoke.py
```

The evidence test consumes the fixture identifiers from the successful workflow log. On Windows check out Bash scripts with LF line endings in the Linux environment if needed. `Ctrl+C` stops the validation host; its normal exit removes the ephemeral signing-key file. Retain sanitized evidence outside the repository.

To publish: `dotnet publish src/CapitalProjects.Web/CapitalProjects.Web.csproj -c Release --no-build -o artifacts/publish`. The published application still requires its external runtime database and authentication configuration. The Dockerfile builds the host, but the old P00 no-database `docker run` command alone no longer starts P01. No standalone P01 production image/runtime or live deployment is claimed.

## P01 developer validation record

Functional source tested: `7e0cb349d9fb9dfe16490555f683852cbfb5d697` (5 December 2026). The exact archived source was built in a separate Linux SDK container and tested against a clean PostgreSQL database. The earlier populated isolated validation database was migrated separately; complete before/after fingerprints for that upgrade were not captured.

| Check | Observed result |
|---|---|
| Release build / publish | PASS; build 0 warnings, 0 errors |
| Empty-store migrations | PASS, both applied |
| Restricted roles / append-only enforcement | PASS; enforcement rollback, empty before seed |
| Authenticated security | 39/39 PASS |
| Business workflow | 65/65 PASS |
| Evidence and exports | 28/28 PASS |
| Versioned master workflows | 29/29 PASS |
| Portfolio authorization | 54/54 PASS |
| Total final application assertions | 215/215 PASS |
| Foundation HTTP smoke | PASS |
| Database interruption/recovery | readiness 200 → 503 → 200; liveness 200 during interruption |
| Persistence after recovery | 8 grants, 37 revisions, 133 audit records retained; no duplicate denial/rejection correlation |
| Isolated logical backup/restore | PASS; original/restored domain fingerprints match, restored permission checks pass |

See the submitted `P01_FINAL_01` through `P01_FINAL_09` logs and final phase report for the individual commands, run IDs, database readbacks and correction history. Earlier failed runs remain part of the evidence. The portfolio HTTP 400/403 mismatch was not reproduced after rebuilding; root cause is unconfirmed. The final SDK/DB network uses restricted SCRAM authentication; transport encryption and production identity commissioning were not validated. The logical restore was into a separate database within the same isolated cluster, not a production disaster-recovery exercise. Full P01 acceptance and any customer-specific policy decisions belong to the designated reviewer. P02 is not authorized by these test results alone.

## Product handoff

The first proposed profile is an owner-side industrial capital programme. The second is a commercial building delivery profile. Sets 01–05 and the approved phase posts control later delivery. Preserve the exact tested source, actual evidence and sanitized Repomix. Do not advance to P02 before formal authorization.

## Historical P00 verification

| Check | Result |
|---|---|
| .NET SDK 10.0.404 Release build | PASS |
| Publish and boot of published artefact | PASS |
| HTTP smoke against published host | PASS |
| JavaScript syntax | PASS |
| Browser visual status review | PASS |
| Browser network failure handling | PASS |
| Browser retry and recovery | PASS |
| Docker image build | PASS |
| Docker container runtime | PASS |
| HTTP smoke against Docker container | PASS |
| Separate accessibility validation | NOT_RUN |
| External production deployment | NOT_RUN |

### Validation details

- Validation date: 26 November 2026.
- Exact technically tested commit: `7af55f82ea832bb4fc8049d21e3011bb34a9eaec`.
- Browser: Google Chrome 157.0.8103.79 (64-bit).
- Recorded browser viewport: 458 × 730 CSS pixels.
- Docker version: 29.9.3, using the WSL 2 backend.
- P00/F01 — Build and published host: PASS.
- P00/F02 — Visual status and retry: PASS.
- P00/F03 — Local container runtime: PASS.

### Validation limitations

Separate accessibility validation was not performed and remains NOT_RUN. No accessibility compliance claim is made.

Container validation was performed locally using Docker Desktop and WSL 2. No external production deployment was performed.

### Review status

P00 technical review is positive. Formal acceptance remains pending independent verification of the submitted evidence and Repomix by the maintainer.

P01 scoped advancement was authorized by the maintainer while formal P00 evidence acceptance remained pending.
