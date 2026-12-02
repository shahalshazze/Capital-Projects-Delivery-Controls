#!/usr/bin/env bash

set -euo pipefail
umask 077

BASE=http://127.0.0.1:5080/api/v1
KEY_FILE=/tmp/p01-validation-auth/signing.key

if [[ ! -f "$KEY_FILE" ]]; then
    echo "BLOCKED: Validation signing key unavailable."
    exit 1
fi

KEY_HEX=$(base64 -d "$KEY_FILE" | od -An -v -tx1 | tr -d ' \n')

TA=10000000-0000-4000-8000-000000000001
TB=10000000-0000-4000-8000-000000000002

PA=30000000-0000-4000-8000-000000000001
PB=30000000-0000-4000-8000-000000000002
PA2=30000000-0000-4000-8000-000000000003

KA=40000000-0000-4000-8000-000000000001
KA2=40000000-0000-4000-8000-000000000002
KB=40000000-0000-4000-8000-000000000003

PASS=0
FAIL=0

BODY=$(mktemp)
trap 'rm -f "$BODY"' EXIT

base64url() {
    openssl base64 -A | tr '+/' '-_' | tr -d '='
}

make_token() {
    local subject="$1"
    local issuer="${2:-P01-Validation}"
    local audience="${3:-P01-API}"
    local lifetime="${4:-3600}"
    local key="${5:-$KEY_HEX}"

    local now
    now=$(date +%s)

    local header
    header=$(printf '%s' '{"alg":"HS256","typ":"JWT"}' | base64url)

    local payload
    payload=$(printf \
        '{"iss":"%s","sub":"%s","aud":"%s","iat":%s,"exp":%s}' \
        "$issuer" "$subject" "$audience" "$now" "$((now+lifetime))" \
        | base64url)

    local signature
    signature=$(printf '%s' "$header.$payload" \
        | openssl dgst -sha256 -mac HMAC \
        -macopt "hexkey:$key" -binary \
        | base64url)

    printf '%s' "$header.$payload.$signature"
}

ADMIN_A=$(make_token admin-a)
ADMIN_B=$(make_token admin-b)
CONTROLLER=$(make_token controller-a)
CONTRACTOR_A=$(make_token contractor-a)
CONTRACTOR_B=$(make_token contractor-b)
UNGRANTED=$(make_token ungranted-a)
UNKNOWN=$(make_token unknown-actor)

EXPIRED=$(make_token admin-a P01-Validation P01-API -120)

WRONG_ISSUER=$(make_token admin-a WrongIssuer)

WRONG_AUDIENCE=$(make_token admin-a P01-Validation WrongAudience)

WRONG_SIGNATURE=$(make_token \
    admin-a P01-Validation P01-API 3600 \
    "$(printf '00%.0s' {1..32})")

check() {
    local label="$1"
    local expected="$2"
    local token="$3"
    local path="$4"
    local method="${5:-GET}"
    local data="${6:-}"

    local actual

    if [[ "$method" == "GET" ]]; then
        actual=$(curl -sS \
            --max-time 30 \
            -o "$BODY" \
            -w '%{http_code}' \
            -H "Authorization: Bearer $token" \
            "$BASE$path")
    else
        actual=$(curl -sS \
            --max-time 30 \
            -o "$BODY" \
            -w '%{http_code}' \
            -X "$method" \
            -H "Authorization: Bearer $token" \
            -H "Content-Type: application/json" \
            -d "$data" \
            "$BASE$path")
    fi

    if [[ "$actual" == "$expected" ]]; then
        echo "PASS | $label | HTTP $actual"
        PASS=$((PASS+1))
    else
        echo "FAIL | $label | Expected $expected, observed $actual"
        FAIL=$((FAIL+1))
    fi
}

check_content() {
    local label="$1"
    local value="$2"
    local expected="$3"
    local found=no

    if grep -Fq "$value" "$BODY"; then
        found=yes
    fi

    if [[ "$found" == "$expected" ]]; then
        echo "PASS | $label"
        PASS=$((PASS+1))
    else
        echo "FAIL | $label"
        FAIL=$((FAIL+1))
    fi
}

echo "========================================"
echo "P01/V01 - AUTHENTICATED SECURITY TESTS"
echo "Identity provider: SIMULATED JWT"
echo "Database: capitalprojects_verify"
date -u
echo "========================================"

echo
echo "SECTION 1 - TOKEN VALIDATION"

check "Expired token" 401 "$EXPIRED" \
    "/tenants/$TA/projects"

check "Wrong issuer" 401 "$WRONG_ISSUER" \
    "/tenants/$TA/projects"

check "Wrong audience" 401 "$WRONG_AUDIENCE" \
    "/tenants/$TA/projects"

check "Wrong signature" 401 "$WRONG_SIGNATURE" \
    "/tenants/$TA/projects"

check "Unknown actor" 403 "$UNKNOWN" \
    "/tenants/$TA/projects"

echo
echo "SECTION 2 - TENANT ISOLATION"

check "Admin A own project list" 200 "$ADMIN_A" \
    "/tenants/$TA/projects"

check_content "Project A1 visible" "$PA" yes
check_content "Project A2 visible" "$PA2" yes
check_content "Tenant B project absent" "$PB" no

check "Admin B own project list" 200 "$ADMIN_B" \
    "/tenants/$TB/projects"

check_content "Project B1 visible" "$PB" yes
check_content "Tenant A project absent" "$PA" no

check "Admin A foreign tenant" 403 "$ADMIN_A" \
    "/tenants/$TB/projects"

check "Admin B foreign tenant" 403 "$ADMIN_B" \
    "/tenants/$TA/projects"

check "Admin A foreign project ID" 403 "$ADMIN_A" \
    "/tenants/$TA/projects/$PB"

echo
echo "SECTION 3 - PROJECT SCOPE"

check "Controller authorized project" 200 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA"

check "Controller sibling project" 403 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA2"

check "Controller project list" 200 "$CONTROLLER" \
    "/tenants/$TA/projects"

check_content "Assigned project visible" "$PA" yes
check_content "Unassigned project absent" "$PA2" no

check "Controller foreign controls" 403 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA2/controls/wbs"

echo
echo "SECTION 4 - PACKAGE SCOPE"

check "Contractor A assigned package" 200 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/packages/$KA"

check_content "Assigned package returned" "$KA" yes

check "Contractor A sibling package" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/packages/$KA2"

check "Contractor A foreign tenant package" 403 "$CONTRACTOR_A" \
    "/tenants/$TB/projects/$PB/packages/$KB"

check "Contractor B assigned package" 200 "$CONTRACTOR_B" \
    "/tenants/$TB/projects/$PB/packages/$KB"

check "Contractor A tenant party directory" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/parties"

check "Contractor A project controls" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/controls/cbs"

check "Contractor A grant directory" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/access-grants"

echo
echo "SECTION 5 - UNGRANTED AND WRITE DENIAL"

check "Ungranted actor project detail" 403 "$UNGRANTED" \
    "/tenants/$TA/projects/$PA"

check "Contractor package modification denied" \
    403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/packages/$KA" PUT \
    '{"name":"Unauthorized Change","expectedVersion":1,"changeReason":"Negative security test"}'

check "Controller project modification denied" \
    403 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA" PUT \
    '{"name":"Unauthorized Change","expectedVersion":1,"changeReason":"Negative security test"}'

check "Foreign project modification denied" \
    403 "$ADMIN_A" \
    "/tenants/$TB/projects/$PB" PUT \
    '{"name":"Unauthorized Change","expectedVersion":1,"changeReason":"Cross-tenant security test"}'

echo
echo "SECTION 6 - REPORT AND EVIDENCE PATHS"

check "Controller authorized report" 200 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA/reports/controls/export"

check "Controller foreign project report" 403 "$CONTROLLER" \
    "/tenants/$TA/projects/$PA2/reports/controls/export"

check "Contractor report denied" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/reports/controls/export"

check "Foreign tenant audit denied" 403 "$ADMIN_A" \
    "/tenants/$TB/projects/$PB/audit"

check "Contractor history denied" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/history"

check "Contractor evidence download denied" 403 "$CONTRACTOR_A" \
    "/tenants/$TA/projects/$PA/evidence/revisions/33333333-3333-4333-8333-333333333333/download"

echo
echo "========================================"
echo "PASS: $PASS"
echo "FAIL: $FAIL"
echo "TOTAL: $((PASS+FAIL))"
echo "========================================"

if [[ "$FAIL" -ne 0 ]]; then
    exit 1
fi

echo "AUTHENTICATED SECURITY TESTS PASSED"