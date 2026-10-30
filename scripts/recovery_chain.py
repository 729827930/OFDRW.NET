#!/usr/bin/env python3
"""Local baseline + append-only evidence recovery. Hash integrity is not authenticity.
Never executes a build, hook, submodule, network operation or project program.
"""
from __future__ import annotations
import argparse,contextlib,gzip,hashlib,json,os,pathlib,re,stat,struct,subprocess,tarfile,tempfile,zipfile,selectors,time

M=1024*1024
BASE_MEMBERS={'OFDRW.NET.bundle','OFDRW.NET.samples.zip','recovery-manifest.json','recovery-verification.json','RECOVERY.txt'}
MAX_METADATA=2*M
MAX_DEPTH=64
MAX_COMPONENTS=1024*M
MAX_ENTRIES=32768
MAX_UNPACKED=2*1024*M

class RecoveryError(ValueError): pass

def require(ok,message):
    if not ok: raise RecoveryError(message)

def integer(value,maximum):
    require(type(value)is int and 0<=value<=maximum,'Invalid bounded integer')
    return value

def keys(value,names):
    require(type(value)is dict and set(value)==set(names.split()),'Unknown or missing recovery fields')

def relative(value):
    require(type(value)is str and 0<len(value.encode('utf-8'))<=1024,'Invalid relative path length')
    require('\\'not in value and ':'not in value and not any(ord(c)<32 or ord(c)==127 for c in value),'Unsafe recovery path')
    parts=value.split('/')
    require(len(parts)<=64,'Recovery path depth exceeded')
    require(all(p not in['','.','..'] and p.casefold()!='.git' for p in parts),'Unsafe recovery path component')
    require(not value.startswith('/'),'Absolute recovery path')
    return pathlib.PurePosixPath(value)

def file_path(store,value):
    p=store
    for part in relative(value).parts:
        p=p/part
        require(not p.is_symlink(),'Symbolic link in recovery component path')
    require(p.is_file(),'Missing recovery component: '+value)
    require(stat.S_ISREG(p.stat().st_mode),'Recovery component is not a regular file')
    return p

def digest_file(p,maximum=512*M):
    size=p.stat().st_size;require(size<=maximum,'Hash input byte budget exceeded');h=hashlib.sha256();got=0
    flags=os.O_RDONLY|getattr(os,'O_NOFOLLOW',0)|getattr(os,'O_NONBLOCK',0)
    with os.fdopen(os.open(p,flags),'rb')as f:
        require(stat.S_ISREG(os.fstat(f.fileno()).st_mode),'Hash input is not a regular file')
        for chunk in iter(lambda:f.read(M),b''):
            got+=len(chunk);require(got<=size,'Hash input grew during read');h.update(chunk)
    require(got==size,'Hash input changed size during read')
    return h.hexdigest()

def digest(value):
    require(type(value)is str and re.fullmatch('[0-9a-f]{64}',value)is not None,'Invalid SHA256')
    return value

def ref(value,maximum):
    keys(value,'path bytes sha256');relative(value['path']);integer(value['bytes'],maximum);digest(value['sha256'])
    return value

def no_duplicates(pairs):
    out={}
    for k,v in pairs:
        require(k not in out,'Duplicate JSON property');out[k]=v
    return out

def read_json(p):
    require(p.stat().st_size<=MAX_METADATA,'Recovery metadata exceeds2MiB')
    try:
        with p.open('rb')as f:raw=f.read(MAX_METADATA+1)
        require(len(raw)<=MAX_METADATA,'Recovery metadata grew beyond limit')
        return json.loads(raw,object_pairs_hook=no_duplicates,parse_constant=lambda _:(_ for _ in()).throw(RecoveryError('Nonfinite JSON number')))
    except (UnicodeError,json.JSONDecodeError)as e:raise RecoveryError('Invalid recovery JSON')from e

class BoundedTarInfo(tarfile.TarInfo):
    def _proc_member(self,archive):
        require(self.type in[tarfile.REGTYPE,tarfile.AREGTYPE,tarfile.XHDTYPE],'Unsupported baseline tar record')
        require(self.size<=(4096 if self.type==tarfile.XHDTYPE else 512*M),'Tar member/extended header budget exceeded before processing')
        return super()._proc_member(archive)
    def _apply_pax_info(self,headers,encoding,errors):
        require(set(headers)<={'mtime','atime','ctime'},'Unsupported tar PAX override')
        return super()._apply_pax_info(headers,encoding,errors)

class ExpandedReader:
    def __init__(self,file):self.file=file;self.count=0
    def read(self,n=-1):
        require(0<=n<=64*M,'Unbounded tar read rejected')
        value=self.file.read(n);self.count+=len(value);require(self.count<=640*M,'Baseline expanded stream budget exceeded');return value

def source_meta(s,baseline=False):
    keys(s,'commit tree trackedFiles'if baseline else'file commit tree trackedFiles')
    for k in ['commit','tree']:require(type(s[k])is str and re.fullmatch('[0-9a-f]{40}',s[k])is not None,'Invalid Git identity')
    integer(s['trackedFiles'],10000)
    if not baseline:ref(s['file'],64*M)

def load_chain(store,checkpoint):
    chain=[];seen=set();path=checkpoint;expected=None;compressed=0
    for _ in range(MAX_DEPTH):
        require(path not in seen,'Recovery parent cycle');seen.add(path);p=file_path(store,path)
        if expected:
            require(p.stat().st_size==expected['bytes'] and digest_file(p,expected['bytes'])==expected['sha256'],'Parent descriptor hash/size mismatch')
        d=read_json(p);require(type(d)is dict,'Recovery descriptor must be an object');require(type(d.get('schema'))is int and d['schema']==1,'Unsupported recovery schema')
        require(type(d.get('id'))is str and re.fullmatch('[a-z0-9][a-z0-9_-]{0,63}',d['id'])is not None,'Invalid checkpoint ID')
        if d.get('kind')=='baseline':
            keys(d,'schema kind id archive members source sampleEntries');ref(d['archive'],512*M);source_meta(d['source'],True)
            require(type(d['members'])is dict and set(d['members'])==BASE_MEMBERS,'Baseline member closure mismatch')
            for name,v in d['members'].items():
                keys(v,'bytes sha256');integer(v['bytes'],512*M if name.endswith('.zip') else 64*M);digest(v['sha256'])
            integer(d['sampleEntries'],MAX_ENTRIES);compressed+=d['archive']['bytes'];chain.append((path,d));break
        require(d.get('kind')=='increment','Unknown checkpoint kind')
        keys(d,'schema kind id parent source evidence');ref(d['parent'],MAX_METADATA);source_meta(d['source'])
        keys(d['evidence'],'file entries');ref(d['evidence']['file'],32*M)
        entries=d['evidence']['entries'];require(type(entries)is list and 0<len(entries)<=2048,'Invalid incremental entry count')
        names=set()
        for e in entries:
            keys(e,'path bytes sha256');relative(e['path']);require(e['path'].startswith(d['id']+'/'),'Evidence outside checkpoint namespace')
            integer(e['bytes'],64*M);digest(e['sha256']);require(e['path']not in names,'Duplicate evidence declaration');names.add(e['path'])
        compressed+=d['source']['file']['bytes']+d['evidence']['file']['bytes']
        require(compressed<=MAX_COMPONENTS,'Recovery component aggregate budget exceeded')
        chain.append((path,d));path=d['parent']['path'];expected=d['parent']
    else:raise RecoveryError('Recovery parent depth exceeded')
    require(compressed<=MAX_COMPONENTS,'Recovery component aggregate budget exceeded')
    chain.reverse();require(len({d['id']for _,d in chain})==len(chain),'Duplicate checkpoint identity')
    return chain

def checked_copy(store,r,target):
    p=file_path(store,r['path']);require(p.stat().st_size==r['bytes'],'Component size mismatch: '+r['path']);h=hashlib.sha256();count=0
    flags=os.O_RDONLY|getattr(os,'O_NOFOLLOW',0)|getattr(os,'O_NONBLOCK',0)
    with os.fdopen(os.open(p,flags),'rb')as f,target.open('xb')as out:
        require(stat.S_ISREG(os.fstat(f.fileno()).st_mode),'Nonregular recovery component')
        for chunk in iter(lambda:f.read(M),b''):
            count+=len(chunk);require(count<=r['bytes'],'Component grew during read');h.update(chunk);out.write(chunk)
    require(count==r['bytes']and h.hexdigest()==r['sha256'],'Component hash mismatch: '+r['path'])

def source_snapshot(store,r,target,cache):
    """Reuse only an already verified private snapshot, rechecking every input.
    A checkpoint can reference an identical full source bundle more than once.
    The path, length and hash must all agree; neither cache nor store may change.
    """
    key=(r['path'],r['bytes'],r['sha256'])
    if key in cache:
        original=file_path(store,r['path']);saved=cache[key]
        require(original.stat().st_size==r['bytes']and digest_file(original,r['bytes'])==r['sha256'],'Repeated source component changed')
        require(not saved.is_symlink()and saved.is_file()and saved.stat().st_size==r['bytes']and digest_file(saved,r['bytes'])==r['sha256'],'Private source snapshot changed')
        return saved,False
    checked_copy(store,r,target)
    cache[key]=target
    return target,True

def preflight_zip(p):
    size=p.stat().st_size
    with p.open('rb')as f:f.seek(max(0,size-65557));tail=f.read()
    offset=tail.rfind(b'PK\x05\x06');require(offset>=0 and len(tail)-offset>=22,'Missing ZIP directory')
    _,disk,cd_disk,on_disk,count,cd_bytes,cd_at,comment=struct.unpack_from('<4s4H2LH',tail,offset)
    require(offset+22+comment==len(tail),'Ambiguous ZIP end record')
    require(disk==cd_disk==0 and on_disk==count and count!=65535,'Unsupported ZIP64/multidisk directory')
    require(count<=MAX_ENTRIES and cd_bytes<=16*M,'ZIP directory budget exceeded before materialization')
    require(cd_at+cd_bytes==size-len(tail)+offset,'ZIP directory extent mismatch')
    return count

def zip_index(p,declared=None):
    count=preflight_zip(p);index={};total=0
    with zipfile.ZipFile(p)as z:
        require(len(z.infolist())==count,'ZIP directory count mismatch')
        for i in z.infolist():
            relative(i.filename);mode=i.external_attr>>16
            require(not i.is_dir()and stat.S_IFMT(mode)in[0,stat.S_IFREG],'Nonregular ZIP entry')
            require(not(i.flag_bits&1)and i.compress_type in[zipfile.ZIP_STORED,zipfile.ZIP_DEFLATED],'Encrypted/unsupported ZIP member')
            require(i.filename not in index,'Duplicate ZIP entry')
            integer(i.file_size,64*M);total+=i.file_size;require(total<=MAX_UNPACKED,'ZIP expanded byte budget exceeded')
            h=hashlib.sha256();got=0
            with z.open(i)as f:
                for chunk in iter(lambda:f.read(M),b''):
                    got+=len(chunk);require(got<=i.file_size,'ZIP member exceeds declared size');h.update(chunk)
            require(got==i.file_size,'Truncated ZIP member');index[i.filename]={'bytes':got,'sha256':h.hexdigest()}
    path_closure(index)
    if declared is not None:
        expected={e['path']:{'bytes':e['bytes'],'sha256':e['sha256']}for e in declared}
        require(index==expected,'Incremental ZIP declaration/payload closure mismatch')
    return index,total

def path_closure(names):
    names=set(names)
    for name in names:
        parts=relative(name).parts
        require(not any('/'.join(parts[:i])in names for i in range(1,len(parts))),'Evidence file/directory prefix conflict')

def git(args,cwd=None):
    env={k:v for k,v in os.environ.items()if not k.startswith('GIT_')}
    env.update(GIT_CONFIG_NOSYSTEM='1',GIT_CONFIG_GLOBAL='/dev/null',GIT_TERMINAL_PROMPT='0',GIT_OPTIONAL_LOCKS='0')
    config=['-c','core.hooksPath=/dev/null','-c','core.autocrlf=false','-c','protocol.allow=never','-c','protocol.file.allow=always','-c','protocol.ext.allow=never','-c','protocol.http.allow=never','-c','protocol.https.allow=never','-c','protocol.ssh.allow=never']
    out=bytearray();err=bytearray();started=time.monotonic()
    with subprocess.Popen(['git',*config,*map(str,args)],cwd=cwd,env=env,stdout=subprocess.PIPE,stderr=subprocess.PIPE)as p:
        try:
            with selectors.DefaultSelector()as selection:
                selection.register(p.stdout,selectors.EVENT_READ,out);selection.register(p.stderr,selectors.EVENT_READ,err)
                while selection.get_map():
                    require(time.monotonic()-started<120,'Local Git recovery timeout')
                    for item,_ in selection.select(.25):
                        chunk=os.read(item.fileobj.fileno(),65536)
                        if not chunk:selection.unregister(item.fileobj);continue
                        require(len(out)+len(err)+len(chunk)<=16*M,'Local Git output budget exceeded')
                        item.data.extend(chunk)
            p.wait(timeout=max(1,120-(time.monotonic()-started)))
        except BaseException:
            p.kill();p.wait();raise
        require(p.returncode==0,'Local Git recovery verification failed: '+err.decode('utf-8','replace')[:2048])
    return bytes(out)

def restore(store,checkpoint,output=None,scratch_root=None):
    store=pathlib.Path(store).resolve(strict=True);require(store.is_dir(),'Missing recovery store');relative(checkpoint)
    chain=load_chain(store,checkpoint)
    if output is not None:
        output=pathlib.Path(output).absolute();require(not output.exists()and not output.is_symlink(),'Recovery output already exists')
        require(output.parent.is_dir(),'Recovery output parent must exist')
        require(output.parent.resolve()==output.parent,'Symlink in output parent')
    with tempfile.TemporaryDirectory(prefix='ofdrw-chain-',dir=scratch_root)as temporary:
        scratch=pathlib.Path(temporary);base=chain[0][1];outer=scratch/'baseline.tar.gz';checked_copy(store,base['archive'],outer)
        found=set();total=0
        with gzip.open(outer,'rb')as gz,tarfile.open(fileobj=ExpandedReader(gz),mode='r|',tarinfo=BoundedTarInfo)as t:
            for member in t:
                require(member.name in BASE_MEMBERS and member.name not in found,'Unexpected/duplicate baseline tar member');found.add(member.name)
                require(member.isfile()and not member.issparse()and not member.linkname,'Nonregular baseline tar member')
                require(set(member.pax_headers)<= {'mtime','atime','ctime'},'Unsupported tar PAX override')
                expected=base['members'][member.name];require(member.size==expected['bytes'],'Baseline member size mismatch')
                total+=member.size;require(total<=640*M,'Baseline expanded budget exceeded')
                h=hashlib.sha256();got=0
                with t.extractfile(member)as f,(scratch/member.name).open('xb')as out:
                    for chunk in iter(lambda:f.read(M),b''):
                        got+=len(chunk);require(got<=member.size,'Baseline member extent mismatch');h.update(chunk);out.write(chunk)
                require(got==member.size and h.hexdigest()==expected['sha256'],'Baseline member hash mismatch')
        require(found==BASE_MEMBERS,'Missing baseline tar member')
        baseline_report=read_json(scratch/'recovery-verification.json');require(baseline_report['commit']==base['source']['commit']and baseline_report['tree']==base['source']['tree']and baseline_report['trackedFiles']==base['source']['trackedFiles'],'Baseline source identity mismatch')
        index,total=zip_index(scratch/'OFDRW.NET.samples.zip');require(len(index)==base['sampleEntries'],'Baseline evidence entry count mismatch');baseline_entry_count=len(index)
        zips=[scratch/'OFDRW.NET.samples.zip'];source_bundle=scratch/'OFDRW.NET.bundle';source_cache={};source_copies=source_reuses=source_copy_bytes=source_saved_bytes=0
        for n,(_,d)in enumerate(chain[1:],1):
            source_bundle,created=source_snapshot(store,d['source']['file'],scratch/f'source-{n}.bundle',source_cache)
            if created:source_copies+=1;source_copy_bytes+=d['source']['file']['bytes']
            else:source_reuses+=1;source_saved_bytes+=d['source']['file']['bytes']
            evidence=scratch/f'evidence-{n}.zip';checked_copy(store,d['evidence']['file'],evidence)
            extra,expanded=zip_index(evidence,d['evidence']['entries']);require(not(set(index)&set(extra)),'Incremental evidence overwrites previous payload')
            require(len(index)+len(extra)<=MAX_ENTRIES and total+expanded<=MAX_UNPACKED,'Aggregate evidence budget exceeded')
            index.update(extra);path_closure(index);total+=expanded;zips.append(evidence)
        latest=chain[-1][1]['source'];project=scratch/'source-check'
        git(['clone','--no-checkout','--no-recurse-submodules',source_bundle,project]);git(['fsck','--full'],project)
        require(git(['rev-parse','HEAD'],project).decode().strip()==latest['commit'],'Source bundle HEAD mismatch')
        require(git(['rev-parse',latest['commit']+'^{tree}'],project).decode().strip()==latest['tree'],'Source tree mismatch')
        rows=git(['ls-tree','-rz','--long','--full-tree',latest['commit']],project).split(b'\0');source_count=source_bytes=0
        for row in filter(None,rows):
            header,name=row.split(b'\t',1);mode,kind,oid,length=header.split();name=name.decode('utf-8');relative(name)
            require(mode in[b'100644',b'100755']and kind==b'blob','Symlink/submodule/nonregular source tree')
            require(all(part.casefold()!='.gitmodules'for part in name.split('/'))and name.split('/')[0].casefold()!='artifacts','Unsupported source recovery path')
            source_count+=1;source_bytes+=integer(int(length),64*M)
            require(source_count<=10000 and source_bytes<=512*M,'Source tree budget exceeded')
        require(source_count==latest['trackedFiles'],'Source tracked file count mismatch')
        # All inputs and closure have been checked; an invalid store never creates output.
        if output is not None:
            output.mkdir();destination=output/'project';git(['clone','--no-checkout','--no-recurse-submodules',source_bundle,destination]);git(['checkout','--detach',latest['commit']],destination)
            evidence_root=destination/'artifacts/samples';evidence_root.mkdir(parents=True)
            for archive in zips:
                with zipfile.ZipFile(archive)as z:
                    for info in z.infolist():
                        target=evidence_root.joinpath(*relative(info.filename).parts);target.parent.mkdir(parents=True,exist_ok=True)
                        with z.open(info)as f,target.open('xb')as out:
                            for chunk in iter(lambda:f.read(M),b''):out.write(chunk)
            for name,e in index.items():
                p=evidence_root.joinpath(*relative(name).parts);require(p.stat().st_size==e['bytes']and digest_file(p)==e['sha256'],'Restored evidence byte mismatch')
            require(git(['diff','--no-ext-diff','--quiet'],destination)==b'','Restored source differs from Git tree')
        inventory=hashlib.sha256()
        for name,e in sorted(index.items()):inventory.update((name+'\0'+str(e['bytes'])+'\0'+e['sha256']+'\n').encode())
        report={'integrityVerified':True,'runtimeRegressionExecuted':False,'checkpoint':checkpoint,'layers':[{'path':p,'id':d['id'],'kind':d['kind']}for p,d in chain],'commit':latest['commit'],'tree':latest['tree'],'trackedFiles':source_count,'evidenceEntries':len(index),'baselineEvidenceEntries':baseline_entry_count,'evidenceBytes':total,'evidenceInventorySHA256':inventory.hexdigest(),'baselineArchiveSHA256':base['archive']['sha256'],'sourceTreeRegularFilesOnly':True,'SDKInvoked':False,'networkInvoked':False,'output':str(output)if output else None,'incrementSourceSnapshotsCopied':source_copies,'incrementSourceSnapshotsReused':source_reuses,'incrementSourceSnapshotCopiedBytes':source_copy_bytes,'incrementSourceSnapshotCopyBytesSaved':source_saved_bytes}
        if output is not None:(output/'restore-report.json').write_text(json.dumps(report,indent=2)+'\n')
        return report

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('action',choices=['verify','restore']);p.add_argument('--store',required=True);p.add_argument('--checkpoint',required=True);p.add_argument('--output');p.add_argument('--scratch-root');a=p.parse_args()
    if a.action=='restore':p.error('--output is required')if not a.output else None
    elif a.output:p.error('verify does not create an output')
    try:print(json.dumps(restore(a.store,a.checkpoint,a.output,a.scratch_root),ensure_ascii=False));return 0
    except (RecoveryError,OSError,ValueError,UnicodeError,EOFError,tarfile.TarError,zipfile.BadZipFile,RuntimeError,KeyError,TypeError,RecursionError,struct.error,subprocess.TimeoutExpired)as e:
        print('Recovery refused: '+str(e),file=__import__('sys').stderr);return 1
if __name__=='__main__':raise SystemExit(main())
