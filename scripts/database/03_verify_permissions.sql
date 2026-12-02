-- P01: Verify effective database permissions.
-- Execute as a trusted database administrator.
-- Raises an exception if an expected permission is incorrect.

DO $$
DECLARE
    table_name text;
    privilege_name text;
    expected boolean;
    actual boolean;
    table_oid oid;
    role_name text;
BEGIN
    FOREACH role_name IN ARRAY ARRAY[
        'capitalprojects_migrator',
        'capitalprojects_app'
    ]
    LOOP
        IF NOT EXISTS (
            SELECT 1
            FROM pg_roles
            WHERE rolname = role_name
              AND rolcanlogin
              AND NOT rolsuper
              AND NOT rolcreatedb
              AND NOT rolcreaterole
              AND NOT rolreplication
              AND NOT rolbypassrls
              AND NOT rolinherit
        ) THEN
            RAISE EXCEPTION
                'Unsafe or missing role: %', role_name;
        END IF;

        IF EXISTS (
            SELECT 1
            FROM pg_auth_members m
            JOIN pg_roles r ON r.oid = m.member
            WHERE r.rolname = role_name
        ) THEN
            RAISE EXCEPTION
                'Unexpected role membership: %', role_name;
        END IF;

        IF NOT has_database_privilege(
            role_name, current_database(), 'CONNECT'
        ) OR has_database_privilege(
            role_name, current_database(), 'CREATE'
        ) OR has_database_privilege(
            role_name, current_database(), 'TEMPORARY'
        ) THEN
            RAISE EXCEPTION
                'Incorrect database privileges: %', role_name;
        END IF;

        RAISE NOTICE 'PASS: role security - %', role_name;
    END LOOP;

    IF NOT has_schema_privilege(
        'capitalprojects_migrator', 'public', 'USAGE'
    ) OR NOT has_schema_privilege(
        'capitalprojects_migrator', 'public', 'CREATE'
    ) THEN
        RAISE EXCEPTION 'Incorrect migration schema permissions';
    END IF;

    IF NOT has_schema_privilege(
        'capitalprojects_app', 'public', 'USAGE'
    ) OR has_schema_privilege(
        'capitalprojects_app', 'public', 'CREATE'
    ) THEN
        RAISE EXCEPTION 'Incorrect runtime schema permissions';
    END IF;

    RAISE NOTICE 'PASS: schema permission separation';

    FOREACH table_name IN ARRAY ARRAY[
        'Tenants',
        'Portfolios',
        'Projects',
        'Packages',
        'BusinessParties',
        'Actors',
        'WbsNodes',
        'CbsNodes',
        'WbsCbsMappings',
        'AccessGrants',
        'EntityRevisions',
        'AuditRecords',
        '__EFMigrationsHistory'
    ]
    LOOP
        table_oid := to_regclass(
            format('public.%I', table_name)
        );

        IF table_oid IS NULL THEN
            RAISE EXCEPTION
                'Required table missing: %', table_name;
        END IF;

        IF NOT EXISTS (
            SELECT 1
            FROM pg_class c
            JOIN pg_roles r ON r.oid = c.relowner
            WHERE c.oid = table_oid
              AND r.rolname = 'capitalprojects_migrator'
        ) THEN
            RAISE EXCEPTION
                'Incorrect table ownership: %', table_name;
        END IF;

        FOREACH privilege_name IN ARRAY ARRAY[
            'SELECT',
            'INSERT',
            'UPDATE',
            'DELETE',
            'TRUNCATE',
            'REFERENCES',
            'TRIGGER',
            'MAINTAIN'
        ]
        LOOP
            expected := CASE
                WHEN table_name = '__EFMigrationsHistory'
                    THEN FALSE
                WHEN table_name IN (
                    'EntityRevisions', 'AuditRecords'
                )
                    THEN privilege_name IN ('SELECT', 'INSERT')
                ELSE privilege_name IN (
                    'SELECT', 'INSERT', 'UPDATE'
                )
            END;

            actual := has_table_privilege(
                'capitalprojects_app',
                table_oid,
                privilege_name
            );

            IF actual IS DISTINCT FROM expected THEN
                RAISE EXCEPTION
                    'Permission mismatch: table=%, privilege=%, expected=%, actual=%',
                    table_name,
                    privilege_name,
                    expected,
                    actual;
            END IF;

            IF has_table_privilege(
                'capitalprojects_app',
                table_oid,
                privilege_name || ' WITH GRANT OPTION'
            ) THEN
                RAISE EXCEPTION
                    'Unexpected grant option: %, %',
                    table_name,
                    privilege_name;
            END IF;
        END LOOP;

        RAISE NOTICE
            'PASS: ownership and runtime permissions - %',
            table_name;
    END LOOP;

    RAISE NOTICE
        'PASS: P01 database permission verification completed';
END
$$;