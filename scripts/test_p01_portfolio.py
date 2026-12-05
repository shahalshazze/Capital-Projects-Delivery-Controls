#!/usr/bin/env python3
"""P01/V01 synthetic JWT portfolio boundary validation. Run only against the isolated test application."""
import base64
import hashlib
import hmac
import json
import time
import urllib.request
import urllib.error
import uuid
from pathlib import Path

BASE = 'http://127.0.0.1:5080/api/v1/tenants/'
KEY = base64.b64decode(Path('/tmp/p01-validation-auth/signing.key').read_text().strip())
TA = '10000000-0000-4000-8000-000000000001'
TB = '10000000-0000-4000-8000-000000000002'
PORT = '20000000-0000-4000-8000-000000000001'
FOREIGN = '20000000-0000-4000-8000-000000000002'
PA = '30000000-0000-4000-8000-000000000001'
PA2 = '30000000-0000-4000-8000-000000000003'
PB = '30000000-0000-4000-8000-000000000002'
KA = '40000000-0000-4000-8000-000000000001'
UA = '60000000-0000-4000-8000-000000000006'
CA = '60000000-0000-4000-8000-000000000004'
AA = '60000000-0000-4000-8000-000000000001'
ROLE = 'ValidationPortfolioReader'
RUN = uuid.uuid4().hex[:12]
REASON = 'P01 portfolio validation ' + RUN
G = TA + '/access-grants'
P = TA + '/projects/'
passed = 0

def enc(raw):
    return base64.urlsafe_b64encode(raw).rstrip(b'=').decode()

def token(subject):
    now = int(time.time())
    head = enc(b'{"alg":"HS256","typ":"JWT"}')
    body = enc(json.dumps(dict(iss='P01-Validation', aud='P01-API', sub=subject, iat=now, exp=now+3600)).encode())
    unsigned = head + '.' + body
    return unsigned + '.' + enc(hmac.new(KEY, unsigned.encode(), hashlib.sha256).digest())

A, U, C = (token(x) for x in ('admin-a', 'ungranted-a', 'contractor-a'))

def assert_check(label, ok, detail=''):
    global passed
    print(('PASS' if ok else 'FAIL') + ' | ' + label + ' | ' + str(detail), flush=True)
    if not ok:
        raise AssertionError(label)
    passed += 1

def check(label, status, auth, path, method='GET', data=None, code=None):
    req = urllib.request.Request(BASE+path, method=method,
        data=None if data is None else json.dumps(data).encode(),
        headers={'Authorization':'Bearer '+auth, 'Content-Type':'application/json'})
    try:
        with urllib.request.urlopen(req, timeout=40) as response:
            actual, raw = response.status, response.read()
    except urllib.error.HTTPError as response:
        actual, raw = response.code, response.read()
    try:
        body = json.loads(raw)
    except (ValueError, UnicodeError):
        body = None
    assert_check(label, actual == status and (code is None or isinstance(body, dict) and body.get('code') == code),
                 'HTTP '+str(actual)+((' '+str(body)) if actual != status or code else ''))
    return body

def grant(actor=UA, portfolio=PORT, role=ROLE, **changes):
    data = dict(actorId=actor, scopeType='Portfolio', portfolioId=portfolio,
                projectId=None, packageId=None, roleCode=role, validUntilUtc=None, changeReason=REASON)
    data.update(changes)
    return data

def create_project(portfolio, suffix):
    return check('Admin creates '+suffix+' project', 201, A, TA+'/projects', 'POST',
                 dict(portfolioId=portfolio, code='PV-'+RUN+'-'+suffix, name='Portfolio '+suffix, changeReason=REASON))['id']

print('P01/V01 portfolio | SIMULATED JWT | run='+RUN, flush=True)
try:
    check('No portfolio grant before test',403,U,TA+'/portfolios/'+PORT)
    check('No project access before test',403,U,P+PA)
    sibling = check('Admin creates sibling portfolio',201,A,TA+'/portfolios','POST',dict(code='PV-'+RUN,name='Sibling '+RUN,changeReason=REASON))['id']
    child = create_project(PORT,'inside')
    outside = create_project(sibling,'outside')
    hist = check('Admin reads child history',200,A,P+child+'/history')
    rev = next(x['id'] for x in hist if x['entityId']==child and x['version']==1)
    print('FIXTURE '+json.dumps(dict(run=RUN,portfolio=PORT,sibling=sibling,child=child,outside=outside,revision=rev)),flush=True)
    check('Mixed portfolio/project scope rejected',400,A,G,'POST',grant(projectId=PA),'INVALID_GRANT_INPUT')
    check('Foreign portfolio grant rejected',403,A,G,'POST',grant(portfolio=FOREIGN))
    check('Contractor cannot receive portfolio scope',403,A,G,'POST',grant(actor=CA))
    check('Unconfigured target role rejected',403,A,G,'POST',grant(role='ValidationAdmin'))
    check('Self grant rejected',403,A,G,'POST',grant(actor=AA))
    g = check('Admin creates portfolio grant',201,A,G,'POST',grant())
    gid = g['id']; print('GRANT '+gid,flush=True)
    assert_check('Portfolio and version in grant snapshot',g['portfolioId']==PORT and g['version']==1 and g['projectId'] is None and g['packageId'] is None)
    check('Duplicate portfolio grant rejected',409,A,G,'POST',grant(),'ACTIVE_GRANT_EXISTS')
    check('Granted portfolio detail',200,U,TA+'/portfolios/'+PORT)
    check('Sibling portfolio detail denied',403,U,TA+'/portfolios/'+sibling)
    check('Foreign tenant portfolio denied',403,U,TB+'/portfolios/'+FOREIGN)
    rows=check('Portfolio list filtered',200,U,TA+'/portfolios')
    assert_check('Only authorized portfolio returned',{x['id'] for x in rows}=={PORT})
    rows=check('Project list filtered',200,U,TA+'/projects')
    assert_check('All authorized descendants, no sibling projects',{PA,PA2,child}.issubset({x['id'] for x in rows}) and all(x['portfolioId']==PORT for x in rows))
    check('Existing descendant project allowed',200,U,P+PA)
    check('Second descendant project allowed',200,U,P+PA2)
    check('New descendant project allowed',200,U,P+child)
    check('Sibling project denied',403,U,P+outside)
    check('Foreign tenant project denied',403,U,TB+'/projects/'+PB)
    check('Descendant package allowed',200,U,P+PA+'/packages/'+KA)
    check('Descendant WBS read allowed',200,U,P+PA+'/controls/wbs')
    check('Sibling WBS read denied',403,U,P+outside+'/controls/wbs')
    check('Allowed export',200,U,P+child+'/reports/controls/export')
    check('Sibling export denied',403,U,P+outside+'/reports/controls/export')
    check('Allowed revision download',200,U,P+child+'/evidence/revisions/'+rev+'/download')
    check('Revision download from wrong project denied',403,U,P+outside+'/evidence/revisions/'+rev+'/download')
    rows=check('Scoped grant list',200,U,G+'?portfolioId='+PORT)
    assert_check('Grant list only exact portfolio scope',any(x['id']==gid for x in rows) and all(x['portfolioId']==PORT for x in rows))
    check('Tenant-wide grant list denied',403,U,G)
    check('Sibling grant list denied',403,U,G+'?portfolioId='+sibling)
    check('Read-only actor cannot delegate',403,U,G,'POST',grant(actor=CA))
    check('Read-only actor cannot update project',403,U,P+child,'PUT',dict(name='Unauthorized '+RUN,expectedVersion=1,changeReason=REASON))
    persisted=check('Readback after rejected update',200,A,P+child)
    assert_check('Rejected update left project unchanged',persisted['version']==1 and persisted['name']=='Portfolio inside')
    check('Stale revoke rejected',409,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=2,revocationReason=REASON),'STALE_GRANT_VERSION')
    check('Grant remains valid after stale revoke',200,U,P+child)
    revoked=check('Admin revokes portfolio grant',200,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=1,revocationReason=REASON))
    assert_check('Revocation snapshot retains scope and version',revoked['portfolioId']==PORT and revoked['version']==2 and revoked['revokedAtUtc'] is not None)
    check('Same token portfolio detail denied',403,U,TA+'/portfolios/'+PORT)
    check('Same token project denied',403,U,P+child)
    check('Same token package denied',403,U,P+PA+'/packages/'+KA)
    check('Same token export denied',403,U,P+child+'/reports/controls/export')
    check('Same token revision download denied',403,U,P+child+'/evidence/revisions/'+rev+'/download')
    check('Same token grant list denied',403,U,G+'?portfolioId='+PORT)
    rows=check('Revoked grant remains visible to authorized admin',200,A,G+'?portfolioId='+PORT)
    assert_check('Revoked grant history retained',any(x['id']==gid and x['version']==2 and x['revokedAtUtc'] for x in rows))
    check('Original contractor package permission unchanged',200,C,P+PA+'/packages/'+KA)
    print('RESULT: PASS | '+str(passed)+' assertions',flush=True)
except Exception as exc:
    print('RESULT: FAIL | '+str(passed)+' passed before failure | '+str(exc),flush=True)
    raise
