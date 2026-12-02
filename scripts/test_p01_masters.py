#!/usr/bin/env python3
"""P01 master validation; only synthetic fixtures in the isolated SDK host."""
import base64
import hashlib
import hmac
import json
import time
import uuid
from pathlib import Path
from urllib.request import Request, urlopen
from urllib.error import HTTPError
from concurrent.futures import ThreadPoolExecutor
from threading import Barrier

BASE = "http://127.0.0.1:5080/api/v1"
KEY = base64.b64decode(Path("/tmp/p01-validation-auth/signing.key").read_text().strip(), validate=True)
TA = "/tenants/10000000-0000-4000-8000-000000000001"
TB = "/tenants/10000000-0000-4000-8000-000000000002"
RUN = uuid.uuid4().hex[:12]
REASON = "P01 master validation " + RUN
passed = 0

def enc(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=")

def token(subject):
    now = int(time.time())
    header = enc(b'{"alg":"HS256","typ":"JWT"}')
    payload = enc(json.dumps(dict(iss="P01-Validation", aud="P01-API", sub=subject, iat=now, exp=now+600)).encode())
    msg = header + b"." + payload
    return (msg + b"." + enc(hmac.new(KEY, msg, hashlib.sha256).digest())).decode()

def request(subject, path, method="GET", data=None):
    req = Request(BASE+path, method=method, data=None if data is None else json.dumps(data).encode(), headers={"Authorization":"Bearer "+token(subject), "Content-Type":"application/json"})
    try:
        with urlopen(req, timeout=40) as response:
            status, body = response.status, response.read()
    except HTTPError as error:
        status, body = error.code, error.read()
    try:
        return status, json.loads(body)
    except (ValueError, UnicodeError):
        return status, None

def verify(label, condition, detail=""):
    global passed
    print(("PASS" if condition else "FAIL") + " | " + label + " | " + str(detail), flush=True)
    if not condition:
        raise RuntimeError("Stopped at failed check: " + label)
    passed += 1

def check(label, expected, subject, path, method="GET", data=None, code=None):
    status, body = request(subject, path, method, data)
    verify(label, status == expected and (code is None or isinstance(body, dict) and body.get("code")==code), f"HTTP {status}; expected {expected}; code={body.get('code') if isinstance(body,dict) else None}")
    return body

def create(label, path, data, subject="admin-a"):
    row = check(label, 201, subject, path, "POST", data)
    print("ENTITY", label, row["id"], flush=True)
    return row

def version_test(label, path, row, field, stale_code):
    updated = "Updated " + RUN
    payload = {field:updated, "expectedVersion":1, "changeReason":REASON}
    changed = check(label+" update", 200, "admin-a", path, "PUT", payload)
    verify(label+" update identity/version", changed["id"]==row["id"] and changed["version"]==2 and changed[field]==updated)
    denied = {field:"Rejected "+RUN, "expectedVersion":1, "changeReason":REASON}
    check(label+" stale rejection",409,"admin-a",path,"PUT",denied,stale_code)
    check(label+" unauthorized write",403,"contractor-a",path,"PUT",dict(denied, expectedVersion=2))
    final = check(label+" readback",200,"admin-a",path)
    verify(label+" preserved identity/code/version/name", final["id"]==row["id"] and final["code"]==row["code"] and final["version"]==2 and final[field]==updated)

print("P01 master workflow | SIMULATED JWT | RUN_ID="+RUN, flush=True)
print(time.strftime("%Y-%m-%d %H:%M:%S UTC",time.gmtime()),flush=True)
p = create("portfolio",TA+"/portfolios",dict(code="PORT-"+RUN,name="Portfolio "+RUN,changeReason=REASON))
check("portfolio readback",200,"admin-a",TA+"/portfolios/"+p["id"])
check("foreign portfolio denied",403,"admin-b",TA+"/portfolios/"+p["id"])
project_data = dict(portfolioId=p["id"],code="PRJ-"+RUN,name="Project "+RUN,changeReason=REASON)
project = create("project",TA+"/projects",project_data)
path = TA+"/projects/"+project["id"]
check("duplicate project",409,"admin-a",TA+"/projects","POST",project_data,"PROJECT_CODE_EXISTS")
version_test("project",path,project,"name","STALE_PROJECT_VERSION")
check("foreign tenant project denied",403,"admin-b",path)
package = create("package",path+"/packages",dict(code="PKG-"+RUN,name="Package "+RUN,changeReason=REASON))
version_test("package",path+"/packages/"+package["id"],package,"name","STALE_PACKAGE_VERSION")
party = create("party",TA+"/parties",dict(code="PTY-"+RUN,legalName="Party "+RUN,partyType="Contractor",changeReason=REASON))
version_test("party",TA+"/parties/"+party["id"],party,"legalName","STALE_PARTY_VERSION")
# Two independently issued requests. Verify response and durable API readback.
barrier = Barrier(2)
race_data = dict(project_data,code="RACE-"+RUN)
def race(_):
    barrier.wait(timeout=10)
    return request("admin-a",TA+"/projects","POST",race_data)
with ThreadPoolExecutor(max_workers=2) as pool:
    results = list(pool.map(race,range(2)))
verify("concurrent duplicate project requests", sorted(s for s,b in results)==[201,409], [(s,b.get("code") if isinstance(b,dict) else None) for s,b in results])
rows = check("project list after race",200,"admin-a",TA+"/projects")
matches = [r for r in rows if r["code"]==race_data["code"]]
verify("one accepted project after race",len(matches)==1 and matches[0]["version"]==1)
print("ENTITY race-project",matches[0]["id"],flush=True)
print("RUN_ID="+RUN,flush=True)
print("PASS TOTAL="+str(passed),flush=True)
