#!/usr/bin/env python3
import base64, hashlib, hmac, json, time, urllib.request, urllib.error, uuid
from concurrent.futures import ThreadPoolExecutor
from threading import Barrier
from pathlib import Path

BASE='http://127.0.0.1:5080/api/v1'
KEY=base64.b64decode(Path('/tmp/p01-validation-auth/signing.key').read_text().strip())
def enc(x): return base64.urlsafe_b64encode(x).rstrip(b'=').decode()
def token(sub):
    now=int(time.time()); h=enc(b'{"alg":"HS256","typ":"JWT"}')
    p=enc(json.dumps(dict(iss='P01-Validation',aud='P01-API',sub=sub,iat=now,exp=now+3600)).encode())
    s=f'{h}.{p}'; return s+'.'+enc(hmac.new(KEY,s.encode(),hashlib.sha256).digest())
A=token('admin-a'); B=token('admin-b'); C=token('controller-a'); K=token('contractor-a'); U=token('ungranted-a')
TA='10000000-0000-4000-8000-000000000001'; TB='10000000-0000-4000-8000-000000000002'
PA='30000000-0000-4000-8000-000000000001'; PB='30000000-0000-4000-8000-000000000002'
KA='40000000-0000-4000-8000-000000000001'; K2='40000000-0000-4000-8000-000000000002'
UA='60000000-0000-4000-8000-000000000006'; CA='60000000-0000-4000-8000-000000000004'; AA='60000000-0000-4000-8000-000000000001'
T='/tenants/'+TA; P=T+'/projects/'+PA; F='/tenants/'+TB+'/projects/'+PB; G=T+'/access-grants'; R=P+'/controls'; PK=P+'/packages/'
run=uuid.uuid4().hex[:10]; reason='P01 workflow '+run; passed=0

def request(auth,path,method='GET',data=None):
    req=urllib.request.Request(BASE+path, data=None if data is None else json.dumps(data).encode(),headers={'Authorization':'Bearer '+auth,'Content-Type':'application/json'},method=method)
    try:
        with urllib.request.urlopen(req,timeout=40) as r: status=r.status; raw=r.read()
    except urllib.error.HTTPError as e: status=e.code; raw=e.read()
    try: body=json.loads(raw)
    except (ValueError,UnicodeError): body=None
    return status,body

def verify(label,condition,details=''):
    global passed
    print(('PASS' if condition else 'FAIL')+' | '+label+' | '+str(details),flush=True)
    if not condition: raise RuntimeError('Stopped at failed prerequisite: '+label)
    passed+=1

def check(label,status,auth,path,method='GET',data=None,code=None):
    s,b=request(auth,path,method,data)
    verify(label,s==status and (code is None or isinstance(b,dict) and b.get('code')==code),f'HTTP {s}; response={json.dumps(b) if s!=status or code else "checked"}')
    return b

def node(code,parent=None,version=None,name=None):
    return dict(code=code,name=name or code,description='Synthetic validation',parentId=parent,expectedVersion=version,changeReason=reason)

def create(kind,suffix,parent=None,auth=C,path=R):
    code=run+'-'+suffix
    b=check('Create '+kind+' '+suffix,201,auth,path+'/'+kind,'POST',node(code,parent)); print('ENTITY',kind,b['id'],flush=True); return b

def hierarchy(kind):
    path=R+'/'+kind
    root=create(kind,'root'); child=create(kind,'child',root['id']); leaf=create(kind,'leaf',child['id'])
    rid=root['id']; cid=child['id']; lid=leaf['id']
    check(kind+' multilevel cycle rejected',409,C,path+'/'+rid,'PUT',node(root['code'],lid,1))
    check(kind+' self parent rejected',409,C,path+'/'+rid,'PUT',node(root['code'],rid,1))
    check(kind+' duplicate code rejected',409,C,path,'POST',node(root['code']), 'CONTROLS_CODE_EXISTS')
    foreign=create(kind,'root',auth=B,path=F+'/controls')
    check(kind+' foreign parent rejected',409,C,path+'/'+rid,'PUT',node(root['code'],foreign['id'],1))
    check(kind+' authorized update',200,C,path+'/'+rid,'PUT',node(root['code'],None,1,'Updated root '+run))
    check(kind+' stale version rejected',409,C,path+'/'+rid,'PUT',node(root['code'],None,1),'STALE_CONTROLS_VERSION')
    rows=check(kind+' list after rejected changes',200,C,path); by={x['id']:x for x in rows}
    verify(kind+' hierarchy intact',by[rid]['parentId'] is None and by[rid]['version']==2 and by[cid]['parentId']==rid and by[lid]['parentId']==cid and foreign['id'] not in by)
    # Opposing parent updates from two independent requests; exactly one may commit.
    x=create(kind,'race-x'); y=create(kind,'race-y'); barrier=Barrier(2)
    def race(pair):
        a,b=pair; barrier.wait(timeout=10); return request(C,path+'/'+a['id'],'PUT',node(a['code'],b['id'],1))
    with ThreadPoolExecutor(max_workers=2) as pool: results=list(pool.map(race,[(x,y),(y,x)]))
    verify(kind+' opposing parent requests',sorted(s for s,b in results)==[200,409],str(results))
    rows=check(kind+' list after race',200,C,path); by={z['id']:z for z in rows}; xx=by[x['id']]; yy=by[y['id']]
    verify(kind+' race leaves acyclic state', (xx['parentId']==y['id'] and yy['parentId'] is None and xx['version']==2 and yy['version']==1) or (yy['parentId']==x['id'] and xx['parentId'] is None and yy['version']==2 and xx['version']==1))
    return root,child,foreign

def grant(actor,role,scope='Project',package=None):
    return dict(actorId=actor,scopeType=scope,projectId=PA,packageId=package,roleCode=role,validUntilUtc=None,changeReason=reason)

print('P01/V01 business workflow | SIMULATED JWT | run='+run,flush=True)
try:
    check('Readiness of existing contractor grant',200,K,PK+KA)
    check('Ungranted actor before grant',403,U,P)
    check('Contractor cannot delegate',403,K,G,'POST',grant(UA,'ValidationController'))
    check('Administrator cannot self grant',403,A,G,'POST',grant(AA,'ValidationController'))
    check('Unapproved delegation rejected',403,A,G,'POST',grant(UA,'ValidationAdmin'))
    g=check('Grant project access',201,A,G,'POST',grant(UA,'ValidationController')); gid=g['id']; print('ENTITY grant',gid,flush=True)
    check('Granted actor now reads project',200,U,P)
    check('Duplicate grant rejected',409,A,G,'POST',grant(UA,'ValidationController'),'ACTIVE_GRANT_EXISTS')
    check('Stale grant revocation rejected',409,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=2,revocationReason=reason),'STALE_GRANT_VERSION')
    check('Grant still effective after stale request',200,U,P)
    check('Revoke project grant',200,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=1,revocationReason=reason))
    check('Same token denied after revocation',403,U,P)
    check('Revoked token report denied',403,U,P+'/reports/controls/export')
    check('Repeat revocation rejected',409,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=2,revocationReason=reason),'GRANT_ALREADY_REVOKED')
    # Use a new sibling-package grant so original baseline remains reusable.
    check('Contractor sibling denied before grant',403,K,PK+K2)
    g=check('Create contractor sibling grant',201,A,G,'POST',grant(CA,'ValidationContractor','Package',K2)); gid=g['id']; print('ENTITY grant',gid,flush=True)
    check('Contractor sibling granted',200,K,PK+K2)
    check('Revoke contractor sibling grant',200,A,G+'/'+gid+'/revoke','POST',dict(expectedVersion=1,revocationReason=reason))
    check('Contractor sibling denied after revoke',403,K,PK+K2)
    check('Original contractor scope preserved',200,K,PK+KA)
    w,wchild,wforeign=hierarchy('wbs'); c,cchild,cforeign=hierarchy('cbs')
    mpath=R+'/mappings'
    def mapping(wid,cid,unit): return dict(wbsNodeId=wid,cbsNodeId=cid,sourceUnitReference=unit,measurementReference='REF-'+run,changeReason=reason)
    mdata=mapping(w['id'],c['id'],'OLD-'+run)
    check('Foreign mapping node denied',400,C,mpath,'POST',mapping(wforeign['id'],c['id'],'FOREIGN'),'INVALID_MAPPING_NODE_SCOPE')
    m=check('Create initial mapping',201,C,mpath,'POST',mdata); mid=m['id']; print('ENTITY mapping',mid,flush=True)
    check('Duplicate mapping denied',409,C,mpath,'POST',mdata,'ACTIVE_MAPPING_EXISTS')
    check('Stale mapping retirement denied',409,C,mpath+'/'+mid+'/retire','POST',dict(expectedVersion=2,changeReason=reason),'STALE_MAPPING_VERSION')
    check('Retire initial mapping',200,C,mpath+'/'+mid+'/retire','POST',dict(expectedVersion=1,changeReason=reason))
    new=check('Create replacement mapping',201,C,mpath,'POST',mapping(w['id'],c['id'],'NEW-'+run)); print('ENTITY mapping',new['id'],flush=True)
    extra=check('Additional non-1:1 mapping',201,C,mpath,'POST',mapping(w['id'],cchild['id'],'EXTRA-'+run))
    active=check('Active mapping list',200,C,mpath); ids={x['id'] for x in active}
    verify('Retired excluded and replacement active',mid not in ids and new['id'] in ids)
    history=check('Historical mapping list',200,C,mpath+'/history'); old=next(x for x in history if x['id']==mid)
    verify('Historical mapping values and actors retained',old['version']==2 and old['isActive'] is False and old['sourceUnitReference']=='OLD-'+run and old['effectiveToUtc'] is not None and old['createdByActorId']==old['updatedByActorId']=='60000000-0000-4000-8000-000000000003',old)
    # Emit only synthetic fixture identifiers, not credentials or tokens.
    fixture = dict(run_id=run, old_mapping=mid, new_mapping=new['id'],
                   extra_mapping=extra['id'], foreign_wbs=wforeign['id'],
                   foreign_cbs=cforeign['id'])
    print('EVIDENCE_FIXTURE='+json.dumps(fixture, sort_keys=True), flush=True)
    print('RUN_ID='+run,flush=True); print('PASS TOTAL='+str(passed),flush=True)
except Exception as e:
    print('RUN_ID='+run,flush=True); print('STOPPED | '+str(e),flush=True); print('PASS BEFORE STOP='+str(passed),flush=True); raise SystemExit(1)
