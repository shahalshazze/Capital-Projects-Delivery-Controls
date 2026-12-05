import argparse
import base64
import re
import uuid
import hashlib
import hmac
import json
import time
import urllib.request
import urllib.error
from pathlib import Path

BASE = "http://127.0.0.1:5080/api/v1"
KEY = base64.b64decode(
    Path("/tmp/p01-validation-auth/signing.key").read_text().strip()
)

TA = "10000000-0000-4000-8000-000000000001"
TB = "10000000-0000-4000-8000-000000000002"

PA = "30000000-0000-4000-8000-000000000001"
PB = "30000000-0000-4000-8000-000000000002"
PA2 = "30000000-0000-4000-8000-000000000003"

# Bind evidence checks to the actual successful workflow run, not a prior DB.
parser = argparse.ArgumentParser(description="P01 evidence checks against a workflow run")
parser.add_argument("workflow_log", type=Path, help="Complete output from test_p01_workflows.py")
args = parser.parse_args()
lines = args.workflow_log.read_text(encoding="utf-8-sig").splitlines()
fixtures = [line.split("=", 1)[1] for line in lines
            if line.startswith("EVIDENCE_FIXTURE=")]
if len(fixtures) != 1 or lines.count("PASS TOTAL=65") != 1 or any(
    line.startswith(("FAIL |", "STOPPED |", "PASS BEFORE STOP=")) for line in lines
):
    raise SystemExit("BLOCKED: expected one successful 65-assertion workflow log")
fixture = json.loads(fixtures[0])
RUN = fixture["run_id"]
if not re.fullmatch(r"[0-9a-f]{10}", RUN) or lines.count("RUN_ID=" + RUN) != 1:
    raise SystemExit("BLOCKED: workflow run identifier invalid or inconsistent")
OLD = str(uuid.UUID(fixture["old_mapping"]))
NEW = str(uuid.UUID(fixture["new_mapping"]))
EXTRA = str(uuid.UUID(fixture["extra_mapping"]))
FOREIGN_WBS = str(uuid.UUID(fixture["foreign_wbs"]))
FOREIGN_CBS = str(uuid.UUID(fixture["foreign_cbs"]))
if len({OLD, NEW, EXTRA}) != 3:
    raise SystemExit("BLOCKED: mapping identifiers must be distinct")

ACTOR = "60000000-0000-4000-8000-000000000003"

passed = 0


def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")


def token(subject):
    now = int(time.time())

    header = encode(json.dumps({
        "alg": "HS256",
        "typ": "JWT"
    }).encode())

    payload = encode(json.dumps({
        "iss": "P01-Validation",
        "aud": "P01-API",
        "sub": subject,
        "iat": now,
        "exp": now + 3600
    }).encode())

    message = header + b"." + payload

    signature = encode(
        hmac.new(KEY, message, hashlib.sha256).digest()
    )

    return (message + b"." + signature).decode()


def verify(label, condition):
    global passed

    if not condition:
        raise AssertionError("FAIL | " + label)

    passed += 1
    print("PASS | " + label, flush=True)


def get(label, subject, path, expected):
    request = urllib.request.Request(
        BASE + path,
        headers={
            "Authorization": "Bearer " + token(subject)
        }
    )

    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            status = response.status
            body = response.read()
            headers = response.headers

    except urllib.error.HTTPError as error:
        status = error.code
        body = error.read()
        headers = error.headers

    verify(
        f"{label} | HTTP {status}, expected {expected}",
        status == expected
    )

    if status == 200:
        return json.loads(body), headers

    return None, headers


def project(tenant, project_id):
    return f"/tenants/{tenant}/projects/{project_id}"


def revision(tenant, project_id, revision_id):
    return (
        project(tenant, project_id)
        + f"/evidence/revisions/{revision_id}/download"
    )


print("P01/V01 - EVIDENCE AND EXPORT VALIDATION")
print("Identity provider: SIMULATED JWT")
print(time.strftime("%Y-%m-%d %H:%M:%S UTC", time.gmtime()))
print("RUN_ID=" + RUN, flush=True)

history, _ = get(
    "Authorized revision history lookup",
    "controller-a", project(TA, PA) + "/history", 200
)
revisions = [item for item in history
             if item["entityId"] == OLD
             and item["tenantId"] == TA
             and item["projectId"] == PA
             and item["changeReason"] == "P01 workflow " + RUN]
verify("Exactly two persisted mapping revisions for this run",
       len(revisions) == 2 and {item["version"] for item in revisions} == {1, 2})
by_version = {item["version"]: item["id"] for item in revisions}
REV1, REV2 = by_version[1], by_version[2]
print("REVISION_IDS=" + json.dumps(by_version, sort_keys=True), flush=True)

for rev, version, active in [
    (REV1, 1, True),
    (REV2, 2, False)
]:
    data, headers = get(
        f"Authorized revision {version} download",
        "controller-a",
        revision(TA, PA, rev),
        200
    )

    verify(
        f"Revision {version} identity and scope",
        data["Id"] == rev
        and data["EntityId"] == OLD
        and data["TenantId"] == TA
        and data["ProjectId"] == PA
        and data["Version"] == version
    )

    snapshot = data["Snapshot"]

    verify(
        f"Revision {version} historical state",
        snapshot["IsActive"] == active
        and snapshot["SourceUnitReference"] == "OLD-" + RUN
        and snapshot["MeasurementReference"] == "REF-" + RUN
    )

    verify(
        f"Revision {version} actor preserved",
        data["ChangedByActorId"] == ACTOR
    )

    verify(
        f"Revision {version} attachment header",
        f"revision-{rev}.json" in
        headers.get("Content-Disposition", "")
    )

    verify(
        f"Revision {version} cache protection",
        "no-store" in headers.get("Cache-Control", "")
    )

get(
    "Foreign tenant evidence rejected",
    "admin-b",
    revision(TA, PA, REV1),
    403
)

get(
    "Contractor evidence rejected",
    "contractor-a",
    revision(TA, PA, REV1),
    403
)

get(
    "Revoked actor evidence rejected",
    "ungranted-a",
    revision(TA, PA, REV1),
    403
)

get(
    "Revision ID under wrong project rejected",
    "admin-a",
    revision(TA, PA2, REV1),
    404
)

get(
    "Revision ID under foreign tenant rejected",
    "admin-b",
    revision(TB, PB, REV1),
    404
)

report, headers = get(
    "Authorized controls export",
    "controller-a",
    project(TA, PA) + "/reports/controls/export",
    200
)

verify(
    "Export tenant, project and generating actor",
    report["TenantId"] == TA
    and report["ProjectId"] == PA
    and report["GeneratedByActorId"] == ACTOR
)

mapping_ids = {item["Id"] for item in report["Mappings"]}

verify(
    "Export includes active mappings only",
    NEW in mapping_ids
    and EXTRA in mapping_ids
    and OLD not in mapping_ids
)

wbs_ids = {item["Id"] for item in report["Wbs"]}
cbs_ids = {item["Id"] for item in report["Cbs"]}

verify(
    "Foreign WBS and CBS excluded",
    FOREIGN_WBS not in wbs_ids
    and FOREIGN_CBS not in cbs_ids
)

verify(
    "Export mapping references remain within scope",
    all(
        item["WbsNodeId"] in wbs_ids
        and item["CbsNodeId"] in cbs_ids
        for item in report["Mappings"]
    )
)

verify(
    "Export attachment and cache headers",
    f"controls-{PA}.json" in
    headers.get("Content-Disposition", "")
    and "no-store" in headers.get("Cache-Control", "")
)

get(
    "Foreign project export rejected",
    "controller-a",
    project(TA, PA2) + "/reports/controls/export",
    403
)

get(
    "Revoked actor export rejected",
    "ungranted-a",
    project(TA, PA) + "/reports/controls/export",
    403
)

get(
    "Contractor export rejected",
    "contractor-a",
    project(TA, PA) + "/reports/controls/export",
    403
)

print("=" * 45)
print(f"PASS TOTAL={passed}")
print("ALL EVIDENCE AND EXPORT CHECKS PASSED")