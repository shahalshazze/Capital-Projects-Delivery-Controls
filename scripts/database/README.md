# PostgreSQL Database Provisioning

## Purpose

Reproducible PostgreSQL provisioning for P01 of

Capital Projects Delivery & Controls.

This procedure separates migration and runtime database

privileges and protects audit and revision records

against runtime modification.

## Prerequisites

- PostgreSQL 17

- .NET 10 SDK

- EF Core CLI 10.0.15

- Dedicated application database

- Trusted database administrator

- Secure externalized database credentials

## Database Roles

### capitalprojects_migrator

Responsible for applying EF Core migrations, creating

application tables and managing table permissions.

### capitalprojects_app

Responsible for reading application data, inserting

and updating operational records, and appending

audit and revision records.

The runtime role must not:

- Create database tables.

- Delete or truncate operational tables.

- Update, delete or truncate audit records.

- Update, delete or truncate revision records.

- Access EF Core migration metadata.

- Apply database migrations.

## Provisioning Sequence

### 1. Provision database roles

Execute `01_provision_roles.sql` as a trusted database

administrator against the dedicated application database.

Use psql with `ON_ERROR_STOP=1`.

Configure strong, separate role passwords through

a secure administrative mechanism.

Never commit credentials to source control.

### 2. Apply EF Core migrations

Temporarily configure the migration-role connection

string through external configuration.

Configuration key:

`ConnectionStrings:CapitalProjects`

Environment variable:

`ConnectionStrings__CapitalProjects`

Restore the local EF Core tool:

```bash

dotnet tool restore

```

Build the application:

```bash

dotnet build src/CapitalProjects.Web/CapitalProjects.Web.csproj --configuration Release

```

Apply migrations:

```bash

dotnet ef database update --project src/CapitalProjects.Web/CapitalProjects.Web.csproj --configuration Release --no-build

```

Remove the temporary connection override after execution.

### 3. Provision runtime permissions

Execute `02_runtime_permissions.sql` as

`capitalprojects_migrator` with `ON_ERROR_STOP=1`.

The script applies an explicit runtime permission

allowlist to the migrated application tables.

### 4. Verify effective permissions

Execute `03_verify_permissions.sql` as a trusted

database administrator with `ON_ERROR_STOP=1`.

The script verifies:

- Restricted database role attributes.

- Absence of unexpected role memberships.

- Database connection permissions.

- Schema permission separation.

- Expected table ownership.

- Effective runtime table permissions.

- Absence of runtime privilege grant options.

- Append-only audit and revision permissions.

- Restricted migration history access.

Investigate any mismatch before application startup.

### 5. Test runtime permission enforcement

Execute `04_test_runtime_enforcement.sql` as

`capitalprojects_app` with `ON_ERROR_STOP=1`.

The test requires an isolated database named

`capitalprojects_verify`.

It verifies actual database operations:

- Operational record insertion, update and retrieval.

- Audit and revision insertion and retrieval.

- Denied audit update, deletion and truncation.

- Denied revision update, deletion and truncation.

- Denied migration history access.

- Denied tenant deletion.

- Preservation of original audit and revision content.

The script uses unique fixture identifiers and rolls

back its transaction after successful validation.

Unexpected errors stop script execution when

`ON_ERROR_STOP=1` is enabled.

### 6. Configure application runtime

Configure the application connection string using

`capitalprojects_app` credentials.

Use external configuration or an approved secret store.

Never use administrator or migration credentials

for normal application operation.

### 7. Validate application connectivity

Verify:

- Application startup.

- Healthy liveness endpoint.

- Healthy database readiness endpoint.

- Continued liveness during database unavailability.

- Unhealthy readiness during database unavailability.

- Readiness recovery after database restart.

Retain actual commands, results, errors, corrections

and retest evidence.

## Approved Containerized Execution Environment

Windows Code Integrity blocked the application assembly

during native EF Core execution.

The maintainer approved containerized execution under

P01 without changing the product architecture or scope.

Validated environment:

- Docker Engine: 29.9.3

- PostgreSQL: 17.12

- .NET SDK: 10.0.404

- .NET runtime: 10.0.15

- EF Core CLI: 10.0.15

- Operating system: Ubuntu 24.04, Linux x64

Official SDK image:

`mcr.microsoft.com/dotnet/sdk:10.0`

Validated image digest:

`sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d`

The validation database operates on an isolated

Docker network with SCRAM-SHA-256 authentication.

Windows security protections remain enabled.

Successful Linux execution does not establish

Windows-native execution compatibility.

## Validation Results

| Validation | Result |
|---|---|
| Clean-environment migration | PASS |
| Reproducible role provisioning | PASS |
| Runtime permission provisioning | PASS |
| Ownership and permission checks across 13 tables | PASS |
| Runtime authentication | PASS |
| Operational insert, update and read | PASS |
| Audit append-only enforcement | PASS |
| Revision append-only enforcement | PASS |
| Automated runtime enforcement script | PASS |
| Application startup and connectivity | PASS |
| Database failure detection and recovery | PASS |
| Windows-native EF Core execution | BLOCKED |
| Formal integrated P01/V01 validation | Pending |

## Defects and Corrections

### P01-ISSUE-005

Windows Code Integrity event ID 3077 prevented

the application assembly from loading.

The approved Linux container execution workaround

was successfully validated through migration,

permission enforcement, application connectivity

and database recovery tests.

Windows-native execution remains a known limitation.

### P01-ISSUE-006

An incomplete interactive SQL query buffer prevented

a manual test transaction from starting correctly.

One synthetic audit record was committed outside

the intended transaction.

The query buffer was cleared, the retained record

was verified, and permission tests were repeated

successfully.

The synthetic audit record remains intentionally

retained in the isolated validation database.

The automated SQL test reduces reliance on manual

interactive transaction execution.

## Security Notes

These scripts target a dedicated application database.

Role provisioning affects cluster-level PostgreSQL

roles and must be reviewed before use in shared

database environments.

Database authentication must be configured securely.

Role privileges alone do not secure authentication.

The runtime database role has table-level data access.

End-user tenant, project and package isolation must be

enforced through application authorization and queries.

Database permission verification is not a substitute

for formal P01/V01 application security validation.

The verification scripts cover the defined database,

schema, role and table permissions. They do not

constitute a comprehensive PostgreSQL security audit.

## Evidence References

Evidence retained separately in the P01 evidence directory:

- P01_DB_09_CodeIntegrity_Block.png

- P01_DB_10_Containerized_Migration_PASS.png

- P01_DB_11_Reproducible_Permissions_PASS.png

- P01_DB_13_Audit_Denials_Cleanup_FAIL.png

- P01_DB_14_Containerized_Audit_Denials_Retest_PASS.png

- P01_DB_15_Containerized_Revision_Denials_PASS.png

- P01_DB_16_Containerized_Connectivity_Recovery_PASS.png

- P01_DB_16_Connectivity_Recovery_Log.txt

- P01_DB_17_Automated_Runtime_Enforcement_PASS.png

## Current Status

- Phase: P01

- Execution method: AS WRITTEN

- Provisioning scripts: Implemented and validated

- Clean-environment database validation: PASS

- Containerized environmental workaround: Validated

- Formal integrated P01/V01 validation: Pending

- Maintainer phase acceptance: Pending
