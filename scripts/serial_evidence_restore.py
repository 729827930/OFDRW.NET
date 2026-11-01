"""Actually reconstruct every validated logical evidence path in bounded private cohorts.

The caller supplies the complete authenticated index and payload resolver. This is
content/path recovery, not a simultaneous historical tree, original inode sharing,
or a claim that old consumers were rerun. No pre-existing output is retired.
"""
if not __debug__:raise RuntimeError('Optimized serial recovery forbidden')
from pathlib import Path
from contextlib import ExitStack
import os,stat,json,hashlib,shutil
import fd_tree as ft,capsule_store as cap
from retire_restored_history import inventory,state_digest
M=1024**2;RESERVE=128*M;METADATA=16*M;MAX_PROOF_BYTES=16*M;MAX_TOTAL_PROOF_BYTES=32*M
def plan(index,cohort_bytes=32*M):
    if type(index)is not dict or not index or len(index)>100000 or type(cohort_bytes)is not int or not M<=cohort_bytes<=64*M:raise ValueError('Serial index/cohort bound')
    for n,e in index.items():
        ft.parts(n)
        if type(e)is not dict or set(e)!={'bytes','sha256'}or type(e['bytes'])is not int or not 0<=e['bytes']<=64*M or not isinstance(e['sha256'],str)or len(e['sha256'])!=64 or any(c not in '0123456789abcdef'for c in e['sha256']):raise ValueError('Serial row shape')
    cap.rc.path_closure(index);groups=[];current={};raw=0
    for n in sorted(index,key=lambda n:(index[n]['sha256'],n)):
        e=index[n]
        if current and(raw+e['bytes']>cohort_bytes or len(current)>=2000):groups.append(current);current={};raw=0
        current[n]=e;raw+=e['bytes']
        # A >cohort_bytes file is its own <=64MiB group, explicitly budgeted.
        if raw>cohort_bytes:groups.append(current);current={};raw=0
    if current:groups.append(current)
    if len(groups)>1024:raise ValueError('Serial group count')
    union={n:e for g in groups for n,e in g.items()}
    if union!=index or sum(map(len,groups))!=len(index):raise ValueError('Serial disjoint complete union')
    def budget(g):
        dirs={''}
        for n in g:dirs.update(str(p)for p in Path(n).parents if str(p)!='.')
        allocation=sum((e['bytes']+4095)//4096*4096 for e in g.values())+4096*len(dirs)
        maximum=2**64-1
        # Same JSON encoder/indent as the actual complete state, with every stat
        # integer at its maximum lexical width and extra room for fixed fields.
        proof_bound=len(json.dumps([[{n:[maximum]*6 for n in g},{n:[maximum]*2 for n in dirs}]],sort_keys=True,indent=2).encode())+16384
        if proof_bound>MAX_PROOF_BYTES:raise ValueError('Serial individual proof bound')
        return dict(allocationBytes=allocation,proofBytesUpperBound=proof_bound,proofAndResultAllocationBytes=(proof_bound+4095)//4096*4096+4096)
    budgets=[budget(g)for g in groups]
    if sum(b['proofBytesUpperBound']+4096 for b in budgets)>MAX_TOTAL_PROOF_BYTES:raise ValueError('Serial total proof bound')
    return groups,dict(files=len(index),rawBytes=sum(e['bytes']for e in index.values()),indexSHA256=state_digest(index),groups=len(groups),maxGroupRawBytes=max(sum(e['bytes']for e in g.values())for g in groups),maxGroupAllocationBytes=max(b['allocationBytes']for b in budgets),maxProofAndResultAllocationBytes=max(b['proofAndResultAllocationBytes']for b in budgets),totalProofAndResultAllocationBytes=sum(b['proofAndResultAllocationBytes']for b in budgets),cohortBudgets=budgets,singleFileCapBytes=64*M,cohortTargetBytes=cohort_bytes,fullTreeSimultaneouslyExpanded=False,originalInodeSharingRecreated=False)
def durable(fd,name,value):
    f=os.open(name,os.O_RDWR|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=fd)
    try:
        raw=(json.dumps(value,sort_keys=True,indent=2)+'\n').encode()
        if len(raw)>MAX_PROOF_BYTES:raise ValueError('Serial proof encoding bound')
        with os.fdopen(f,'wb',closefd=False)as stream:stream.write(raw);stream.flush();os.fsync(f)
        s=os.fstat(f)
        if not stat.S_ISREG(s.st_mode)or s.st_nlink!=1 or(s.st_dev,s.st_ino)!=(os.stat(name,dir_fd=fd,follow_symlinks=False).st_dev,os.stat(name,dir_fd=fd,follow_symlinks=False).st_ino):raise ValueError('Serial proof binding')
        os.lseek(f,0,os.SEEK_SET)
        if os.read(f,len(raw)+1)!=raw:raise ValueError('Serial proof readback')
        os.fsync(fd);return f,(s.st_dev,s.st_ino),raw
    except BaseException:os.close(f);raise
def binding(fd,name,filefd,iid,raw):
    s=os.stat(name,dir_fd=fd,follow_symlinks=False);held=os.fstat(filefd)
    if not stat.S_ISREG(s.st_mode)or s.st_nlink!=1 or(s.st_dev,s.st_ino)!=iid or(s.st_dev,s.st_ino,s.st_size,s.st_mtime_ns,stat.S_IMODE(s.st_mode))!=(held.st_dev,held.st_ino,held.st_size,held.st_mtime_ns,stat.S_IMODE(held.st_mode)):raise ValueError('Serial proof replaced')
    os.lseek(filefd,0,os.SEEK_SET)
    if os.read(filefd,len(raw)+1)!=raw:raise ValueError('Serial proof changed')
def restore(index,payload,output_parent,proof_parent,*,expected_output_parent,expected_proof_parent,cohort_bytes=32*M):
    groups,p=plan(index,cohort_bytes);output_parent=Path(output_parent);proof_parent=Path(proof_parent);records=[];minimum=shutil.disk_usage(output_parent).free
    if not shutil.rmtree.avoids_symlink_attacks:raise ValueError('FD-safe retirement unavailable')
    with ExitStack()as scope:
        parentfd=os.open(output_parent,ft.FLAGS);scope.callback(os.close,parentfd);pfd=os.open(proof_parent,ft.FLAGS);scope.callback(os.close,pfd)
        def stable():
            if ft.identity(parentfd)!=tuple(expected_output_parent)or cap.directory_identity(output_parent)!=tuple(expected_output_parent)or ft.identity(pfd)!=tuple(expected_proof_parent)or cap.directory_identity(proof_parent)!=tuple(expected_proof_parent):raise ValueError('Serial original parent changed')
        stable()
        same_volume=os.fstat(parentfd).st_dev==os.fstat(pfd).st_dev
        def admission(allocation,proof_allocation):
            if shutil.disk_usage(output_parent).free<=allocation+(proof_allocation if same_volume else 0)+RESERVE+METADATA or shutil.disk_usage(proof_parent).free<=proof_allocation+RESERVE+METADATA:raise ValueError('Serial per-phase output/proof reserve admission')
        admission(p['maxGroupAllocationBytes'],p['totalProofAndResultAllocationBytes'])
        encoded_proof_bytes=0
        last_hash=None;last_data=None
        for number,g in enumerate(groups):
            stable();name=f'cohort-{number:04d}';quarantine=f'retired-{number:04d}'
            budget=p['cohortBudgets'][number];admission(budget['allocationBytes'],budget['proofAndResultAllocationBytes'])
            if (output_parent/name).exists()or(output_parent/name).is_symlink()or(output_parent/quarantine).exists()or(output_parent/quarantine).is_symlink():raise ValueError('Serial output already exists')
            os.mkdir(name,0o700,dir_fd=parentfd)
            with ExitStack()as group_scope:
                ofd=os.open(name,ft.FLAGS,dir_fd=parentfd);group_scope.callback(os.close,ofd);oid=ft.identity(ofd);known={}
                def live(current):
                    stable();s=os.stat(current,dir_fd=parentfd,follow_symlinks=False)
                    if not stat.S_ISDIR(s.st_mode)or(s.st_dev,s.st_ino)!=oid or ft.identity(ofd)!=oid:raise ValueError('Serial original group detached')
                for n,e in g.items():
                    live(name)
                    admission((e['bytes']+4095)//4096*4096,budget['proofAndResultAllocationBytes'])
                    if e['sha256']!=last_hash:last_data=payload(n,e);last_hash=e['sha256']
                    data=last_data
                    if not isinstance(data,bytes)or len(data)!=e['bytes']or hashlib.sha256(data).hexdigest()!=e['sha256']:raise ValueError('Serial resolver bytes mismatch')
                    with ft.parent(ofd,n,create=True,known=known)as(fd,leaf):
                        f=os.open(leaf,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=fd)
                        with os.fdopen(f,'wb')as out:out.write(data);out.flush();os.fsync(out.fileno())
                    actual,_=ft.read_owned(ofd,n,known=known)
                    if len(actual)!=e['bytes']or hashlib.sha256(actual).hexdigest()!=e['sha256']:raise ValueError('Serial actual byte mismatch')
                state=inventory(ofd,g,{});live(name);minimum=min(minimum,shutil.disk_usage(output_parent).free)
                if minimum<=RESERVE:raise ValueError('Serial reserve crossed')
                proof=dict(passed=True,cohort=number,indexSHA256=p['indexSHA256'],rowsSHA256=state_digest(g),files=len(g),rawBytes=sum(e['bytes']for e in g.values()),stateSHA256=state_digest(state),originalRootIdentity=list(oid),actualAllBytesReadBack=True,exactNodesAndCreatedModeMtimeNlinkChecked=True,filesAndDirectoryIdentities=[state[0],state[1]],sharedOriginalInodesClaimed=False)
                encoded=len((json.dumps(proof,sort_keys=True,indent=2)+'\n').encode());encoded_proof_bytes+=encoded+4096
                if encoded>budget['proofBytesUpperBound']or encoded_proof_bytes>MAX_TOTAL_PROOF_BYTES:raise ValueError('Serial actual proof budget exceeded')
                admission(0,budget['proofAndResultAllocationBytes'])
                proofname=f'cohort-{number:04d}-proof.json';proof_fd,proof_id,proof_raw=durable(pfd,proofname,proof);group_scope.callback(os.close,proof_fd)
                resultname=f'cohort-{number:04d}-retirement.json';result_fd,result_id,result_raw=durable(pfd,resultname,dict(passed=False,phase='reserved-before-retirement',cohort=number,rootIdentity=list(oid)));group_scope.callback(os.close,result_fd)
                binding(pfd,proofname,proof_fd,proof_id,proof_raw);binding(pfd,resultname,result_fd,result_id,result_raw)
                if inventory(ofd,g,{})!=state:raise ValueError('Serial state changed before quarantine')
                live(name);os.rename(name,quarantine,src_dir_fd=parentfd,dst_dir_fd=parentfd);live(quarantine)
                if inventory(ofd,g,{})!=state:raise ValueError('Serial quarantined state changed')
                binding(pfd,proofname,proof_fd,proof_id,proof_raw);binding(pfd,resultname,result_fd,result_id,result_raw);live(quarantine)
                shutil.rmtree(quarantine,dir_fd=parentfd);os.fsync(parentfd);stable()
                result=dict(passed=True,cohort=number,exactClosedRebuiltGroupRetired=True,proofSHA256=hashlib.sha256(proof_raw).hexdigest(),originalRootIdentity=list(oid))
                final=(json.dumps(result,sort_keys=True,indent=2)+'\n').encode();os.lseek(result_fd,0,os.SEEK_SET);os.ftruncate(result_fd,0)
                with os.fdopen(result_fd,'wb',closefd=False)as stream:stream.write(final);stream.flush();os.fsync(result_fd)
                binding(pfd,resultname,result_fd,result_id,final);os.fsync(pfd)
                records.append(dict(proof=proofname,proofSHA256=hashlib.sha256(proof_raw).hexdigest(),retirement=resultname,retirementSHA256=hashlib.sha256(final).hexdigest(),files=len(g)))
        stable()
    return dict(passed=True,plan=p,cohorts=records,everyLogicalPathActuallyRehydratedExactlyOnce=True,minimumObservedFreeBytes=minimum,totalProofBytesAndReservedResultAllowance=encoded_proof_bytes,outputAndProofVolumeCheckedBeforeEveryCohortAndWrite=True,allOriginalPayloadsCRCCheckedByCaller=True,allHandlesClosed=True,allOwnCohortsRetired=True,oldConsumersRerun=False,originalNativeMetadataProofsInherited=True)
