-- P01: PostgreSQL role provisioning.
-- Execute as a trusted database administrator.
-- Run against the intended, dedicated application database.
-- Passwords must be configured separately through secure provisioning.

BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_roles
        WHERE rolname = 'capitalprojects_migrator'
    ) THEN
        CREATE ROLE capitalprojects_migrator LOGIN;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_roles
        WHERE rolname = 'capitalprojects_app'
    ) THEN
        CREATE ROLE capitalprojects_app LOGIN;
    END IF;
END
$$;

ALTER ROLE capitalprojects_migrator
    LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE
    NOREPLICATION NOBYPASSRLS NOINHERIT;

ALTER ROLE capitalprojects_app
    LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE
    NOREPLICATION NOBYPASSRLS NOINHERIT;

-- Reject unexpected role memberships.

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM pg_auth_members membership
        JOIN pg_roles member_role
            ON member_role.oid = membership.member
        WHERE member_role.rolname IN (
            'capitalprojects_migrator',
            'capitalprojects_app'
        )
    ) THEN
        RAISE EXCEPTION
            'Unexpected application or migration role membership';
    END IF;
END
$$;

-- Restrict access to the current application database.

DO $$
BEGIN
    EXECUTE format(
        'REVOKE ALL ON DATABASE %I FROM PUBLIC',
        current_database()
    );

    EXECUTE format(
        'REVOKE ALL ON DATABASE %I FROM capitalprojects_app, capitalprojects_migrator',
        current_database()
    );

    EXECUTE format(
        'GRANT CONNECT ON DATABASE %I TO capitalprojects_migrator, capitalprojects_app',
        current_database()
    );
END
$$;

-- Establish separate schema permissions.

REVOKE ALL ON SCHEMA public FROM PUBLIC;

REVOKE ALL ON SCHEMA public
FROM capitalprojects_migrator, capitalprojects_app;

GRANT USAGE, CREATE ON SCHEMA public
TO capitalprojects_migrator;

GRANT USAGE ON SCHEMA public
TO capitalprojects_app;

-- Prevent implicit runtime access to future tables.

ALTER DEFAULT PRIVILEGES
FOR ROLE capitalprojects_migrator
REVOKE ALL ON TABLES FROM PUBLIC;

ALTER DEFAULT PRIVILEGES
FOR ROLE capitalprojects_migrator
REVOKE ALL ON TABLES FROM capitalprojects_app;

ALTER DEFAULT PRIVILEGES
FOR ROLE capitalprojects_migrator
IN SCHEMA public
REVOKE ALL ON TABLES FROM PUBLIC;

ALTER DEFAULT PRIVILEGES
FOR ROLE capitalprojects_migrator
IN SCHEMA public
REVOKE ALL ON TABLES FROM capitalprojects_app;

COMMIT;