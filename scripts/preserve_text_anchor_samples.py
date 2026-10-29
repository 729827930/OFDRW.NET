#!/usr/bin/env python3
"""Retain every previous evidence payload and add bounded TextCode-anchor evidence."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda n:json.loads((b/n).read_text());sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
t=E.parse(b/'publish-final/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('534','0');assert read('publish-final/acceptance.json')['passed']and len(read('publish-final/acceptance.json')['checks'])==23
w=read('workflow-verified/report.json');assert w['functionalPassed']and len(w['checks'])==33 and all(w[n]['passed']and w[n]['tolerance']==w[n]['maxError']==0 for n in ['quarterTurnNative','mergedNative'])
assert read('related-regressions.json')['callsAtExpectedExit']==110 and read('readme-replay.json')['passed']and read('precision-regression.json')['passed']and read('regression-region45/report.json')['functionalPassed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:z.read(n)for n in z.namelist()};assert len(prior)==10315
out=art/'samples/increment-46';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 t=out/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,t);files[name]=t
for folder in ['workflow','workflow-verified','independent','research']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(x in ['bin','obj','classes','clean','empty','empty-path','__pycache__','published']or x.endswith('-bin')for x in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.py','.log','.txt','.md','.cs','.csproj','.java','.rgb']and f.stat().st_size<=8*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.py','.log','.md','.txt','.java','.cs','.csproj']and f.name not in ['preservation-result.json','github-delivery.json','github-repository-confirmation.json','source-archive-verification.json','github-upload.log','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for f in (r/'docs/verification').glob('increment-46-upstream-*'):keep(f,'upstream/'+f.name)
for name in ['tests.xml','acceptance.json']:keep(b/'publish-final'/name,'publish/'+name)
for folder in ['edit','multicode']:keep(b/('regression-'+folder)/'acceptance.json','related/'+folder+'.json')
keep(b/'regression-region45/report.json','related/region45.json')
for f in (b/'precision-regression').glob('*'):
 if f.is_file()and f.suffix in ['.png','.pdf']:keep(f,'precision-current/'+f.name)
keep(b/'precision-regression/fixed/acceptance.json','precision-current/fixed70-acceptance.json')
for f in (r/'samples/documents/text-anchors').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','licenses/font-provenance.json')
m={'stage':'increment46 independent declared TextCode X/Y inheritance; old visual failures retained','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';archive=art/'OFDRW.NET.samples.zip';tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(prior.items()):z.writestr(n,v)
 for n,f in sorted(files.items()):z.writestr('increment-46/'+n,f.read_bytes())
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,v in prior.items():assert z.read(n)==v,n
 for e in m['files']:assert hashlib.sha256(z.read('increment-46/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
