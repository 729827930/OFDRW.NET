#!/usr/bin/env python3
"""Retain every previous evidence payload and add bounded horizontal column-span evidence."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda n:json.loads((b/n).read_text());sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
t=E.parse(b/'publish-verified/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('578','0');assert read('publish-verified/acceptance.json')['passed']and len(read('publish-verified/acceptance.json')['checks'])==23
w=read('workflow-final/report.json');assert w['functionalPassed']and len(w['checks'])==68 and sum('/usr/bin/' not in c['command'][0] for c in w['checks'])==66 and all(w[n]['passed']and w[n]['tolerance']==w[n]['maxError']==0 for n in ['quarterTurnNative','mergedNative'])
assert read('regression-summary.json')['passed']and read('readme-replay.json')['passed']and read('precision-regression.json')['passed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()};assert len(prior)==11871
out=art/'samples/increment-52';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 t=out/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,t);files[name]=t
for folder in ['workflow-attempt01','workflow-fixture-attempt02','workflow-final','independent','research','pagination-probe','pagination-regression','regression-anchors46','focused-tests']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(x in ['bin','obj','classes','clean','empty','empty-path','__pycache__','published','retained51']or x.endswith('-bin')for x in rel.parts):continue
  if (f.suffix in ['.ofd','.pdf','.png','.json','.xml','.py','.log','.txt','.md','.cs','.csproj','.java','.rgb','.ttf','.otf']or f.name=='LICENSE')and f.stat().st_size<=8*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.py','.log','.md','.txt','.java','.cs','.csproj']and f.name not in ['preservation-result.json','github-delivery.json','github-repository-confirmation.json','source-archive-verification.json','github-upload.log','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for f in (r/'docs/verification').glob('increment-52-upstream-*'):keep(f,'upstream/'+f.name)
for name in ['tests.xml','acceptance.json']:keep(b/'publish-verified'/name,'publish/'+name)
keep(b/'attempt01/recovery.log','earlier-recovery/recovery.log')
keep(b/'attempt01/checkpoint.json','earlier-recovery/checkpoint.json')
keep(b/'attempt01/final-review.json','earlier-recovery/final-review.json')
for name in ['full-sixteen.ofd','full-sixteen.pdf','full-sixteen.json']:keep(b/'attempt01'/('recovered-'+name),'earlier-recovery/recovered-'+name)
keep(b/'regression-anchors46/report.json','related/anchors46.json')
keep(b/'regression-table47/report.json','related/table47.json')
keep(b/'regression-image48/report.json','related/image48.json')
keep(b/'regression-rich49/report.json','related/rich49.json')
keep(b/'regression-underline50/report.json','related/underline50.json')
keep(b/'regression-blocks51/report.json','related/blocks51.json')
for f in (b/'precision-regression').glob('*'):
 if f.is_file()and f.suffix in ['.png','.pdf']:keep(f,'precision-current/'+f.name)
keep(b/'precision-regression/fixed/acceptance.json','precision-current/fixed70-acceptance.json')
for f in (r/'samples/documents/column-span-table').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','licenses/font-provenance.json')
m={'stage':'increment52 bounded horizontal column spans; old visual failures retained','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';archive=art/'OFDRW.NET.samples.zip';tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as previous:
  for n in sorted(prior):z.writestr(n,previous.read(n))
 for n,f in sorted(files.items()):z.writestr('increment-52/'+n,f.read_bytes())
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 for e in m['files']:assert hashlib.sha256(z.read('increment-52/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
