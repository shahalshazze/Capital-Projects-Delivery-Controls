#!/usr/bin/env bash

set -euo pipefail
umask 077

export DOTNET_ENVIRONMENT=Validation
export ASPNETCORE_ENVIRONMENT=Validation

export Authentication__Validation__Enabled=true
export Authentication__Validation__Issuer=P01-Validation
export Authentication__Validation__Audience=P01-API

key_directory=/tmp/p01-validation-auth

mkdir "$key_directory"

trap 'rm -f "$key_directory/signing.key"; rmdir "$key_directory"' EXIT

head -c 32 /dev/urandom | base64 \
    > "$key_directory/signing.key"

export Authentication__Validation__SigningKey

Authentication__Validation__SigningKey=$(cat \
    "$key_directory/signing.key")

read -r -s -p "Enter validation APP password: " DB_PASSWORD
echo

export ConnectionStrings__CapitalProjects="Host=capital-projects-p01-verify-db;Port=5432;Database=capitalprojects_verify;Username=capitalprojects_app;Password=\"${DB_PASSWORD//\"/\"\"}\""

unset DB_PASSWORD

# Synthetic administrator permissions.

admin_permissions=(
    portfolio.read
    portfolio.manage
    project.read
    project.manage
    package.read
    package.manage
    controls.read
    controls.manage
    party.read
    party.manage
    access.read
    access.manage
    audit.read
    history.read
    evidence.download
    report.export
)

for i in "${!admin_permissions[@]}"; do
    export "Authorization__RolePermissions__ValidationAdmin__${i}=${admin_permissions[$i]}"
done

# Project-scoped controls administrator.

controller_permissions=(
    project.read
    package.read
    controls.read
    controls.manage
    history.read
    evidence.download
    report.export
)

for i in "${!controller_permissions[@]}"; do
    export "Authorization__RolePermissions__ValidationController__${i}=${controller_permissions[$i]}"
done

# Package-scoped contractor.

export Authorization__RolePermissions__ValidationContractor__0=package.read

# Synthetic internal portfolio reader, not a commissioned role or policy.
portfolio_permissions=(portfolio.read project.read package.read controls.read history.read evidence.download report.export access.read)
for i in "${!portfolio_permissions[@]}"; do
    export "Authorization__RolePermissions__ValidationPortfolioReader__${i}=${portfolio_permissions[$i]}"
done
export Authorization__GrantDelegation__ValidationAdmin__Portfolio__Internal__0=ValidationPortfolioReader

# Explicit simulated delegation rules.

export Authorization__GrantDelegation__ValidationAdmin__Project__Internal__0=ValidationController

export Authorization__GrantDelegation__ValidationAdmin__Package__External__0=ValidationContractor

echo "P01 validation environment configured."
echo "Synthetic JWT signing key generated."
echo "Starting application against isolated validation database."

dotnet run \
    --project src/CapitalProjects.Web/CapitalProjects.Web.csproj \
    --configuration Release \
    --no-build \
    --no-launch-profile \
    --urls http://127.0.0.1:5080