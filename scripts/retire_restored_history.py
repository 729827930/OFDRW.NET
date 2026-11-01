"""Retire only this run's fully reconstructed historical scratch tree, before SDK work.

Providers, frozen registries, source and tracked samples are never selected.
An independent exact inspection approval is mandatory before mutation.
"""
if not __debug__:raise RuntimeError('Optimized history retirement is forbidden')
from pathlib import Path
from contextlib import ExitStack
import os,stat,json,hashlib,shutil,uuid
import capsule_store as cap
import capsule_recovery as cr
import immutable_audit_sharing as sharing
import fd_tree,run_paths

def inventory(rootfd,index,links):
    files={};directories={'':fd_tree.identity(rootfd)}
    def walk(fd,prefix):
        with os.scandir(fd)as stream:names=sorted(e.name for e in stream)
        for name in names:
            relative=prefix+'/'+name if prefix else name;s=os.stat(name,dir_fd=fd,follow_symlinks=False)
            if stat.S_ISDIR(s.st_mode):
                child=os.open(name,fd_tree.FLAGS,dir_fd=fd)
                try:
                    iid=fd_tree.identity(child)
                    if iid!=(s.st_dev,s.st_ino):raise ValueError('History directory changed')
                    directories[relative]=iid;walk(child,relative)
                    named=os.stat(name,dir_fd=fd,follow_symlinks=False)
                    if not stat.S_ISDIR(named.st_mode)or iid!=(named.st_dev,named.st_ino):raise ValueError('History directory detached')
                finally:os.close(child)
            else:
                row=index.get(relative)
                if row is None or not stat.S_ISREG(s.st_mode)or s.st_nlink!=links.get(relative,1)or s.st_size!=row['bytes']:raise ValueError('Extra/changed/unowned history file')
                filefd=os.open(name,os.O_RDONLY|os.O_NOFOLLOW|os.O_NONBLOCK,dir_fd=fd)
                try:
                    signature=fd_tree.signature(s)
                    if fd_tree.signature(os.fstat(filefd))!=signature:raise ValueError('History file replaced before read')
                    h=hashlib.sha256();remaining=s.st_size+1;size=0
                    while remaining:
                        data=os.read(filefd,min(1024**2,remaining))
                        if not data:break
                        remaining-=len(data);size+=len(data);h.update(data)
                    if size!=s.st_size or h.hexdigest()!=row['sha256']or fd_tree.signature(os.fstat(filefd))!=signature or fd_tree.signature(os.stat(name,dir_fd=fd,follow_symlinks=False))!=signature:raise ValueError('History bytes or identity changed')
                    files[relative]=signature
                finally:os.close(filefd)
    walk(rootfd,'')
    expected={''}
    for n in index:
        expected.update(str(p)for p in Path(n).parents if str(p)!='.')
    if set(files)!=set(index)or set(directories)!=expected:raise ValueError('History missing/extra paths')
    return files,directories

def state_digest(state):return hashlib.sha256(json.dumps(state,sort_keys=True,separators=(',',':')).encode()).hexdigest()

def run(store,plan,*,retire=False,phase_name="candidate"):
    if phase_name not in ["candidate","final"]:raise ValueError("Unknown explicit history phase")
    suffix=""if phase_name=="candidate"else"-final"
    store=Path(store).resolve(strict=True);batch=plan['batch'];run_paths.validate(plan,store,batch);L=Path(plan['paths']['local']);C=Path(plan['paths']['checkpoint'])
    def metadata(parent,identity,name):
        fd=os.open(parent,fd_tree.FLAGS)
        try:
            if fd_tree.identity(fd)!=tuple(identity)or cap.directory_identity(parent)!=tuple(identity):raise ValueError('Metadata parent changed')
            raw,_=fd_tree.read_owned(fd,name,max_bytes=16*1024**2)
            if cap.directory_identity(parent)!=tuple(identity):raise ValueError('Metadata parent detached')
            return json.loads(raw,object_pairs_hook=cr.rc.no_duplicates),dict(path=(parent/name).relative_to(store).as_posix(),bytes=len(raw),sha256=hashlib.sha256(raw).hexdigest())
        finally:os.close(fd)
    point,pointref=metadata(C,plan['identities']['checkpoint'],'point-canonical.json'if phase_name=='candidate'else'point-delivery.json');life,_=metadata(L,plan['identities']['local'],('restore-lifecycle'+suffix+'.json'));report,_=metadata(L,plan['identities']['local'],('restore-report'+suffix+'.json'));source=point['source']
    if life.get('phase')!='full-restore-closed-before-SDK'or life.get('allManagedConsumersClosed')is not True or life.get('SDKConsumersStarted')is not False:raise ValueError('Unclosed or already consumed restore phase')
    if not life['createdByClosedManagedRestore']or not life['allHandlesClosed']or life['source']!=source or not report['integrityVerified']or report['commit']!=source['commit']or report['trackedFiles']!=source['trackedFiles']or not report['allOriginalLogicalBytesActuallyMaterialized']or report['originalDiskArchiveFallback']:raise ValueError('Incomplete original fresh restore')
    H=Path(plan['paths']['functional']);P=H/'project';A=P/'artifacts';E=A/'samples'
    for name in ['recovery-current','sdk-temp','runtime'+str(batch)]:
        if(A/name).exists()or(A/name).is_symlink():raise ValueError('SDK/runtime phase has already started')
    for base in ['src','samples','tests']:
        if any(p.exists()or p.is_symlink()for name in ['bin','obj']for p in(P/base).glob('*/'+name)):raise ValueError('Generated SDK caches already present')
    bindings={H:life['rootIdentity'],P:life['sourceIdentity'],A:life['artifactsIdentity'],E:life['historicalRootIdentity']}
    _,catalog=cr.load_point(store,point)
    with cap.Store(store,catalog)as resolver:_,index,_,_,_=cr.validate_point(store,point,resolver)
    if len(index)!=report['evidenceEntries']:raise ValueError('Historical scope mismatch')
    groups=sharing.groups(index);links={p:len(g['paths'])for g in groups for p in g['paths']}
    with ExitStack()as stack:
        fds={}
        for p,iid in bindings.items():
            fd=os.open(p,fd_tree.FLAGS);stack.callback(os.close,fd);fds[p]=fd
            if list(fd_tree.identity(fd))!=iid or list(cap.directory_identity(p))!=iid:raise ValueError('Original history ownership changed')
        lfd=os.open(L,fd_tree.FLAGS);stack.callback(os.close,lfd);lid=tuple(plan['identities']['local'])
        def stable():
            run_paths.validate(plan,store,batch)
            if cap.directory_identity(L)!=lid or fd_tree.identity(lfd)!=lid:raise ValueError('History proof root changed')
            for p,iid in bindings.items():
                if list(cap.directory_identity(p))!=iid or list(fd_tree.identity(fds[p]))!=iid:raise ValueError('History lifecycle binding changed')
        stable()
        def source_checked():
            count,rawbytes=cr.c.old.source_check(P,source);cr.rc.git(['fsck','--full'],P)
            if count!=source['trackedFiles']:raise ValueError('Actual current source mismatch')
            return dict(files=count,bytes=rawbytes,commit=source['commit'],tree=source['tree'])
        actualsource=source_checked();stable();states=inventory(fds[E],index,links);stable()
        group_ids=[]
        for group in groups:
            ids={tuple(states[0][n][:2])for n in group['paths']}
            if len(ids)!=1 or any(states[0][n][4]!=0o400 for n in group['paths']):raise ValueError('Immutable audit aliases differ')
            group_ids.append(next(iter(ids)))
        if len(set(group_ids))!=len(group_ids):raise ValueError('Distinct audit groups alias')
        digest=state_digest(states)
        def write(name,value):
            stable();fd=os.open(name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=lfd)
            with os.fdopen(fd,'w')as f:
                json.dump(value,f,indent=2);f.write('\n');f.flush();os.fsync(f.fileno());named=os.stat(name,dir_fd=lfd,follow_symlinks=False)
                if(named.st_dev,named.st_ino)!=(os.fstat(f.fileno()).st_dev,os.fstat(f.fileno()).st_ino):raise ValueError('History proof substituted')
            os.fsync(lfd);raw=(json.dumps(value,indent=2)+'\n').encode();return dict(path=(L/name).relative_to(store).as_posix(),bytes=len(raw),sha256=hashlib.sha256(raw).hexdigest())
        evidence=dict(passed=True,point=pointref,source=source,root=str(E),rootIdentity=life['historicalRootIdentity'],parentIdentity=life['artifactsIdentity'],files=len(index),rawBytes=sum(v['bytes']for v in index.values()),directories=len(states[1]),fullOriginalBytesAndPathSetsActuallyChecked=True,sharedGroupsVerified=len(groups),stateDigest=digest,currentSourceActuallyChecked=actualsource,closedRestoreLifecycle=metadata(L,plan['identities']['local'],('restore-lifecycle'+suffix+'.json'))[1],allManagedConsumersClosed=life['allManagedConsumersClosed'],noSDKOrNativeCaptureStarted=not life['SDKConsumersStarted'],helperSHA256=cap.rc.digest_file(Path(__file__).resolve()))
        if not retire:return write(('historical-inspection'+suffix+'.json'),evidence)
        prior,inspection=metadata(L,plan['identities']['local'],('historical-inspection'+suffix+'.json'));approval,approvalref=metadata(C,plan['identities']['checkpoint'],'delivery/history-retirement-review'+suffix+'.json')
        if prior!=evidence or not approval['passed']or approval['inspection']!=inspection or approval['helperSHA256']!=evidence['helperSHA256']:raise ValueError('Missing exact independent history approval')
        guardref=write(('historical-retirement-guard'+suffix+'.json'),dict(evidence,inspection=inspection,independentReview=approvalref))
        stable();resultfd=os.open(('historical-retirement'+suffix+'.json'),os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=lfd);result=stack.enter_context(os.fdopen(resultfd,'w'));resultid=(os.fstat(resultfd).st_dev,os.fstat(resultfd).st_ino)
        qname='retire-history-'+str(batch)+'-'+uuid.uuid4().hex
        json.dump(dict(passed=False,stage='before-quarantine',inspection=inspection,quarantine=qname,inspectBeforeRetry=True),result);result.write('\n');result.flush();os.fsync(resultfd);reserved=fd_tree.signature(os.fstat(resultfd))
        def survivors_live():
            run_paths.validate(plan,store,batch)
            if cap.directory_identity(L)!=lid or fd_tree.identity(lfd)!=lid:raise ValueError('History proof root changed')
            for parent in [H,P,A]:
                if list(cap.directory_identity(parent))!=bindings[parent]or list(fd_tree.identity(fds[parent]))!=bindings[parent]:raise ValueError('History ancestor changed')
            named=os.stat(('historical-retirement'+suffix+'.json'),dir_fd=lfd,follow_symlinks=False)
            if not stat.S_ISREG(named.st_mode)or named.st_nlink!=1 or fd_tree.signature(named)!=reserved or fd_tree.signature(os.fstat(resultfd))!=reserved:raise ValueError('Reserved history result changed before deletion')
            guard,ref=metadata(L,plan['identities']['local'],('historical-retirement-guard'+suffix+'.json'))
            if ref!=guardref or guard['inspection']!=inspection:raise ValueError('Durable history guard changed')
            _,ref=metadata(L,plan['identities']['local'],('historical-inspection'+suffix+'.json'))
            if ref!=inspection:raise ValueError('Approved history inspection changed')
        if inventory(fds[E],index,links)!=states:raise ValueError('History changed after durable guard')
        stable();survivors_live();actual_again=source_checked()
        if actual_again!=actualsource:raise ValueError('Current source changed before mutation')
        stable();survivors_live();before=shutil.disk_usage(store).free;os.mkdir(qname,0o700,dir_fd=fds[A]);qfd=os.open(qname,fd_tree.FLAGS,dir_fd=fds[A]);stack.callback(os.close,qfd);qid=fd_tree.identity(qfd)
        os.rename('samples','tree',src_dir_fd=fds[A],dst_dir_fd=qfd)
        if fd_tree.identity(fds[E])!=tuple(life['historicalRootIdentity'])or cap.directory_identity(A/qname/'tree')!=fd_tree.identity(fds[E])or os.listdir(qfd)!=['tree']:raise ValueError('Quarantined history changed; retained for inspection')
        if not shutil.rmtree.avoids_symlink_attacks:raise ValueError('FD-relative rmtree required')
        survivors_live();actual_again=source_checked()
        if actual_again!=actualsource:raise ValueError('Current source changed before mutation')
        if inventory(fds[E],index,links)!=states:raise ValueError('Quarantined history changed after source verification')
        survivors_live()
        qnamed=os.stat(qname,dir_fd=fds[A],follow_symlinks=False);tree=os.stat('tree',dir_fd=qfd,follow_symlinks=False)
        if not stat.S_ISDIR(qnamed.st_mode)or(qnamed.st_dev,qnamed.st_ino)!=qid or fd_tree.identity(qfd)!=qid or not stat.S_ISDIR(tree.st_mode)or(tree.st_dev,tree.st_ino)!=fd_tree.identity(fds[E])or os.listdir(qfd)!=['tree']:raise ValueError('Deletion target replaced after original-tree verification')
        shutil.rmtree('tree',dir_fd=qfd)
        if os.listdir(qfd)or cap.directory_identity(A/qname)!=qid:raise ValueError('History quarantine changed')
        # Keep original surviving directory FDs and the reserved result FD until exit.
        for parent in [H,P,A]:
            if list(cap.directory_identity(parent))!=bindings[parent]or list(fd_tree.identity(fds[parent]))!=bindings[parent]:raise ValueError('Surviving history parent changed')
        if cap.directory_identity(L)!=lid or fd_tree.identity(lfd)!=lid:raise ValueError('History result root changed')
        os.rmdir(qname,dir_fd=fds[A]);os.fsync(fds[A]);after=shutil.disk_usage(store).free
        named=os.stat(('historical-retirement'+suffix+'.json'),dir_fd=lfd,follow_symlinks=False)
        if not stat.S_ISREG(named.st_mode)or named.st_nlink!=1 or(named.st_dev,named.st_ino)!=resultid:raise ValueError('History result replaced')
        value=dict(passed=True,inspection=inspection,guard=guardref,source=source,root=str(E),rootIdentity=life['historicalRootIdentity'],all32893PathsActuallyReconstructedAndReleased=len(index)==32893,files=len(index),actualScopedPersistentFreeIncreaseBytes=after-before,freeBefore=before,freeAfter=after,allHandlesClosed=True,providersSourceTrackedSamplesAndFrozenPhysicalAssetsUntouched=True)
        result.seek(0);result.truncate();json.dump(value,result,indent=2);result.write('\n');result.flush();os.fsync(resultfd);os.fsync(lfd)
        return dict(path=(L/('historical-retirement'+suffix+'.json')).relative_to(store).as_posix(),bytes=len((json.dumps(value,indent=2)+'\n').encode()),sha256=hashlib.sha256((json.dumps(value,indent=2)+'\n').encode()).hexdigest())
