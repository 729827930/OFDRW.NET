#!/usr/bin/env python3
"""Preserve actual partial annotation composition evidence plus every prior sample ZIP payload hash.
No network, service writes, binary dependencies, or artificial visual-pass promotion.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir','java-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();java=pathlib.Path(a.java_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();r=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());jr=json.loads((java/'acceptance.json').read_text());assert r['functionalPassed']and not r['visualPassed']and not r['passed'];assert rr['functionalChecksPassed']and not rr['passed'];assert not jr['passed']and all(v['byteExactToOriginalJavaSourceRotation']for v in jr['annotationOnlyZeroOriginRotations'].values());target=root/'artifacts/samples/increment-20';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(src,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dest);files.append(dest)
# Byte-identical repeat OFD and derived body-control OFDs duplicate fonts unnecessarily.
for f in sorted(work.iterdir()):
 if f.is_file()and f.suffix in ['.ofd','.pdf','.png','.json']and not f.name.startswith('repeat-')and '-body.'not in f.name:keep(f,f.name)
keep(rich/'acceptance.json','rich-acceptance.json')
for directory,prefix in [(ind,'independent'),(java,'original-java')]:
 for f in sorted(directory.rglob('*')):
  rel=f.relative_to(directory)
  if not f.is_file()or any(v in ['bin','obj','classes','lib','cache','home','tmp','test-assets','empty-path','initial-probe','final-probe']for v in rel.parts):continue
  if f.suffix in ['.cs','.csproj','.java','.py','.json','.xml','.log','.ofd','.pdf','.png']and f.stat().st_size<=2*1024*1024:keep(f,prefix+'/'+rel.as_posix())
base=root/'artifacts/local-increment-20'
for f,name in [(base/'composition/acceptance.json','diagnostics/initial-composition-failure.json'),(base/'composition/alpha-diagnosis.json','diagnostics/alpha-diagnosis.json'),(base/'diagnose-alpha.py','diagnostics/diagnose-alpha.py'),(base/'awt.py','original-java/reproduce-awt.py'),(base/'awt-body.py','original-java/reproduce-body-controls.py'),(base/'annotated-page-regression/acceptance.json','annotated-page-regression.json'),(base/'packaged-verified/acceptance.json','publish-acceptance.json')]:keep(f,name)
for n in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/n,'licenses/'+n)
for f,name in [(root/'LICENSE','licenses/CODE-MIT-LICENSE'),(root/'samples/documents/annotation-composition/README.md','README.md'),(root/'samples/documents/annotation-composition/manifest.json','public-sample-manifest.json'),(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json'),(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256'),(base/'readme-repro.json','readme-repro.json')]:keep(f,name)
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-20; final commit in outer recovery receipt','scope':r['scope'],'annotationCompositionFunctionalPassed':True,'annotationCompositionVisualPassed':False,'cairoComposedMaxChannel':r['pixels']['composed-1-pdftocairo']['maxChannelError'],'cairoTolerance':1,'richVisualAcceptancePassed':False,'additionalNativeAllByteExact':False,'originalJavaAwtFullRotationPassed':False,'annotationOnlyZeroOriginJavaRotationExact':True,'noNewRuntimeOrTestDependency':True,'libraryAttempted':False,'libraryFileIds':[],'files':[{'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(files)]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 pth=pathlib.PurePosixPath(n);assert not pth.is_absolute()and'..'not in pth.parts and'\\'not in n and pth.parts[0]in ['licenses',*[f'increment-{i:02}'for i in range(5,21)]]
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-20/')}
for f in files:old['increment-20/'+f.relative_to(target).as_posix()]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-20/'+f['path'])).hexdigest()==f['sha256']
tmp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'allVisualAcceptancePassed':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
