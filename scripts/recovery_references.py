#!/usr/bin/env python3
"""Strict opaque-byte references to retained immutable ZIP evidence.

Auxiliary recovery, not an OFD runtime dependency. Hashes ensure integrity,
not authenticity. Actual file-name/mode semantics are validated on Linux only.
Archive references are store-relative, never URLs. Restore
requires an exclusive fresh output, validates the entire reference closure
before writing and closes every stream before returning. No deletion API.
"""
import hashlib, json, os, pathlib, stat, zipfile
import recovery_chain as rc

def sha(data):return hashlib.sha256(data).hexdigest()
def reference(store,path):
    path=pathlib.Path(path);return {'path':path.relative_to(store).as_posix(),'bytes':path.stat().st_size,'sha256':rc.digest_file(path)}
class Reader:
    def __init__(self,store,archives):
        self.store=pathlib.Path(store).resolve(strict=True);self.archives={};self.opened={}
        if not isinstance(archives,list)or len(archives)>128:raise rc.RecoveryError('Archive reference count')
        for r in archives:
            rc.ref(r,512*rc.M)
            if r['path']in self.archives:raise rc.RecoveryError('Duplicate archive reference')
            self.archives[r['path']]=dict(r)
    def archive(self,name):
        if name not in self.archives:raise rc.RecoveryError('Missing archive dependency')
        if name not in self.opened:
            ref=self.archives[name];path=rc.file_path(self.store,name)
            rc.require(path.stat().st_size==ref['bytes']and rc.digest_file(path)==ref['sha256'],'Archive changed/missing')
            count=rc.preflight_zip(path)
            z=zipfile.ZipFile(path)
            try:
                seen=set()
                rc.require(len(z.infolist())==count,'Archive directory count differs')
                for i in z.infolist():
                    rc.relative(i.filename);rc.require(i.filename not in seen,'Duplicate archive member');seen.add(i.filename)
                    rc.require(not i.is_dir()and not i.flag_bits&1 and i.compress_type in[zipfile.ZIP_STORED,zipfile.ZIP_DEFLATED],'Unsupported archive member')
                    mode=i.external_attr>>16;rc.require(not mode or stat.S_IFMT(mode)in[0,stat.S_IFREG],'Nonregular archive member')
                    rc.require(0<=i.file_size<=128*rc.M,'Referenced member budget')
            except BaseException:z.close();raise
            self.opened[name]=z
        return self.opened[name]
    def read(self,e):
        rc.require(isinstance(e,dict)and all(k in e for k in['archive','entry','bytes','sha256']),'Incomplete payload reference');rc.relative(e['entry']);rc.integer(e['bytes'],128*rc.M);rc.require(isinstance(e['sha256'],str)and len(e['sha256'])==64 and all(c in'0123456789abcdef'for c in e['sha256']),'Invalid payload digest')
        z=self.archive(e['archive']);i=z.getinfo(e['entry']);rc.require(i.file_size==e['bytes'],'Referenced size differs')
        with z.open(i)as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and f.read(1)==b'','Referenced size grew')
        rc.require(sha(data)==e['sha256'],'Referenced digest differs');return data
    def close(self):
        try:
            for z in self.opened.values():z.close()
        finally:self.opened.clear()
        for name,r in self.archives.items():
            p=rc.file_path(self.store,name);rc.require(p.stat().st_size==r['bytes']and rc.digest_file(p)==r['sha256'],'Archive changed during reference read')
    def __enter__(self):return self
    def __exit__(self,*args):self.close()

def validate_manifest(manifest):
    rc.keys(manifest,'schema roots files archives');rc.require(type(manifest['schema'])is int and manifest['schema']==1,'Unsupported reference schema');roots=manifest['roots'];files=manifest['files']
    rc.require(isinstance(roots,list)and 0<len(roots)<=32 and len(set(roots))==len(roots),'Invalid roots')
    for root in roots:rc.relative(root);rc.require('/'not in root,'Root must be one relative component')
    rc.require(isinstance(files,list)and len(files)<=50000,'File count budget');seen=set();total=0
    for e in files:
        rc.keys(e,'root path bytes sha256 mode mtimeNS archive entry');rc.require(e['root']in roots,'Unknown root');rc.relative(e['path']);key=(e['root'],e['path']);rc.require(key not in seen,'Duplicate restored path');seen.add(key)
        rc.integer(e['bytes'],128*rc.M);rc.integer(e['mode'],0o777);rc.require(e['mode']&0o600==0o600,'Restored file needs owner read/write');rc.require(type(e['mtimeNS'])is int and e['mtimeNS']>=0,'Invalid timestamp');total+=e['bytes'];rc.require(total<=1024*rc.M,'Aggregate rehydration budget')
    for root,name in seen:
        p=pathlib.PurePosixPath(name)
        for parent in p.parents:
            if str(parent)!='.':rc.require((root,parent.as_posix())not in seen,'File/directory path conflict')
    return total

def restore(store,manifest,destination):
    total=validate_manifest(manifest);destination=pathlib.Path(destination).absolute();rc.require(not destination.exists()and not destination.is_symlink(),'Exclusive fresh restore required')
    rc.require(destination.parent.is_dir()and destination.parent.resolve(strict=True)==destination.parent,'Restore parent must exist without symlink aliases')
    # Full closure validation first; missing/CRC-invalid refs never create output.
    with Reader(store,manifest['archives'])as reader:
        for name in reader.archives:reader.archive(name)
        for e in manifest['files']:reader.read(e)
        destination.mkdir()
        for e in manifest['files']:
            data=reader.read(e);target=destination/e['root']/rc.relative(e['path']);target.parent.mkdir(parents=True,exist_ok=True)
            with os.fdopen(os.open(target,os.O_WRONLY|os.O_CREAT|os.O_EXCL,e['mode']),'wb')as f:f.write(data)
            os.utime(target,ns=(e['mtimeNS'],e['mtimeNS']));s=target.lstat();rc.require(stat.S_ISREG(s.st_mode)and s.st_size==e['bytes']and rc.digest_file(target)==e['sha256']and s.st_mtime_ns==e['mtimeNS']and stat.S_IMODE(s.st_mode)&0o700==e['mode']&0o700,'Actual restored bytes/owner mode/time differ')
    return {'passed':True,'filesActuallyRehydrated':len(manifest['files']),'rawBytes':total,'archivesVerified':len(manifest['archives']),'allOriginalBytesSizesSHA256CRCsVerified':True,'allOriginalMtimeAndOwnerRWXVerified':True,'groupOtherModesMayFollowExistingUmask':True,'allHandlesClosed':True}
