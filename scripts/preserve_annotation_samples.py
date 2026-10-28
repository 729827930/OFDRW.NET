#!/usr/bin/env python3
"""Preserve selected owned/OFL evidence while retaining every historical ZIP entry hash.
No network, credentials, deployment or Library operation.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir','awt-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();awt=pathlib.Path(a.awt_dir).resolve();report=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());assert report['passed']and len(report['checks'])==50 and all(c['passed']for c in report['checks']);assert rr['functionalChecksPassed']and not rr['passed'];target=root/'artifacts/samples/increment-18';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files.append(dest)
for path in sorted(work.iterdir()):
 if path.is_file()and path.suffix in['.ofd','.pdf','.png','.json']:keep(path,path.name)
keep(rich/'acceptance.json','rich-acceptance.json')
for path in sorted(ind.rglob('*')):
 relative=path.relative_to(ind)
 if not path.is_file()or any(v in['bin','obj','classes','lib','source','java-home','empty-path']for v in relative.parts):continue
 if (path.suffix in['.cs','.csproj','.py','.java','.json','.log','.ofd','.pdf','.png','.txt','.TXT']or'notices'in relative.parts)and path.stat().st_size<=2*1024*1024:keep(path,'independent/'+relative.as_posix())
ar=json.loads((awt/'acceptance.json').read_text());assert not ar['passed']and ar['zeroOriginPagePassed']and not ar['nonzeroOriginPagePassed']
for path in sorted(awt.rglob('*')):
 relative=path.relative_to(awt)
 if not path.is_file()or any(v in['classes','lib','home','tmp','cache']for v in relative.parts):continue
 if (path.suffix in['.py','.java','.json','.log','.ofd','.png','.txt','.xml']or'notices'in relative.parts)and path.stat().st_size<=2*1024*1024:keep(path,'original-java-awt/'+relative.as_posix())
keep(root/'artifacts/local-increment-18/canonical-encoding-equivalence.json','canonical-encoding-equivalence.json')
for name in ['initial-tests.xml','initial-tests.log','final-tests.xml','final-tests.log']:keep(root/'artifacts/local-increment-18'/name,'initial-main/'+name)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
keep(root/'samples/documents/annotations/README.md','README.md');keep(root/'samples/documents/annotations/manifest.json','public-sample-manifest.json');keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json');keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256');keep(root/'artifacts/local-increment-18/readme-repro.json','readme-repro.json')
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-18; exact final commit in outer recovery receipt','scope':report['scope'],'annotationAcceptancePassed':True,'originalJavaAwtFullTwoPageAgreementPassed':False,'originalJavaAwtZeroOriginCanonicalPassed':True,'originalJavaAwtNonzeroPhysicalOriginFailureRetained':True,'initialColorAlphaJavaFailureRetained':True,'richVisualAcceptancePassed':False,'additionalNativeAllByteExact':False,'libraryAttempted':False,'libraryFileIds':[],'files':[{'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(files)]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n and path.parts[0]in['licenses',*[f'increment-{i:02}'for i in range(5,19)]]
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-18/')}
for f in files:old['increment-18/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-18/'+f['path'])).hexdigest()==f['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualPassed':False,'nativeAllByteExact':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
