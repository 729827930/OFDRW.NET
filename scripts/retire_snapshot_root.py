"""Retire one explicitly planned closed draft root only after native rehydration.

No SDK/process discovery/network. Caller must close its managed producer first.
The complete native payload and metadata stay required; unknown nodes refuse.
"""
from pathlib import Path
import os,json,stat,shutil,uuid,hashlib
import capsule_store as cap
import capsule_snapshot as native
import capsule_recovery as cr
from run_paths import validate
import fd_tree

sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
SENSITIVE={'.pfx','.p12','.pem','.key','.cer','.crt','.der'}

def inspect(root,rows,*,expected_root=None,expected_files=None,strict_dirs=False):
    root=Path(root);parent_id=cap.directory_identity(root.parent);pfd=os.open(root.parent,fd_tree.FLAGS)
    try:
        if fd_tree.identity(pfd)!=parent_id:raise ValueError('Inspection parent changed')
        named=os.stat(root.name,dir_fd=pfd,follow_symlinks=False);rfd=os.open(root.name,fd_tree.FLAGS,dir_fd=pfd)
        try:
            rid=fd_tree.identity(rfd)
            if not stat.S_ISDIR(named.st_mode)or rid!=(named.st_dev,named.st_ino)or expected_root is not None and rid!=tuple(expected_root):raise ValueError('Inspection root changed')
            indexed={e['path']:e for e in rows};states={};directories={'.':rid};allowed={'.'}
            for name in indexed:
                for d in Path(name).parents:allowed.add(str(d))
            def walk(fd,prefix):
                for name in os.listdir(fd):
                    rel=(prefix+'/'+name)if prefix else name;node=os.stat(name,dir_fd=fd,follow_symlinks=False)
                    if stat.S_ISDIR(node.st_mode):
                        if strict_dirs and rel not in allowed:raise ValueError('Extra restored directory')
                        child=os.open(name,fd_tree.FLAGS,dir_fd=fd)
                        try:
                            iid=fd_tree.identity(child)
                            if iid!=(node.st_dev,node.st_ino):raise ValueError('Inspection child changed')
                            directories[rel]=iid;walk(child,rel);after=os.stat(name,dir_fd=fd,follow_symlinks=False)
                            if not stat.S_ISDIR(after.st_mode)or(after.st_dev,after.st_ino)!=iid:raise ValueError('Inspection child detached')
                        finally:os.close(child)
                    elif rel not in indexed or Path(name).suffix.lower()in SENSITIVE:raise ValueError('Unknown/sensitive draft node retained')
                    else:
                        e=indexed[rel];snapshot=fd_tree.signature(node)
                        if expected_files is not None and list(snapshot[:2])!=expected_files[rel]['identity']:raise ValueError('Original snapshot file identity changed')
                        data,saved=fd_tree.read_owned(rfd,rel,expected=snapshot,max_bytes=16*1024**2)
                        if len(data)!=e['bytes']or saved[3]!=e['mtimeNS']or saved[4]!=e['mode']or hashlib.sha256(data).hexdigest()!=e['sha256']:raise ValueError('Draft bytes/metadata changed')
                        states[rel]=saved
            walk(rfd,'')
            if set(states)!=set(indexed):raise ValueError('Draft file set mismatch')
            after=os.stat(root.name,dir_fd=pfd,follow_symlinks=False)
            if not stat.S_ISDIR(after.st_mode)or(after.st_dev,after.st_ino)!=rid or cap.directory_identity(root.parent)!=parent_id:raise ValueError('Inspection namespace changed')
            return rid,states,directories
        finally:os.close(rfd)
    finally:os.close(pfd)


def bound_json(parent,identity,relative,expected=None):
    fd=os.open(parent,fd_tree.FLAGS)
    try:
        if fd_tree.identity(fd)!=tuple(identity):raise ValueError('Metadata parent differs from plan')
        data,_=fd_tree.read_owned(fd,relative,max_bytes=16*1024**2)
        if cap.directory_identity(parent)!=tuple(identity):raise ValueError('Metadata namespace changed')
        if expected is not None and(len(data)!=expected['bytes']or hashlib.sha256(data).hexdigest()!=expected['sha256']):raise ValueError('Metadata reference mismatch')
        return json.loads(data,object_pairs_hook=cr.rc.no_duplicates)
    finally:os.close(fd)

def retire(store,plan,receipt_path,lifecycle_path,output_prefix):
    store=Path(store).resolve(strict=True);validate(plan,store,plan['batch']);root=Path(plan['paths']['draftTemporary']);L=Path(plan['paths']['local']);C=Path(plan['paths']['checkpoint']);output_prefix=Path(output_prefix).absolute()
    if output_prefix.parent!=L or output_prefix.name!='draft-retirement':raise ValueError('Unexpected proof output')
    receipt_path=Path(receipt_path).absolute();lifecycle_path=Path(lifecycle_path).absolute()
    if receipt_path!=C/'draft-snapshot/receipt.json'or lifecycle_path!=L/'draft-producer.json':raise ValueError('Unexpected lifecycle/snapshot path')
    lifecycle=bound_json(L,plan['identities']['local'],'draft-producer.json')
    if not lifecycle.get('passed')or not lifecycle.get('managedProducerClosed')or lifecycle.get('rootIdentity')!=plan['identities']['draftTemporary']or lifecycle.get('temporaryRoot')!=str(root):raise ValueError('Producer lifecycle is not closed/bound')
    receipt=bound_json(C,plan['identities']['checkpoint'],'draft-snapshot/receipt.json');point_ref=receipt['point'];manifest_ref=receipt['manifest'];cr.rc.ref(point_ref,16*1024**2);cr.rc.ref(manifest_ref,16*1024**2)
    if point_ref['path']!=(receipt_path.parent/'point.json').relative_to(store).as_posix()or manifest_ref['path']!=(receipt_path.parent/'snapshot-manifest.json').relative_to(store).as_posix():raise ValueError('Snapshot metadata path mismatch')
    point=bound_json(C,plan['identities']['checkpoint'],'draft-snapshot/point.json',point_ref);manifest=bound_json(C,plan['identities']['checkpoint'],'draft-snapshot/snapshot-manifest.json',manifest_ref);_,catalog=cr.load_point(store,point)
    with cap.Store(store,catalog)as reader:
        _,_,frozen,_,_=cr.validate_point(store,point,reader);native.validate_manifest(manifest,frozen,reader.objects)
    if len(receipt['roots'])!=1 or receipt['roots'][0]['path']!=str(root)or receipt['roots'][0]['identity']!=plan['identities']['draftTemporary']or receipt['roots'][0]['explicitExclusions']or manifest['roots']!=[receipt['roots'][0]['name']]:raise ValueError('Snapshot root binding mismatch')
    rows=manifest['files']
    if len(rows)>1024 or sum(e['bytes']for e in rows)>16*1024**2:raise ValueError('Draft retirement work cap')
    snapshots={x['path']:x for x in receipt['sourceSnapshots']}
    if len(snapshots)!=len(rows)or set(snapshots)!={r['path']for r in rows}:raise ValueError('Snapshot identity set mismatch')
    oldid,states,dirs=inspect(root,rows,expected_root=plan['identities']['draftTemporary'],expected_files=snapshots)
    parent=root.parent;parentid=tuple(plan['identities']['local']);lid=parentid;flags=os.O_RDONLY|os.O_DIRECTORY|os.O_NOFOLLOW;pfd=rfd=lfd=tfd=None;handles={};qfd=None;stage='validated';restore_root=Path(plan['paths']['temporary'])/'draft-rehydration'
    names={k:output_prefix.with_name(output_prefix.name+s)for k,s in [('guard','-guard.json'),('journal','.jsonl'),('result','.json')]}
    if any(p.exists()or p.is_symlink()for p in names.values())or restore_root.exists()or restore_root.is_symlink():raise ValueError('Exclusive retirement output required')
    def live():
        if cap.directory_identity(parent)!=parentid or cap.directory_identity(L)!=lid or cap.directory_identity(C)!=tuple(plan['identities']['checkpoint'])or cap.directory_identity(Path(plan['paths']['temporary']))!=tuple(plan['identities']['temporary'])or tfd is not None and fd_tree.identity(tfd)!=tuple(plan['identities']['temporary'])or (os.fstat(pfd).st_dev,os.fstat(pfd).st_ino)!=parentid or(os.fstat(rfd).st_dev,os.fstat(rfd).st_ino)!=oldid:raise ValueError('Retirement directory binding changed')
        for k,f in handles.items():
            n=names[k].lstat();h=os.fstat(f.fileno())
            if not stat.S_ISREG(n.st_mode)or n.st_nlink!=1 or(n.st_dev,n.st_ino)!=(h.st_dev,h.st_ino):raise ValueError('Retirement output binding changed')
    def write(k,v):
        live();handles[k].write((json.dumps(v,indent=None if k=='journal'else 2)+'\n').encode());handles[k].flush();os.fsync(handles[k].fileno());os.fsync(lfd)
    try:
        pfd=os.open(parent,flags);rfd=os.open(root,flags);lfd=os.open(L,flags);tfd=os.open(plan['paths']['temporary'],flags)
        for k,p in names.items():handles[k]=os.fdopen(os.open(p.name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600,dir_fd=lfd),'wb')
        live();actual=native.restore(store,point,manifest_ref['sha256'],restore_root,expected_parent_identity=plan['identities']['temporary']);live()
        if not actual.get('passed')or actual.get('filesActuallyRehydrated')!=len(rows)or actual.get('rawBytes')!=sum(e['bytes']for e in rows)or not all(actual.get(k)for k in['allOriginalBytesSizesSHA256CRCsVerified','allOriginalMtimeAndOwnerRWXVerified','allHandlesClosed','outputAndParentFDAnchored'])or actual.get('originalDiskArchiveFallback')is not False:raise ValueError('Incomplete native restoration contract')
        restore_id=tuple(actual['outputIdentity']);
        if cap.directory_identity(restore_root)!=restore_id or actual['parentIdentity']!=plan['identities']['temporary']:raise ValueError('Native created output identity changed')
        clone=restore_root/manifest['roots'][0];expected_clone=actual['directoryIdentities'][manifest['roots'][0]];cloneid,clonestates,clonedirs=inspect(clone,rows,expected_root=expected_clone,strict_dirs=True);after=inspect(root,rows)
        if after!=(oldid,states,dirs):raise ValueError('Draft changed during rehydration')
        proof=dict(passed=True,root=str(root),rootIdentity=list(oldid),point=point_ref,manifest=manifest_ref,files=len(rows),rawBytes=sum(e['bytes']for e in rows),nativeRestore=actual,allOriginalBytesSHA256CRCsModeMtimeAndNlinkVerified=True,emptyDirectoryIdentities={p:list(v)for p,v in dirs.items()},producerLifecycle=cap.reference(store,Path(lifecycle_path)),sourceSnapshots=receipt['sourceSnapshots'])
        write('guard',proof)
        if bound_json(L,plan['identities']['local'],names['guard'].name)!=proof:raise ValueError('Durable proof verification failed')
        write('journal',dict(event='actual-rehydration-durable'));before=shutil.disk_usage(root).free
        # Recheck the original full file/inode set after durable proof.
        if inspect(root,rows)!=(oldid,states,dirs):raise ValueError('Draft changed before rename')
        live();qname='retire-draft-'+uuid.uuid4().hex;os.mkdir(qname,0o700,dir_fd=pfd);qfd=os.open(qname,flags,dir_fd=pfd);qid=(os.fstat(qfd).st_dev,os.fstat(qfd).st_ino);os.rename(root.name,'tree',src_dir_fd=pfd,dst_dir_fd=qfd);stage='renamed'
        if cap.directory_identity(parent/qname/'tree')!=oldid or os.listdir(qfd)!=['tree']or inspect(parent/qname/'tree',rows)!=(oldid,states,dirs):raise ValueError('Renamed draft mismatch')
        write('journal',dict(event='renamed-and-pinned'));shutil.rmtree('tree',dir_fd=qfd);stage='removed';os.close(qfd);qfd=None
        if cap.directory_identity(parent/qname)!=qid:raise ValueError('Quarantine changed')
        os.rmdir(qname,dir_fd=pfd);os.fsync(pfd);reclaimed=shutil.disk_usage(parent).free-before
        if inspect(clone,rows,strict_dirs=True)!=(cloneid,clonestates,clonedirs)or set(restore_root.iterdir())!={clone}or cap.directory_identity(restore_root)!=restore_id:raise ValueError('Rehydrated private copy changed')
        live();nfd=os.open(restore_root.name,flags,dir_fd=tfd);nqfd=None
        try:
            if fd_tree.identity(nfd)!=restore_id:raise ValueError('Rehydration FD changed')
            nqname='retire-rehydration-'+uuid.uuid4().hex;os.mkdir(nqname,0o700,dir_fd=tfd);nqfd=os.open(nqname,flags,dir_fd=tfd);nqid=fd_tree.identity(nqfd);os.rename(restore_root.name,'tree',src_dir_fd=tfd,dst_dir_fd=nqfd);moved=restore_root.parent/nqname/'tree'
            if cap.directory_identity(moved)!=restore_id or set(moved.iterdir())!={moved/manifest['roots'][0]}or inspect(moved/manifest['roots'][0],rows,strict_dirs=True)!=(cloneid,clonestates,clonedirs):raise ValueError('Moved rehydration tree changed')
            live();shutil.rmtree('tree',dir_fd=nqfd);os.close(nqfd);nqfd=None
            if cap.directory_identity(restore_root.parent/nqname)!=nqid:raise ValueError('Rehydration quarantine changed')
            os.rmdir(nqname,dir_fd=tfd);os.fsync(tfd)
        finally:
            if nqfd is not None:os.close(nqfd)
            os.close(nfd)
        result=dict(passed=True,stage=stage,guard=cap.reference(store,names['guard']),actualScopedReclaimedPersistentBytes=reclaimed,persistentFreeAfter=shutil.disk_usage(store).free,temporaryFreeAfter=shutil.disk_usage('/tmp').free,allManagedHandlesClosedAfterReturn=True,onlyThisPlannedClosedRootRetired=True);write('result',result);live();return result
    except BaseException as e:
        if set(handles)==set(names):write('result',dict(passed=False,stage=stage,error=type(e).__name__+': '+str(e),inspectBeforeRetry=True,rehydrationRoot=str(restore_root)))
        raise
    finally:
        for f in handles.values():f.close()
        if qfd is not None:os.close(qfd)
        for fd in[rfd,pfd,lfd,tfd]:
            if fd is not None:os.close(fd)
