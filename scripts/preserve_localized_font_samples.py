#!/usr/bin/env python3
"""Append increment56 evidence while hash-preserving every prior archive entry."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda p:json.loads(p.read_text());sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
t=E.parse(b/'publish-final/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('600','0');assert read(b/'publish-final/acceptance.json')['passed'];assert read(b/'workflow-final/report.json')['functionalPassed'];assert read(b/'readme-final/report.json')['passed']
review=read(b/'independent/final-review.json');assert review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()};assert len(prior)==12900
out=art/'samples/increment-56';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 target=out/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,target);files[name]=target
for folder in ['workflow-attempt01','workflow-final','independent','independent-before-license-metadata','research','readme-initial','readme-final','legacy55-readme']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(part in ['bin','obj','classes','clean','empty-path','__pycache__']for part in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.py','.sh','.log','.txt','.md','.cs','.csproj','.java','.ttc','.otc','.otf','.ttf','.name']and f.stat().st_size<=4*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.py','.log','.xml','.txt']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','github-repository-confirmation.json','push-attempt.json','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['suite-initial','publish-final']:
 for name in ['tests.xml','acceptance.json']:
  if(b/folder/name).is_file():keep(b/folder/name,folder+'/'+name)
for f in(r/'samples/documents/localized-fonts').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['localized-font-source.ofd','localized-font-source.pdf']:keep(b/'publish-final/assets'/name,'synthetic/'+name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
for f in(r/'docs/verification').glob('increment-56-*'):keep(f,'verification/'+f.name)
keep(r/'docs/inventory/license-evidence/source-files/TrueTypeCollection/LICENSE','licenses/Collection-APACHE-LICENSE.txt');keep(r/'src/Ofdrw.Font/Licenses/Collection-NOTICE.txt','licenses/Collection-NOTICE.txt');keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt')
m={'stage':'increment56 localized Unicode collection aliases with separately bounded name work; fresh recovery proof is recorded in top-level recovery-verification.json','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';target=art/'OFDRW.NET.samples.zip';temp=target.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as previous:
  for n in sorted(prior):z.writestr(n,previous.read(n))
 for n,f in sorted(files.items()):z.writestr('increment-56/'+n,f.read_bytes())
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 for entry in m['files']:assert hashlib.sha256(z.read('increment-56/'+entry['path'])).hexdigest()==entry['sha256']
temp.replace(target);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':target.stat().st_size,'archiveSHA256':sha(target),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
