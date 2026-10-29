#!/usr/bin/env python3
"""Atomically retain all prior samples and add bounded affine-pattern audit evidence."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';read=lambda n:json.loads((b/n).read_text());sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
t=E.parse(b/'publish-final/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('524','0');assert read('publish-final/acceptance.json')['passed']and len(read('publish-final/acceptance.json')['checks'])==23
w=read('workflow/report.json');assert w['functionalPassed']and len(w['checks'])==29 and all(w[n]['passed']and w[n]['tolerance']==w[n]['maxError']==0 for n in ['plainQuarterTurn','mixedQuarterTurn','plainCrop','mergedPagePixels'])
assert read('regressions.json')['expectedExitCalls']==801 and read('readme-replay.json')['passed'];oldpattern=read('pattern-regression/report.json');assert oldpattern['finiteFunctionalAcceptancePassed']and not oldpattern['passed']and len(oldpattern['checks'])==50
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;prior={n:z.read(n)for n in z.namelist()};assert len(prior)==9786
out=art/'samples/increment-44';out.mkdir(parents=True,exist_ok=True);files={}
def keep(f,name):
 t=out/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(f,t);files[name]=t
for folder in ['workflow','workflow-first-attempt','pattern-regression','pattern-regression-previous-negative','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(x in ['bin','obj','classes','clean','empty','empty-path','__pycache__','published']or x.endswith('-bin')for x in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.py','.log','.txt','.md','.cs','.rgb']and f.stat().st_size<=8*1024*1024:keep(f,folder+'/'+rel.as_posix())
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.py','.log','.md','.txt']and f.name not in ['preservation-result.json','github-delivery.json','github-repository-confirmation.json','source-archive-verification.json','github-upload.log','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for f in (r/'docs/verification').glob('increment-44-upstream-*'):keep(f,'upstream/'+f.name)
for name in ['tests.xml','acceptance.json']:keep(b/'publish-final'/name,'publish/'+name)
for folder in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites','radial','multistop']:keep(b/('regression-'+folder)/'acceptance.json','regressions/'+folder+'.json')
for f in (r/'samples/documents/pattern-affine').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','licenses/OFL.txt');keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','licenses/font-provenance.json')
m={'stage':'increment44 bounded Object/Normal affine lattice; no full visual acceptance','priorArchiveEntries':len(prior),'fullLibraryVisualAcceptancePassed':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,indent=2)+'\n');files['manifest.json']=out/'manifest.json';archive=art/'OFDRW.NET.samples.zip';tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(prior.items()):z.writestr(n,v)
 for n,f in sorted(files.items()):z.writestr('increment-44/'+n,f.read_bytes())
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
 for n,v in prior.items():assert z.read(n)==v,n
 for e in m['files']:assert hashlib.sha256(z.read('increment-44/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(prior)+len(files),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
