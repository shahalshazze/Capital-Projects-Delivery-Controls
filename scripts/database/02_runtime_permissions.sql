-- P01: Runtime table permission provisioning.
-- Execute as the migration role after applying EF Core migrations.
-- Intended only for the dedicated application database.

BEGIN;

DO $$
BEGIN
    IF current_user <> 'capitalprojects_migrator' THEN
        RAISE EXCEPTION
            'This script must run as capitalprojects_migrator';
    END IF;
END
$$;

-- Remove existing table privileges before applying
-- the explicit runtime permission allowlist.

REVOKE ALL PRIVILEGES
ON ALL TABLES IN SCHEMA public
FROM PUBLIC, capitalprojects_app;

REVOKE ALL PRIVILEGES
ON ALL SEQUENCES IN SCHEMA public
FROM PUBLIC, capitalprojects_app;

-- Operational tables: read, create and update.
-- Physical deletion and truncation are not permitted.

GRANT SELECT, INSERT, UPDATE ON TABLE
    public."Tenants",
    public."Portfolios",
    public."Projects",
    public."Packages",
    public."BusinessParties",
    public."Actors",
    public."WbsNodes",
    public."CbsNodes",
    public."WbsCbsMappings",
    public."AccessGrants"
TO capitalprojects_app;

-- Append-only historical records.

GRANT SELECT, INSERT ON TABLE
    public."EntityRevisions",
    public."AuditRecords"
TO capitalprojects_app;

-- Prevent runtime access to migration metadata.

REVOKE ALL PRIVILEGES
ON TABLE public."__EFMigrationsHistory"
FROM capitalprojects_app, PUBLIC;

COMMIT;