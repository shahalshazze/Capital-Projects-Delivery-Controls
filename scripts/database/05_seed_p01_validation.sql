\set ON_ERROR_STOP on

BEGIN;

DO $$
BEGIN
    IF current_database() <> 'capitalprojects_verify' THEN
        RAISE EXCEPTION
            'Fixtures restricted to validation database';
    END IF;

    IF current_user <> 'capitalprojects_app' THEN
        RAISE EXCEPTION
            'Fixtures must run as capitalprojects_app';
    END IF;

    IF EXISTS (SELECT 1 FROM "Tenants") THEN
        RAISE EXCEPTION
            'Validation tenants already exist';
    END IF;
END $$;

-- Two independent tenants with reused subordinate codes.

INSERT INTO "Tenants"
("Id", "Code", "Name", "IsActive", "CreatedAtUtc")
VALUES
('10000000-0000-4000-8000-000000000001',
 'P01-A', 'Validation Tenant A', TRUE, NOW()),
('10000000-0000-4000-8000-000000000002',
 'P01-B', 'Validation Tenant B', TRUE, NOW());

-- Portfolios.

INSERT INTO "Portfolios"
("Id", "TenantId", "Code", "Name",
 "IsActive", "CreatedAtUtc")
VALUES
('20000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 'PORT-001', 'Portfolio A', TRUE, NOW()),
('20000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000002',
 'PORT-001', 'Portfolio B', TRUE, NOW());

-- Projects with reused external project codes.

INSERT INTO "Projects"
("Id", "TenantId", "PortfolioId",
 "Code", "Name", "IsActive",
 "Version", "CreatedAtUtc")
VALUES
('30000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 '20000000-0000-4000-8000-000000000001',
 'PRJ-001', 'Project A1', TRUE, 1, NOW()),

('30000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000002',
 '20000000-0000-4000-8000-000000000002',
 'PRJ-001', 'Project B1', TRUE, 1, NOW()),

('30000000-0000-4000-8000-000000000003',
 '10000000-0000-4000-8000-000000000001',
 '20000000-0000-4000-8000-000000000001',
 'PRJ-002', 'Project A2', TRUE, 1, NOW());

-- Packages.

INSERT INTO "Packages"
("Id", "TenantId", "ProjectId",
 "Code", "Name", "IsActive",
 "Version", "CreatedAtUtc")
VALUES
('40000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 '30000000-0000-4000-8000-000000000001',
 'PKG-001', 'Package A1-01', TRUE, 1, NOW()),

('40000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000001',
 '30000000-0000-4000-8000-000000000001',
 'PKG-002', 'Package A1-02', TRUE, 1, NOW()),

('40000000-0000-4000-8000-000000000003',
 '10000000-0000-4000-8000-000000000002',
 '30000000-0000-4000-8000-000000000002',
 'PKG-001', 'Package B1-01', TRUE, 1, NOW()),

('40000000-0000-4000-8000-000000000004',
 '10000000-0000-4000-8000-000000000001',
 '30000000-0000-4000-8000-000000000003',
 'PKG-001', 'Package A2-01', TRUE, 1, NOW());

-- Contractor reference identities.

INSERT INTO "BusinessParties"
("Id", "TenantId", "Code", "LegalName",
 "PartyType", "IsActive", "Version", "CreatedAtUtc")
VALUES
('50000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 'CTR-001', 'Validation Contractor A',
 'Contractor', TRUE, 1, NOW()),

('50000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000002',
 'CTR-001', 'Validation Contractor B',
 'Contractor', TRUE, 1, NOW());

-- Controlled simulated identities.

INSERT INTO "Actors"
("Id", "TenantId", "BusinessPartyId",
 "IdentityIssuer", "ExternalSubjectId",
 "DisplayName", "IsActive", "Version", "CreatedAtUtc")
VALUES
('60000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 NULL, 'P01-Validation', 'admin-a',
 'Administrator A', TRUE, 1, NOW()),

('60000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000002',
 NULL, 'P01-Validation', 'admin-b',
 'Administrator B', TRUE, 1, NOW()),

('60000000-0000-4000-8000-000000000003',
 '10000000-0000-4000-8000-000000000001',
 NULL, 'P01-Validation', 'controller-a',
 'Controls Administrator A', TRUE, 1, NOW()),

('60000000-0000-4000-8000-000000000004',
 '10000000-0000-4000-8000-000000000001',
 '50000000-0000-4000-8000-000000000001',
 'P01-Validation', 'contractor-a',
 'Contractor Actor A', TRUE, 1, NOW()),

('60000000-0000-4000-8000-000000000005',
 '10000000-0000-4000-8000-000000000002',
 '50000000-0000-4000-8000-000000000002',
 'P01-Validation', 'contractor-b',
 'Contractor Actor B', TRUE, 1, NOW()),

('60000000-0000-4000-8000-000000000006',
 '10000000-0000-4000-8000-000000000001',
 NULL, 'P01-Validation', 'ungranted-a',
 'Ungranted Actor A', TRUE, 1, NOW());

-- Synthetic validation grants.
-- These role codes are not commissioned production policy.

INSERT INTO "AccessGrants"
("Id", "TenantId", "ActorId", "ProjectId",
 "PackageId", "ScopeType", "RoleCode",
 "ValidFromUtc", "GrantedByActorId",
 "GrantedAtUtc", "Version")
VALUES
('70000000-0000-4000-8000-000000000001',
 '10000000-0000-4000-8000-000000000001',
 '60000000-0000-4000-8000-000000000001',
 NULL, NULL, 'Tenant', 'ValidationAdmin',
 NOW(), '60000000-0000-4000-8000-000000000001',
 NOW(), 1),

('70000000-0000-4000-8000-000000000002',
 '10000000-0000-4000-8000-000000000002',
 '60000000-0000-4000-8000-000000000002',
 NULL, NULL, 'Tenant', 'ValidationAdmin',
 NOW(), '60000000-0000-4000-8000-000000000002',
 NOW(), 1),

('70000000-0000-4000-8000-000000000003',
 '10000000-0000-4000-8000-000000000001',
 '60000000-0000-4000-8000-000000000003',
 '30000000-0000-4000-8000-000000000001',
 NULL, 'Project', 'ValidationController',
 NOW(), '60000000-0000-4000-8000-000000000001',
 NOW(), 1),

('70000000-0000-4000-8000-000000000004',
 '10000000-0000-4000-8000-000000000001',
 '60000000-0000-4000-8000-000000000004',
 '30000000-0000-4000-8000-000000000001',
 '40000000-0000-4000-8000-000000000001',
 'Package', 'ValidationContractor',
 NOW(), '60000000-0000-4000-8000-000000000001',
 NOW(), 1),

('70000000-0000-4000-8000-000000000005',
 '10000000-0000-4000-8000-000000000002',
 '60000000-0000-4000-8000-000000000005',
 '30000000-0000-4000-8000-000000000002',
 '40000000-0000-4000-8000-000000000003',
 'Package', 'ValidationContractor',
 NOW(), '60000000-0000-4000-8000-000000000002',
 NOW(), 1);

COMMIT;

SELECT 'Tenants' AS entity, count(*) FROM "Tenants"
UNION ALL SELECT 'Portfolios', count(*) FROM "Portfolios"
UNION ALL SELECT 'Projects', count(*) FROM "Projects"
UNION ALL SELECT 'Packages', count(*) FROM "Packages"
UNION ALL SELECT 'BusinessParties', count(*) FROM "BusinessParties"
UNION ALL SELECT 'Actors', count(*) FROM "Actors"
UNION ALL SELECT 'AccessGrants', count(*) FROM "AccessGrants";