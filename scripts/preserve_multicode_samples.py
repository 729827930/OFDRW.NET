#!/usr/bin/env python3
"""Persist owned/OFL actual measured-text files, retaining every older ZIP payload.
No network, service upload, test installation or unrelated project access.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();report=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());assert report['passed']and len(report['checks'])==32 and all(c['passed']for c in report['checks']);assert rr['functionalChecksPassed']and not rr['passed']and rr['unresolvedVisualDiagnostics'];target=root/'artifacts/samples/increment-17';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files.append(dest)
for name in ['source.ofd','edited.json','edited.ofd','edited.pdf','edited-1-native.png','edited-1-pdftocairo.png','edited-1-pdftoppm.png','edited-2-native.png','edited-2-pdftocairo.png','edited-2-pdftoppm.png','freetype-reference.png','empty.json','empty.ofd','empty.pdf']:
 keep(work/name,name)
keep(work/'acceptance.json','acceptance.json');keep(rich/'acceptance.json','rich-acceptance.json')
for name in ['proposal-review.json','api-checks.json','geometry-pdf-checks.json','anchor-expectations.json','prepare_inputs.py','geometry_pdf_checks.py','anchors-source.ofd','anchors-edited.ofd','anchors-edited.pdf','anchors-reference.ofd','anchors-reference.pdf','anchors-reference-native.png','anchors-reference-pdftocairo.png','anchors-reference-pdftoppm.png','anchors-baseline-edited.ofd','anchors-baseline-edited.pdf','anchors-baseline-edited-native.png','anchors-baseline-edited-pdftocairo.png','anchors-baseline-edited-pdftoppm.png','anchors-reopened.ofd','geometry-pdf-initial-header-assumption.log']:
 keep(ind/name,'independent/'+name)
for i in range(5):keep(ind/f'negative-{i}.json',f'independent/negative-{i}.json')
for path in sorted((ind/'harness').glob('*')):
 if path.suffix in['.cs','.csproj']:keep(path,'independent/harness/'+path.name)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'artifacts/recovery-manifest.json','previous-recovery-manifest.json');keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','previous-recovery-tar.sha256')
for name in ['readme-repro.json']:keep(root/'artifacts/local-increment-17'/name,name)
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-17; exact final commit in outer recovery receipt','scope':'owned/OFL exact-count multiTextCode replacement actual OFD/PDF/PNG plus strict script and metric-scope proof; tracked public samples additionally exist in source history. Empty/hide/edit not redaction; no fullport/platform/signature claim','textAcceptancePassed':True,'richVisualAcceptancePassed':False,'additionalNativeAllByteExact':False,'libraryAttempted':False,'libraryFileIds':[],'files':[{'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(files)]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n and path.parts[0]in['licenses',*[f'increment-{i:02}'for i in range(5,18)]]
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-17/')}
for f in files:old['increment-17/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-17/'+f['path'])).hexdigest()==f['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualPassed':False,'nativeAllByteExact':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
