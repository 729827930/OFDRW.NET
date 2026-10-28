#!/usr/bin/env python3
"""Preserve owned/OFL annotated-page evidence and every historical archive payload hash. No network or service writes."""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in['work-dir','rich-dir','independent-dir','java-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();java=pathlib.Path(a.java_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();r=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());jr=json.loads((java/'acceptance.json').read_text());assert r['passed']and len(r['checks'])==62 and all(c['passed']for c in r['checks']);assert rr['functionalChecksPassed']and not rr['passed'];assert not jr['passed']and jr['mergeAll4AndEditNonCropped3PagesSourcePixelsByteExact']and not jr['croppedNonzeroOriginViewportAgreementPassed'];target=root/'artifacts/samples/increment-19';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(src,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dest);files.append(dest)
# Equal-byte repeats and the combined-input result are already proved in the receipt; do not duplicate their font payloads.
for path in sorted(work.iterdir()):
 if path.is_file()and path.suffix in['.ofd','.pdf','.png','.json']and not path.name.startswith(('repeat-','from-multidoc')):keep(path,path.name)
keep(rich/'acceptance.json','rich-acceptance.json')
for directory,prefix in[(ind,'independent'),(java,'original-java')]:
 for path in sorted(directory.rglob('*')):
  rel=path.relative_to(directory)
  if not path.is_file()or any(v in['bin','obj','classes','lib','cache','home','tmp','test-assets','test-assets-final','empty-path']for v in rel.parts):continue
  if path.suffix in['.cs','.csproj','.java','.py','.json','.xml','.log','.ofd','.pdf','.png']and path.stat().st_size<=2*1024*1024:keep(path,prefix+'/'+rel.as_posix())
for n in['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/n,'licenses/'+n)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'samples/documents/annotated-pages/README.md','README.md');keep(root/'samples/documents/annotated-pages/manifest.json','public-sample-manifest.json');keep(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json');keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256');keep(root/'artifacts/local-increment-19/readme-repro.json','readme-repro.json');keep(root/'artifacts/local-increment-19/initial-tests.xml','initial-main-tests.xml')
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-19; final commit recorded in outer recovery receipt','scope':r['scope'],'annotatedPagesAcceptancePassed':True,'richVisualAcceptancePassed':False,'additionalNativeAllByteExact':False,'originalJavaAwtFullViewportAgreementPassed':False,'knownOriginalJavaAwtOriginFailureRetained':True,'noNewRuntimeOrTestDependency':True,'libraryAttempted':False,'libraryFileIds':[],'files':[{'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(files)]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n and path.parts[0]in['licenses',*[f'increment-{i:02}'for i in range(5,20)]]
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-19/')}
for f in files:old['increment-19/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(old.items()):z.writestr(n,v)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-19/'+f['path'])).hexdigest()==f['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualPassed':False,'nativeAllByteExact':False,'originalJavaAwtFullViewportPassed':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
