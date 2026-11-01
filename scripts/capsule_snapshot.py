#!/usr/bin/env python3
"""Closed-run file snapshots using frozen objects or flat direct objects.

No new historical ZIP identities. No deletion, SDK, network or path fallback.
Explicit roots must be owned and closed by the caller; source permissions/data
are never changed. Generated staging bytes are retained on failure.
"""
from pathlib import Path
import argparse,hashlib,json,os,shutil,stat,sys,zipfile
import capsule_store as cap
import capsule_recovery as cr
import recovery_references as refs
rc=cap.rc;M=rc.M

def validate_manifest(m,frozen,direct):
    rc.keys(m,'schema roots files');rc.require(type(m['schema'])is int and m['schema']==3,'Native snapshot schema')
    rc.require(type(m['files'])is list and len(m['files'])<=50000,'Native file count');plain=[]
    for e in m['files']:
        rc.keys(e,'root path bytes sha256 mode mtimeNS kind');rc.require(e['kind']in['frozen','direct'],'Native payload kind');table=frozen if e['kind']=='frozen'else direct
        rc.integer(e['bytes'],64*M)
        rc.require(e['sha256']in table and table[e['sha256']]['bytes']==e['bytes'],'Missing/conflicting native payload');rc.integer(e['mtimeNS'],(1<<63)-1)
        plain.append(dict({k:v for k,v in e.items()if k!='kind'},archive='payload.zip',entry='payload'))
    return refs.validate_manifest(dict(schema=1,roots=m['roots'],files=plain,archives=[]))

def frozen_lookup(store,point):
    m,_=cr.load_point(store,point);rows=cr.read_metadata(cr.checked(store,m['index'],cr.MAX_INDEX));result={}
    for e in rows:
        rc.keys(e,'path bytes sha256');rc.relative(e['path']);rc.integer(e['bytes'],64*M);rc.digest(e['sha256']);rc.require(e['sha256']not in result or result[e['sha256']]['bytes']==e['bytes'],'Conflicting frozen identity');result[e['sha256']]=dict(bytes=e['bytes'])
    rc.require(len(result)==m['uniqueObjects'],'Frozen lookup count');return result

def scan_roots(roots):
    rc.require(type(roots)is list and 0<len(roots)<=32,'Snapshot root count');seen=set();files=[];validated=[];total=0
    for root in roots:
        rc.require(type(root)is list and len(root)==3,'Snapshot root declaration');name,directory,excluded=root;rc.relative(name);rc.require('/'not in name and name not in seen,'Duplicate/compound root');seen.add(name);p=Path(directory).absolute();identity=cap.directory_identity(p)
        rc.require(type(excluded)is list and len(excluded)<=50000 and len(excluded)==len(set(excluded)),'Exclusion list')
        for n in excluded:
            if n!='.git':rc.relative(n)
        validated.append(dict(name=name,path=str(p),identity=list(identity),explicitExclusions=excluded))
        for directory,dirs,names in os.walk(p,followlinks=False):
            for n in list(dirs):
                q=Path(directory)/n;rel=q.relative_to(p).as_posix();rc.require(not q.is_symlink(),'Snapshot directory symlink')
                if rel in excluded:dirs.remove(n)
                else:rc.relative(rel)
            for n in sorted(names):
                q=Path(directory)/n;rel=q.relative_to(p).as_posix()
                if rel in excluded:continue
                rc.relative(rel);s=q.lstat();rc.require(stat.S_ISREG(s.st_mode)and s.st_nlink==1 and stat.S_IMODE(s.st_mode)&0o600==0o600 and q.suffix.lower()not in['.pfx','.p12','.key'],'Nonregular/shared/sensitive/non-owner-RW snapshot input');rc.integer(s.st_size,64*M);rc.integer(s.st_mtime_ns,(1<<63)-1);total+=s.st_size;rc.require(total<=1024*M and len(files)<50000,'Snapshot total bytes/files')
                files.append((name,rel,q,s))
    return validated,files

def owned_bytes(path,s):
    """No bytes read until the opened nonfollowing FD matches the scanned file."""
    expected=(s.st_dev,s.st_ino,s.st_size,s.st_mtime_ns,stat.S_IMODE(s.st_mode))
    fd=os.open(path,os.O_RDONLY|getattr(os,'O_NOFOLLOW',0)|getattr(os,'O_NONBLOCK',0))
    try:
        current=os.fstat(fd);rc.require(stat.S_ISREG(current.st_mode)and current.st_nlink==1 and(current.st_dev,current.st_ino,current.st_size,current.st_mtime_ns,stat.S_IMODE(current.st_mode))==expected,'Snapshot opened source identity changed before read');rc.integer(current.st_size,64*M)
        with os.fdopen(fd,'rb',closefd=False)as f:data=f.read(current.st_size+1)
        after=os.fstat(fd);named=path.lstat();rc.require(len(data)==current.st_size and stat.S_ISREG(named.st_mode)and named.st_nlink==1 and(after.st_dev,after.st_ino,after.st_size,after.st_mtime_ns,stat.S_IMODE(after.st_mode))==expected and(named.st_dev,named.st_ino,named.st_size,named.st_mtime_ns,stat.S_IMODE(named.st_mode))==expected,'Snapshot source changed during bounded read');return data
    finally:os.close(fd)

def capture(store,point,roots,directory):
    store=Path(store).resolve(strict=True);directory=Path(directory).absolute();rc.require(directory.is_relative_to(store)and not directory.exists()and not directory.is_symlink()and directory.parent.resolve()==directory.parent,'Exclusive store-relative snapshot output');parent_id=cap.directory_identity(directory.parent)
    _,catalog=cr.load_point(store,point)
    with cap.Store(store,catalog)as resolver:
        original,_,frozen,_,_=cr.validate_point(store,point,resolver)
    _,_,_,old_direct=cap.catalog_shape(catalog)
    root_rows,inputs=scan_roots(roots);rc.require(all(not directory.is_relative_to(Path(r['path']))for r in root_rows),'Snapshot output must be outside captured roots')
    for suffix in['objects/provider-128.zip','snapshot-manifest.json','staging/'+('f'*64)]:rc.relative((directory/suffix).relative_to(store).as_posix())
    rows=[];unknown={};snapshots=[]
    for name,rel,p,s in inputs:
        data=owned_bytes(p,s);h=hashlib.sha256(data).hexdigest();kind='frozen'if h in frozen and frozen[h]['bytes']==len(data)else'direct';rows.append(dict(root=name,path=rel,bytes=len(data),sha256=h,mode=stat.S_IMODE(s.st_mode),mtimeNS=s.st_mtime_ns,kind=kind));snapshots.append(dict(root=name,path=rel,identity=[s.st_dev,s.st_ino],bytes=s.st_size,sha256=h,mode=stat.S_IMODE(s.st_mode),mtimeNS=s.st_mtime_ns))
        if kind=='direct'and h not in old_direct and h not in unknown:
            unknown[h]=dict(source=p,stat=s,bytes=len(data),sha256=h)
    manifest=dict(schema=3,roots=[r['name']for r in root_rows],files=rows);manifest_path=directory/'snapshot-manifest.json';encoded=(json.dumps(manifest,indent=2)+'\n').encode();rc.require(len(encoded)<=cap.METADATA,'Native snapshot metadata cap');manifest_ref=dict(path=manifest_path.relative_to(store).as_posix(),bytes=len(encoded),sha256=hashlib.sha256(encoded).hexdigest());new_direct={h:dict(bytes=e['bytes'],sha256=h)for h,e in unknown.items()}
    if manifest_ref['sha256']in old_direct:rc.require(old_direct[manifest_ref['sha256']]['bytes']==len(encoded),'Conflicting existing direct manifest')
    else:new_direct.setdefault(manifest_ref['sha256'],dict(bytes=len(encoded),sha256=manifest_ref['sha256']))
    rc.require(len(frozen)+len(old_direct)+len(new_direct)<=rc.MAX_ENTRIES,'Native manifest combined object cap');new_raw=sum(e['bytes']for e in new_direct.values());old_raw=sum(e['bytes']for e in old_direct.values());rc.require(catalog['originalBytes']+old_raw+new_raw<=rc.MAX_UNPACKED and original['uniqueBytes']+old_raw+new_raw<=rc.MAX_UNPACKED,'Native combined recipe/unique raw precharge')
    additions=list(point['additionalEvidence']);existing={e['path']:e for e in additions}
    alias_refs={h:dict(bytes=e['bytes'],sha256=h)for h,e in unknown.items()};alias_refs[manifest_ref['sha256']]=manifest_ref
    for h,r in alias_refs.items():
        name='native-objects/'+h;value=dict(path=name,bytes=r['bytes'],sha256=h)
        if name in existing:rc.require(existing[name]==value,'Conflicting direct logical alias')
        else:additions.append(value);existing[name]=value
    rc.require(original['logicalFiles']+len(additions)<=50000 and original['logicalBytes']+sum(e['bytes']for e in additions)<=rc.MAX_UNPACKED,'Native combined logical alias/raw precharge');validate_manifest(manifest,frozen,{**old_direct,**new_direct});rc.require(len(json.dumps(dict(roots=root_rows,sourceSnapshots=snapshots)).encode())<=cap.METADATA-65536,'Native receipt metadata precharge')
    # Closed canonical files already inside the store can feed the new provider
    # directly. This is only a transient input reference, never a catalog alias
    # to a working tree. The before/after owned-file checks still pin identity,
    # mode, size, timestamp and bytes. Outside-store inputs retain staging.
    stage_raw=sum(e['bytes']for e in unknown.values()if not e['source'].is_relative_to(store))
    after_roots,after=scan_roots(roots);rc.require(after_roots==root_rows and{(n,r)for n,r,_,_ in after}=={(n,r)for n,r,_,_ in inputs},'Snapshot root identity/file set changed before staging');rc.require(shutil.disk_usage(directory.parent).free>128*M+32*M+new_raw+stage_raw,'Snapshot bounded staging/provider peak precharge');rc.require(cap.directory_identity(directory.parent)==parent_id,'Snapshot parent changed');directory.mkdir();directory_id=cap.directory_identity(directory);stage=directory/'staging';stage.mkdir();stage_id=cap.directory_identity(stage);source_refs={}
    def outputs_live():rc.require(cap.directory_identity(directory.parent)==parent_id and cap.directory_identity(directory)==directory_id and cap.directory_identity(stage)==stage_id,'Snapshot generated directory/staging identity changed')
    for h,e in unknown.items():
        data=owned_bytes(e['source'],e['stat']);rc.require(hashlib.sha256(data).hexdigest()==h,'Closed input changed before staging');outputs_live()
        if e['source'].is_relative_to(store):source_refs[h]=dict(path=e['source'].relative_to(store).as_posix(),bytes=e['bytes'],sha256=h)
        else:
            target=stage/h
            with target.open('xb')as f:f.write(data)
            source_refs[h]=cap.reference(store,target)
    outputs_live()
    with manifest_path.open('xb')as f:f.write(encoded)
    if manifest_ref['sha256']not in old_direct:source_refs.setdefault(manifest_ref['sha256'],manifest_ref)
    pinned={r['path']:(store/r['path'],(store/r['path']).lstat())for r in source_refs.values()}
    for h,e in unknown.items():
        if e['source'].is_relative_to(store):pinned[source_refs[h]['path']]=(e['source'],e['stat'])
    def pinned_source(r):
        outputs_live();p,s=pinned[r['path']];return owned_bytes(p,s)
    outputs_live();appended=cap.append_direct(store,catalog,list(source_refs.values()),directory/'objects',source_reader=pinned_source);outputs_live();_,_,_,direct=cap.catalog_shape(appended);validate_manifest(manifest,frozen,direct)
    for row,(_,_,p,s)in zip(snapshots,inputs):rc.require(hashlib.sha256(owned_bytes(p,s)).hexdigest()==row['sha256'],'Closed input changed during capture')
    after_roots,after=scan_roots(roots);rc.require(after_roots==root_rows and{(n,r)for n,r,_,_ in after}=={(n,r)for n,r,_,_ in inputs},'Snapshot root identity/file set changed')
    outputs_live();new_point=dict(point,catalog=cap.reference(store,directory/'objects/catalog.json'),additionalEvidence=additions);point_path=directory/'point.json'
    with point_path.open('x')as f:json.dump(new_point,f,indent=2);f.write('\n')
    receipt=dict(passed=True,kind='native closed snapshot; actual restoration is a separate required gate',point=cap.reference(store,point_path),manifest=manifest_ref,manifestSHA256=manifest_ref['sha256'],roots=root_rows,files=len(rows),rawFileBytes=sum(e['bytes']for e in rows),reusedFrozenFiles=sum(e['kind']=='frozen'for e in rows),newDirectObjects=len(new_direct),newDirectFileBytes=new_raw,stagedInputBytes=stage_raw,storeResidentInputBytes=sum(e['bytes']for e in unknown.values())-stage_raw,physicalProviders=len(appended['providers']),frozenHistoricalZIPIdentities=len(appended['originals']),frozenOriginalIdentitiesUnchanged=appended['originals']==catalog['originals'],sourceSnapshots=snapshots,actuallyRehydrated=False,allInputReadHandlesClosed=True)
    outputs_live()
    with(directory/'receipt.json').open('x')as f:json.dump(receipt,f,indent=2);f.write('\n')
    return receipt

def restore(store,point,manifest_digest,output,*,expected_parent_identity=None):
    from contextlib import ExitStack
    import fd_tree
    store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.digest(manifest_digest);parent_id=cap.directory_identity(output.parent)
    rc.require(expected_parent_identity is None or tuple(expected_parent_identity)==parent_id,'Native parent differs from caller binding')
    with ExitStack()as scope:
        pfd=os.open(output.parent,fd_tree.FLAGS);scope.callback(os.close,pfd);rc.require(fd_tree.identity(pfd)==parent_id,'Native opened parent changed');ofd=None;oid=None
        def stable():
            rc.require(cap.directory_identity(output.parent)==parent_id==fd_tree.identity(pfd),'Native parent binding changed')
            if ofd is not None:
                n=os.stat(output.name,dir_fd=pfd,follow_symlinks=False);rc.require(stat.S_ISDIR(n.st_mode)and(n.st_dev,n.st_ino)==oid==fd_tree.identity(ofd),'Native output binding changed')
        stable();rc.require(not output.exists()and not output.is_symlink(),'Exclusive native snapshot output');m,catalog=cr.load_point(store,point)
        with cap.Store(store,catalog)as resolver:
            _,_,objects,object_refs,_=cr.validate_point(store,point,resolver);rc.require(manifest_digest in resolver.objects and resolver.objects[manifest_digest]['bytes']<=cap.METADATA,'Absent/oversized native manifest')
            with resolver.direct(manifest_digest)as f:raw=b''.join(iter(lambda:f.read(M),b''))
            manifest=json.loads(raw,object_pairs_hook=rc.no_duplicates);total=validate_manifest(manifest,objects,resolver.objects);directories={'.'};allocation=0
            for e in manifest['files']:
                allocation+=(e['bytes']+4095)//4096*4096
                for path in(Path(e['root'])/e['path']).parents:directories.add(str(path));rc.require(len(directories)<=65536,'Native snapshot directory budget')
            allocation+=4096*len(directories);stable();rc.require(shutil.disk_usage(output.parent).free>allocation+128*M,'Native snapshot allocation/reserve precharge');rc.require(not output.exists()and not output.is_symlink(),'Native output changed');os.mkdir(output.name,0o700,dir_fd=pfd);ofd=os.open(output.name,fd_tree.FLAGS,dir_fd=pfd);scope.callback(os.close,ofd);oid=fd_tree.identity(ofd);stable();first={};known={}
            with cr.ObjectReader(resolver,object_refs,objects)as reader:
                for e in manifest['files']:
                    stable()
                    if e['sha256']in first:
                        rel,saved=first[e['sha256']];data,_=fd_tree.read_owned(ofd,rel,expected=saved,known=known)
                    elif e['kind']=='frozen':data=reader.read(e['sha256'])
                    else:
                        with resolver.direct(e['sha256'])as f:data=b''.join(iter(lambda:f.read(M),b''))
                    rc.require(len(data)==e['bytes']and hashlib.sha256(data).hexdigest()==e['sha256'],'Native payload bytes mismatch');rel=e['root']+'/'+e['path']
                    with fd_tree.parent(ofd,rel,create=True,known=known)as(targetfd,name):
                        fd=os.open(name,os.O_RDWR|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,e['mode'],dir_fd=targetfd)
                        try:
                            with os.fdopen(fd,'r+b',closefd=False)as f:f.write(data);f.flush()
                            os.fchmod(fd,e['mode']);os.utime(fd,ns=(e['mtimeNS'],e['mtimeNS']));saved=fd_tree.signature(os.fstat(fd));named=os.stat(name,dir_fd=targetfd,follow_symlinks=False);rc.require(stat.S_ISREG(named.st_mode)and fd_tree.signature(named)==saved and saved[2]==e['bytes']and saved[3]==e['mtimeNS']and saved[4]==e['mode']and saved[5]==1,'Native written file identity/metadata mismatch')
                        finally:os.close(fd)
                    actual,state=fd_tree.read_owned(ofd,rel,expected=saved,known=known);rc.require(hashlib.sha256(actual).hexdigest()==e['sha256'],'Actual native bytes mismatch');first.setdefault(e['sha256'],(rel,state));stable();rc.require(shutil.disk_usage(output).free>128*M,'Native snapshot reserve crossed')
            work=resolver.work
        stable()
    return dict(passed=True,filesActuallyRehydrated=len(manifest['files']),rawBytes=total,allOriginalBytesSizesSHA256CRCsVerified=True,allOriginalMtimeAndOwnerRWXVerified=True,physicalProviders=len(catalog['providers']),frozenHistoricalZIPIdentities=len(catalog['originals']),encodedViewReadWorkBytes=work,originalDiskArchiveFallback=False,outputAllocationPrechargeBytes=allocation,allHandlesClosed=True,outputAndParentFDAnchored=True,outputIdentity=list(oid),parentIdentity=list(parent_id),directoryIdentities={k:list(v)for k,v in known.items()})

if __name__=='__main__':
    if not __debug__:raise RuntimeError('Optimized snapshot verification forbidden')
    p=argparse.ArgumentParser();p.add_argument('--store',type=Path,required=True);sub=p.add_subparsers(dest='action',required=True)
    q=sub.add_parser('capture');q.add_argument('--point',type=Path,required=True);q.add_argument('--roots',type=Path,required=True);q.add_argument('--output',type=Path,required=True)
    q=sub.add_parser('restore');q.add_argument('--point',type=Path,required=True);q.add_argument('--manifest-sha256',required=True);q.add_argument('--output',type=Path,required=True)
    a=p.parse_args()
    try:
        store=a.store.resolve(strict=True);point=cr.read_metadata(a.point.resolve(strict=True))
        if a.action=='capture':v=capture(store,point,cap.read_json(a.roots.resolve(strict=True)),a.output);print(json.dumps({k:x for k,x in v.items()if k not in['sourceSnapshots','roots']}))
        else:print(json.dumps(restore(store,point,a.manifest_sha256,a.output)))
    except(rc.RecoveryError,cr.rc.RecoveryError,OSError,ValueError,KeyError,TypeError,OverflowError,zipfile.BadZipFile)as e:print('Snapshot failed: '+str(e),file=sys.stderr);raise SystemExit(1)
