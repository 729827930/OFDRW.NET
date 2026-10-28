#!/usr/bin/env python3
"""Preserve actual plain text annotation proofs, repaired aggregate-output counterexamples and every historical payload."""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--work-dir',required=True);p.add_argument('--independent-dir',required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();base=work.parent;r=json.loads((work/'acceptance.json').read_text());assert r['functionalChecksPassed']and r['passed']and r['textVisualChecksPassed']and not r['fullLibraryVisualAcceptancePassed'];target=root/'artifacts/samples/increment-23';target.mkdir(parents=True,exist_ok=True);files={}
def keep(src,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dest);files[name]=dest
for f in sorted(work.rglob('*')):
 rel=f.relative_to(work)
 if f.is_file()and not any(v in ['empty-path','java-classes','java-home']for v in rel.parts)and f.suffix in ['.ofd','.pdf','.png','.json']:keep(f,rel.as_posix())
for f in sorted(base.iterdir()):
 if f.name in ['preservation-result.json','github-delivery.json','source-archive-verification.json','delivery-scan.json','recovery.log','commit.log','push.log','github-clone.log','fetch-tracking.log']:continue
 if f.is_file()and f.suffix in ['.py','.json','.log','.xml']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for name in ['annotations','annotated_pages','annotation_composition','image_annotations','multicode','edit','text_edit','appearance','composition','objects','rich']:
 f=base/(name+'-regression-final')/'acceptance.json'
 if f.is_file():keep(f,'regressions/'+name+'.json')
for f in sorted((base/'closure-cli').glob('*')):
 if f.is_file()and f.suffix in ['.json','.ofd']:keep(f,'closure-cli/'+f.name)
for f in sorted(ind.rglob('*')):
 rel=f.relative_to(ind)
 if not f.is_file()or any(v in ['bin','obj','test-assets','suite-assets','cache','classes','lib','empty-path','home','tmp','java-home','java-classes']for v in rel.parts):continue
 if f.suffix in ['.cs','.csproj','.rsp','.py','.java','.xml','.json','.log','.ofd','.pdf','.png','.ttf','.otf']and f.stat().st_size<=2*1024*1024:keep(f,'independent/'+rel.as_posix())
for f,name in [(base/'packaged-verified/tests.xml','tests.xml'),(base/'packaged-verified/acceptance.json','publish-acceptance.json'),(base/'tests-initial3.xml','diagnostics/initial-node-test-threshold-failure.xml'),(base/'packaged-initial-home-failure/acceptance.json','diagnostics/initial-sdk-home-failure.json'),(root/'samples/documents/text-annotations/README.md','README.md'),(root/'samples/documents/text-annotations/manifest.json','public-sample-manifest.json'),(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json'),(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256'),(root/'LICENSE','licenses/CODE-MIT-LICENSE')]:keep(f,name)
for n in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/n,'licenses/'+n)
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment23 plain text Watermark and aggregate output repair; final SHA in outer recovery receipt','functionalChecksPassed':True,'textSliceVisualChecksPassed':True,'fullLibraryVisualAcceptancePassed':False,'aggregateOutputClosureFixed':True,'originalCairoSplashTtfJavaFailuresRetained':True,'noNewDependencyOrLibraryRetry':True,'files':[{'path':name,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for name,f in sorted(files.items())]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json';archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 q=pathlib.PurePosixPath(n);assert not q.is_absolute()and'..'not in q.parts and'\\'not in n and q.parts[0]in ['licenses',*[f'increment-{i:02}'for i in range(5,24)]]
prior={n:hashlib.sha256(data).hexdigest()for n,data in old.items()if not n.startswith('increment-23/')}
for name,f in files.items():old['increment-23/'+name]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-23/'+f['path'])).hexdigest()==f['sha256']
tmp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'functionalPassed':True,'textVisualPassed':True,'fullLibraryVisualPassed':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
