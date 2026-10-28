#!/usr/bin/env python3
"""Persist owned/OFL actual appearance files, retaining every older ZIP payload.
No network, service upload, test installation or unrelated project access.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();report=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());assert report['passed']and len(report['checks'])==33 and all(c['passed']for c in report['checks']);assert rr['functionalChecksPassed']and not rr['passed']and rr['unresolvedVisualDiagnostics'];target=root/'artifacts/samples/increment-15';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files.append(dest)
for name in ['source.ofd','edited.json','edited.ofd','edited.pdf','edited-native.png','pdftocairo.png','pdftoppm.png','edited-2-native.png','pdftocairo-2.png','pdftoppm-2.png','hidden.json','hidden.ofd','hidden.pdf','zero.json','zero.ofd']:
 keep(work/name,name)
keep(work/'acceptance.json','acceptance.json');keep(rich/'acceptance.json','rich-acceptance.json')
for name in ['proposal-review.json','runtime-review.json','appearance-checks.json','appearance-bounds.json','appearance-stroke-pixels.json','appearance_checks.py','appearance_stroke_pixels.py','appearance-own-source.ofd','appearance-own-plan.json','appearance-own-edited.ofd','appearance-own-edited.pdf','appearance-own-native.png','appearance-own-pdftocairo.png','appearance-own-pdftoppm.png']:
 keep(ind/name,'independent/'+name)
for path in sorted((ind/'bounds-harness').glob('*')):
 if path.suffix in['.cs','.csproj']:keep(path,'independent/bounds-harness/'+path.name)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json');keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256')
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-15; exact final commit in outer recovery receipt','scope':'owned/OFL two-page CJK palette/defaultGRAY16/inherited pens, actual RGB8 appearance edits and independent analytic pixels; visibility not redaction; no fullport/platform/signature claim','appearanceAcceptancePassed':True,'richVisualAcceptancePassed':False,'additionalNativeAllByteExact':False,'libraryAttempted':False,'libraryFileIds':[],'files':[{'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(files)]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n and path.parts[0]in['licenses',*[f'increment-{i:02}'for i in range(5,16)]]
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-15/')}
for f in files:old['increment-15/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-15/'+f['path'])).hexdigest()==f['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualPassed':False,'nativeAllByteExact':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
