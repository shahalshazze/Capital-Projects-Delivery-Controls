BEGIN;

DO $$
DECLARE
    test_tenant uuid := gen_random_uuid();
    test_actor uuid := gen_random_uuid();
    test_revision uuid := gen_random_uuid();
    test_audit uuid := gen_random_uuid();
BEGIN
    IF current_user <> 'capitalprojects_app' THEN
        RAISE EXCEPTION 'Tests must run as capitalprojects_app';
    END IF;

    IF current_database() <> 'capitalprojects_verify' THEN
        RAISE EXCEPTION 'Tests must run against the validation database';
    END IF;

    INSERT INTO "Tenants"
    ("Id", "Code", "Name", "IsActive", "CreatedAtUtc")
    VALUES
    (test_tenant, 'P01-' || test_tenant::text,
     'Permission Test Tenant', TRUE, NOW());

    UPDATE "Tenants"
    SET "Name" = 'Updated Test Tenant'
    WHERE "Id" = test_tenant;

    IF NOT EXISTS (
        SELECT 1 FROM "Tenants"
        WHERE "Id" = test_tenant
          AND "Name" = 'Updated Test Tenant'
    ) THEN
        RAISE EXCEPTION 'FAIL: Tenant update verification';
    END IF;

    RAISE NOTICE 'PASS: Runtime insert, update and read';

    INSERT INTO "Actors"
    ("Id", "TenantId", "IdentityIssuer", "ExternalSubjectId",
     "DisplayName", "IsActive", "Version", "CreatedAtUtc")
    VALUES
    (test_actor, test_tenant, 'P01-Test', test_actor::text,
     'Permission Test Actor', TRUE, 1, NOW());

    INSERT INTO "EntityRevisions"
    ("Id", "TenantId", "EntityId", "EntityType", "Version",
     "SnapshotJson", "ChangedByActorId", "ChangeReason", "RecordedAtUtc")
    VALUES
    (test_revision, test_tenant, test_tenant, 'Tenant', 1,
     '{"Name":"Updated Test Tenant"}'::jsonb,
     test_actor, 'P01 automated permission test', NOW());

    INSERT INTO "AuditRecords"
    ("Id", "TenantId", "ActorId", "Action", "ResourceType",
     "Outcome", "ReasonCode", "CorrelationId", "OccurredAtUtc")
    VALUES
    (test_audit, test_tenant, test_actor,
     'Permission.Test', 'Tenant', 'Success',
     'P01_TEST', test_audit::text, NOW());

    RAISE NOTICE 'PASS: Audit and revision insertion';

    BEGIN
        UPDATE "AuditRecords"
        SET "Outcome" = 'Modified'
        WHERE "Id" = test_audit;

        RAISE EXCEPTION 'FAIL: Audit update allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Audit update denied';
    END;

    BEGIN
        DELETE FROM "AuditRecords"
        WHERE "Id" = test_audit;

        RAISE EXCEPTION 'FAIL: Audit deletion allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Audit deletion denied';
    END;

    BEGIN
        TRUNCATE TABLE "AuditRecords";

        RAISE EXCEPTION 'FAIL: Audit truncate allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Audit truncate denied';
    END;

    BEGIN
        UPDATE "EntityRevisions"
        SET "ChangeReason" = 'Modified'
        WHERE "Id" = test_revision;

        RAISE EXCEPTION 'FAIL: Revision update allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Revision update denied';
    END;

    BEGIN
        DELETE FROM "EntityRevisions"
        WHERE "Id" = test_revision;

        RAISE EXCEPTION 'FAIL: Revision deletion allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Revision deletion denied';
    END;

    BEGIN
        TRUNCATE TABLE "EntityRevisions";

        RAISE EXCEPTION 'FAIL: Revision truncate allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Revision truncate denied';
    END;

    BEGIN
        PERFORM * FROM "__EFMigrationsHistory";

        RAISE EXCEPTION 'FAIL: Migration history access allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Migration history access denied';
    END;

    BEGIN
        DELETE FROM "Tenants"
        WHERE "Id" = test_tenant;

        RAISE EXCEPTION 'FAIL: Tenant deletion allowed';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'PASS: Tenant deletion denied';
    END;

    IF NOT EXISTS (
        SELECT 1 FROM "AuditRecords"
        WHERE "Id" = test_audit
          AND "Outcome" = 'Success'
    ) THEN
        RAISE EXCEPTION 'FAIL: Original audit not preserved';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM "EntityRevisions"
        WHERE "Id" = test_revision
          AND "Version" = 1
          AND "ChangeReason" = 'P01 automated permission test'
          AND "SnapshotJson" =
              '{"Name":"Updated Test Tenant"}'::jsonb
    ) THEN
        RAISE EXCEPTION 'FAIL: Original revision not preserved';
    END IF;

    RAISE NOTICE 'PASS: Original audit and revision preserved';
    RAISE NOTICE 'PASS: All runtime enforcement checks completed';
END $$;

ROLLBACK;