#!/usr/bin/env python3
"""Preserve all earlier archive entries and add bounded rowspan reproducibility evidence."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda p:json.loads(p.read_text());sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
review=read(b/'independent/final-review.json');assert review['passed']and review['boundedScopeSignoff']and not review['pending'];t=E.parse(b/'publish-final-complete/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('584','0');assert read(b/'publish-final-complete/acceptance.json')['passed']
w=read(b/'workflow-attempt04/report.json');assert w['functionalPassed']and len(w['checks'])==39 and not w['fullLibraryVisualAcceptancePassed'];assert read(b/'regression-summary.json')['passed']and read(b/'precision-regression.json')['passed']and read(b/'readme-replay.json')['passed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()};assert len(prior)==12273
out=art/'samples/increment-53';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 t=out/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,t);files[name]=t
for folder in ['workflow-attempt01','workflow-attempt02','workflow-attempt03','workflow-attempt04','independent','research','pagination-probe','pagination-regression','precision-regression']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(x in ['bin','obj','classes','clean','empty','empty-path','__pycache__','published','assets']or x.endswith('-bin')for x in rel.parts):continue
  if(f.suffix in['.ofd','.pdf','.png','.json','.xml','.py','.sh','.log','.txt','.md','.cs','.csproj','.java','.rgb']or f.name=='LICENSE')and f.stat().st_size<=4*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in['.json','.py','.log','.xml','.txt']and f.name not in['preservation-result.json','source-archive-verification.json','github-delivery.json','github-repository-confirmation.json','push-attempt.json','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['publish-verified','publish-final','publish-final-complete']:
 for name in ['tests.xml','acceptance.json']:
  if(b/folder/name).exists():keep(b/folder/name,folder+'/'+name)
for label in ['columns52','blocks51','underline50','rich49','image48','table47','anchors46']:keep(b/('regression-'+label)/'report.json','related/'+label+'.json')
for f in (r/'docs/verification').glob('increment-53-upstream-*'):keep(f,'upstream/'+f.name)
for f in (r/'samples/documents/row-span-table').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for n in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/n,'previous/'+n)
keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt')
m={'stage':'increment53 bounded rectangular row spans, full visual acceptance false','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';target=art/'OFDRW.NET.samples.zip';tmp=target.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as prev:
  for n in sorted(prior):z.writestr(n,prev.read(n))
 for n,f in sorted(files.items()):z.writestr('increment-53/'+n,f.read_bytes())
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 for e in m['files']:assert hashlib.sha256(z.read('increment-53/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(target);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':target.stat().st_size,'archiveSHA256':sha(target),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
