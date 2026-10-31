#!/usr/bin/env python3
"""Flat, content-checked recovery entry. No parent traversal or deletion.

Uses retained immutable evidence ZIPs in place, and one full current Git bundle.
Every archive and source is checked before creating an exclusive destination.
Original historical compressed container bytes are not reproduced or claimed.
"""
if not __debug__: raise RuntimeError('Optimized Python is forbidden for recovery, verification and retirement')
from pathlib import Path
import argparse,hashlib,json,os,shutil,stat,sys,tempfile,zipfile
CORE=Path(__file__).resolve().with_name('recovery_chain.py')
if CORE.is_symlink()or hashlib.sha256(CORE.read_bytes()).hexdigest()!='37614276737fb0c29f46d50e60d5dc9004ad09a37e6e8283d5a198211f3cdaee':
    raise RuntimeError('Missing/changed sealed recovery validator')
import importlib.util
_spec=importlib.util.spec_from_file_location('ofdrw_flat_sealed_core',CORE)
rc=importlib.util.module_from_spec(_spec);_spec.loader.exec_module(rc)
M=1024**2
def reference(store,path):
    return dict(path=path.relative_to(store).as_posix(),bytes=path.stat().st_size,sha256=rc.digest_file(path))
def inventory(index):
    h=hashlib.sha256()
    for n,e in sorted(index.items()):h.update((n+'\0'+str(e['bytes'])+'\0'+e['sha256']+'\n').encode())
    return h.hexdigest()
def validate(store,manifest):
    rc.keys(manifest,'schema source evidenceArchives extraArchives evidenceEntries evidenceBytes evidenceInventorySHA256')
    rc.require(type(manifest['schema'])is int and manifest['schema']==1,'Flat schema')
    source=manifest['source'];rc.source_meta(source)
    rc.require(isinstance(manifest['evidenceArchives'],list)and 0<len(manifest['evidenceArchives'])<=128,'Evidence archive count')
    rc.require(isinstance(manifest['extraArchives'],list),'Flat extras must be a list')
    all_refs=manifest['evidenceArchives']+manifest['extraArchives']
    rc.require(len(all_refs)<=128,'Flat closure count')
    registry={}
    for e in all_refs:
        rc.ref(e,512*M);rc.require(e['path']not in registry,'Duplicate flat archive');registry[e['path']]=e
    seen=set();index={};total=0;physical={};reference_manifests=[]
    for e in all_refs:
        rc.ref(e,512*M);rc.require(e['path']not in seen,'Duplicate flat archive');seen.add(e['path'])
        p=rc.file_path(store,e['path']);rc.require(p.stat().st_size==e['bytes']and rc.digest_file(p)==e['sha256'],'Missing/corrupt flat archive')
        part,raw=rc.zip_index(p);physical[e['path']]=part
        # Reference manifests are physical evidence too: close their declared
        # and actual whole-file/raw-slice archive dependencies, not merely ZIPs.
        with zipfile.ZipFile(p)as z:
            for name in part:
                if not name.endswith('/reference-manifest.json'):continue
                rc.require(part[name]['bytes']<=16*M,'Reference manifest byte budget')
                m=json.loads(z.read(name),object_pairs_hook=rc.no_duplicates)
                rc.require(isinstance(m,dict)and type(m.get('schema'))is int and m['schema']in[1,2]and isinstance(m.get('archives'),list)and isinstance(m.get('files'),list),'Reference manifest shape')
                rc.require(len(m['archives'])<=128 and len(m['files'])<=50000,'Reference closure budget')
                for declared in m['archives']:
                    rc.ref(declared,512*M)
                    rc.require(declared['path']in registry and registry[declared['path']]==declared,'Omitted/conflicting reference archive')
                reference_manifests.append(m)
        if e in manifest['evidenceArchives']:
            rc.require(not set(index)&set(part),'Evidence overwrite');index.update(part);total+=raw
            rc.require(len(index)<=rc.MAX_ENTRIES and total<=rc.MAX_UNPACKED,'Aggregate flat evidence budget')
    def check_refs(value,depth=0):
        rc.require(depth<=16,'Reference nesting budget')
        if isinstance(value,dict):
            if 'archive'in value:
                name=value['archive'];entry=value.get('entry','')
                rc.require(isinstance(name,str)and name in registry,'Missing whole/slice archive dependency');rc.relative(entry)
                actual=physical[name].get(entry)
                rc.require(actual is not None and value.get('bytes')==actual['bytes']and value.get('sha256')==actual['sha256'],'Missing/conflicting whole/slice base entry')
            for child in value.values():check_refs(child,depth+1)
        elif isinstance(value,list):
            rc.require(len(value)<=50000,'Reference node list budget')
            for child in value:check_refs(child,depth+1)
    for m in reference_manifests:check_refs(m['files'])
    rc.path_closure(index)
    rc.require(type(manifest['evidenceEntries'])is int and len(index)==manifest['evidenceEntries'],'Flat count')
    rc.require(type(manifest['evidenceBytes'])is int and total==manifest['evidenceBytes'],'Flat bytes')
    rc.require(inventory(index)==manifest['evidenceInventorySHA256'],'Flat inventory')
    b=rc.file_path(store,source['file']['path']);rc.require(b.stat().st_size==source['file']['bytes']and rc.digest_file(b)==source['file']['sha256'],'Source bundle missing/corrupt')
    return index
def source_check(project,source):
    rc.require(rc.git(['rev-parse','HEAD'],project).decode().strip()==source['commit'],'Source HEAD')
    rc.require(rc.git(['rev-parse','HEAD^{tree}'],project).decode().strip()==source['tree'],'Source tree')
    rows=rc.git(['ls-tree','-rz','--long',source['commit']],project).split(b'\0');count=total=0
    for row in filter(None,rows):
        header,name=row.split(b'\t',1);mode,kind,oid,size=header.split();n=name.decode();rc.relative(n)
        rc.require(kind==b'blob'and mode in[b'100644',b'100755']and n.split('/')[0].casefold()!='artifacts'and all(v.casefold()!='.gitmodules'for v in n.split('/')),'Nonregular source')
        size=rc.integer(int(size),64*M);count+=1;total+=size;rc.require(count<=10000 and total<=512*M,'Source budget')
        p=rc.file_path(project,n);data=p.read_bytes();rc.require(len(data)==size and hashlib.sha1(b'blob '+str(size).encode()+b'\0'+data).hexdigest().encode()==oid,'Source raw blob')
    rc.require(count==source['trackedFiles']and not rc.git(['status','--porcelain'],project),'Source count/dirty')
    return count,total
def restore(store,manifest,output):
    store=Path(store).resolve(strict=True);output=Path(output).absolute()
    rc.require(not output.exists()and not output.is_symlink(),'Exclusive fresh flat output')
    rc.require(output.parent.is_dir()and output.parent.resolve(strict=True)==output.parent,'Flat output parent')
    index=validate(store,manifest)
    # Account actual 4KiB blocks, directory creation, Git/build/runtime work and reserve.
    dirs=set()
    for n in index:dirs.update(str(p)for p in Path(n).parents if str(p)!='.')
    allocation=sum(((v['bytes']+4095)//4096)*4096 for v in index.values())+len(dirs)*4096
    required=allocation+512*M+128*M+16*M
    rc.require(shutil.disk_usage(output.parent).free>required,'Flat recovery peak/reserve budget')
    source=manifest['source'];bundle=rc.file_path(store,source['file']['path'])
    # Invalid Git payload/HEAD/tree/blobs must fail before exclusive output exists.
    with tempfile.TemporaryDirectory(prefix='.flat-source-preflight-',dir=output.parent)as preflight:
        checked=Path(preflight)/'project'
        rc.git(['clone','--no-local','--no-hardlinks','--no-recurse-submodules','--no-checkout',bundle,checked])
        rc.git(['checkout','--detach',source['commit']],checked);rc.git(['fsck','--full'],checked)
        count,raw=source_check(checked,source)
        rc.require(rc.digest_file(bundle)==source['file']['sha256'],'Source changed during Git preflight')
        rc.require(not output.exists()and not output.is_symlink()and output.parent.resolve(strict=True)==output.parent,'Output changed during preflight')
        output.mkdir();project=output/'project';checked.rename(project)
    evidence=project/'artifacts/samples';evidence.mkdir(parents=True)
    for e in manifest['evidenceArchives']:
        archive=rc.file_path(store,e['path']);rc.require(rc.digest_file(archive)==e['sha256'],'Archive changed before materialization')
        with zipfile.ZipFile(archive)as z:
            for info in z.infolist():
                target=evidence/rc.relative(info.filename);target.parent.mkdir(parents=True,exist_ok=True)
                got=0;h=hashlib.sha256()
                with z.open(info)as f,target.open('xb')as out:
                    for chunk in iter(lambda:f.read(M),b''):
                        got+=len(chunk);rc.require(got<=info.file_size,'Growing ZIP entry');out.write(chunk);h.update(chunk)
                rc.require(got==index[info.filename]['bytes']and h.hexdigest()==index[info.filename]['sha256'],'Materialized bytes differ')
                rc.require(shutil.disk_usage(output).free>128*M,'Flat persistent reserve crossed')
        rc.require(rc.digest_file(archive)==e['sha256'],'Archive changed during materialization')
    found=set()
    for p in evidence.rglob('*'):
        rc.require(not p.is_symlink(),'Evidence symlink')
        if p.is_file():
            n=p.relative_to(evidence).as_posix();rc.require(n in index and p.stat().st_size==index[n]['bytes']and rc.digest_file(p)==index[n]['sha256'],'Actual physical inventory differs');found.add(n)
    rc.require(found==set(index),'Missing/extra physical evidence')
    # All input handles are closed. Recheck compressed source and archives after reads.
    validate(store,manifest)
    with zipfile.ZipFile(rc.file_path(store,manifest['evidenceArchives'][0]['path']))as baseline:baseline_count=len(baseline.infolist())
    report=dict(integrityVerified=True,baselineEvidenceEntries=baseline_count,runtimeRegressionExecuted=False,method='Fresh full flat restore; no old outer tar, intermediate source bundle or parent descriptor required',commit=source['commit'],tree=source['tree'],trackedFiles=count,sourceBytes=raw,evidenceEntries=len(index),evidenceBytes=sum(v['bytes']for v in index.values()),evidenceInventorySHA256=inventory(index),allSourceBlobsAndPhysicalEvidenceActuallyRehashed=True,evidenceArchiveCount=len(manifest['evidenceArchives']),extraArchiveCount=len(manifest['extraArchives']),allHandlesClosed=True,persistentRecoveryPeakBudgetBytes=required,output=str(output),SDKInvoked=False)
    (output/'restore-report.json').write_text(json.dumps(report,indent=2)+'\n')
    return report
def main():
    p=argparse.ArgumentParser();p.add_argument('--store',type=Path,required=True);p.add_argument('--manifest',type=Path,required=True);p.add_argument('--output',type=Path);a=p.parse_args();m=rc.read_json(a.manifest)
    if a.output:print(json.dumps(restore(a.store,m,a.output)))
    else:print(json.dumps({'passed':True,'entries':len(validate(a.store,m)),'noOutputCreated':True}))
if __name__=='__main__':main()
