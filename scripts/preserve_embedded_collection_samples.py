#!/usr/bin/env python3
"""Append increment55 evidence while hash-preserving every prior archive entry."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda p:json.loads(p.read_text());sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
t=E.parse(b/'publish-final/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('594','0');assert read(b/'publish-final/acceptance.json')['passed'];assert read(b/'workflow-deterministic/report.json')['functionalPassed'];assert read(b/'readme-deterministic/report.json')['passed']
review=read(b/'independent/final-review.json');assert review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()};assert len(prior)==12703
out=art/'samples/increment-55';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 target=out/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,target);files[name]=target
for folder in ['workflow-attempt01','workflow-attempt02','workflow-final','workflow-delivery','workflow-deterministic','independent','research','readme-replay','readme-delivery','readme-deterministic']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(part in ['bin','obj','classes','clean','empty-path','__pycache__']for part in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.py','.sh','.log','.txt','.md','.cs','.csproj','.java']and f.stat().st_size<=4*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.py','.log','.xml','.txt']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','github-repository-confirmation.json','push-attempt.json','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['publish-verified','publish-final']:
 for name in ['tests.xml','acceptance.json']:keep(b/folder/name,folder+'/'+name)
for f in(r/'samples/documents/embedded-collection').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['font-loader-source.ofd','font-loader-source.pdf','font-loader-source.png']:keep(b/'publish-final/assets'/name,'synthetic/'+name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
for f in(r/'docs/verification').glob('increment-55-*'):keep(f,'verification/'+f.name)
keep(r/'docs/inventory/license-evidence/source-files/TrueTypeCollection/LICENSE','licenses/Collection-APACHE-LICENSE.txt');keep(r/'src/Ofdrw.Font/Licenses/Collection-NOTICE.txt','licenses/Collection-NOTICE.txt');keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt')
m={'stage':'increment55 exact embedded collection selection; fresh recovery proof is recorded in top-level recovery-verification.json','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';target=art/'OFDRW.NET.samples.zip';temp=target.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as previous:
  for n in sorted(prior):z.writestr(n,previous.read(n))
 for n,f in sorted(files.items()):z.writestr('increment-55/'+n,f.read_bytes())
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 for entry in m['files']:assert hashlib.sha256(z.read('increment-55/'+entry['path'])).hexdigest()==entry['sha256']
temp.replace(target);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':target.stat().st_size,'archiveSHA256':sha(target),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
