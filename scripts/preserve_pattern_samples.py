#!/usr/bin/env python3
"""Atomically extend full local evidence archive; never rewrite previous payloads in place."""
import argparse,pathlib,zipfile,json,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';archive=art/'OFDRW.NET.samples.zip';sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest();read=lambda n:json.loads((b/n).read_text())
t=E.parse(b/'publish-final/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('514','0');assert read('publish-final/acceptance.json')['passed'];x=read('pattern-final/report.json');assert x['finiteFunctionalAcceptancePassed']and not x['passed']and len(x['checks'])==50
assert not x['fullLibraryVisualAcceptancePassed']
assert [(v['page'],v['backend'],v['maxChannelError'],v['differentChannels'],v['tolerance'],v['passed'])for v in x['independentExplicitCellsPixels']]==[(1,'native',8,210,0,False),(1,'pdftocairo',59,1298,1,False),(1,'pdftoppm',72,1980,1,False),(2,'native',0,0,0,True),(2,'pdftocairo',50,120,1,False),(2,'pdftoppm',110,2007,1,False)]
assert [(v['operation'],v['maxChannelError'],v['differentChannels'],v['tolerance'],v['passed'])for v in x['nativePageEditGates']]==[('duplicate',0,0,0,True),('quarter-turn',8,291,0,False),('crop',0,0,0,True)]
assert len(x['independentIntegerCenterAndGapPixels'])==12 and all(v['passed']and v['actual']==v['expected']for v in x['independentIntegerCenterAndGapPixels'])
g=read('independent/geometry-corrected/acceptance.json');assert g['nativePassed']and not g['fullLibraryVisualAcceptancePassed']and len(g['nativeRows'])==5712 and all(v['passed']and v['tolerance']==0 and v['maxError']==0 for v in g['nativeRows'])
assert len(g['pdfMatrices'])==4 and all(v['passed']and v['maxError']<1e-10 for v in g['pdfMatrices'])
assert [(v['backend'],v['productRawMaxError'],v['rawPixelComparisonPassed'])for v in g['productRawExternalBuffers']]==[('pdftocairo',0,True)]*4+[('pdftoppm',48,False),('pdftoppm',7,False),('pdftoppm',48,False),('pdftoppm',7,False)]
f=read('independent/main-affected-fraction.json');assert f['completed']and not f['fullLibraryVisualAcceptancePassed']and len(f['rows'])==70 and f['patternExact']==10 and f['finiteExact']==50 and f['patternMaxError']==f['finiteMaxError']==8 and f['allMismatchPixelsHaveExactBoundarySamples']
h=read('independent/halfopen-before-current.json');assert h['passed']and not h['before']['passed']and h['current']['passed']and len(h['before']['rows'])==len(h['current']['rows'])==7 and sum(v['actual']!=v['expected']for v in h['before']['rows'])==4 and all(v['actual']==v['expected']for v in h['current']['rows']);c=read('independent/composition-id-checks.json');assert c['passed']and c['derivedBefore']['duplicateIds']==1 and not c['derivedBefore']['freshReaderAccepted']and c['current']['duplicateIds']==0 and c['current']['freshReaderAccepted']
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending'];assert read('regressions.json')['expectedExitCalls']==801 and read('readme-replay.json')['passed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
assert len(old)==9058;prior={n:hashlib.sha256(data).hexdigest()for n,data in old.items()};out=art/'samples/increment-42';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['pattern-final','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0].startswith('history')and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=3*1024*1024:keep(f,folder+'/'+rel.as_posix())
boundary=read('independent/halfopen-replay-manifest.json');assert boundary['minimalBeforeDirectory']=='boundary-before-bin'and {e['name']for e in boundary['beforeFiles']}=={'Ofdrw.Core.dll','PatternBoundaryProbe.dll','PatternBoundaryProbe.runtimeconfig.json'}
for entry in boundary['beforeFiles']:
 source=b/'independent/boundary-before-bin'/entry['name'];assert source.stat().st_size==entry['bytes']and sha(source)==entry['sha256'];keep(source,'independent/boundary-before-bin/'+entry['name'])
for folder in ['pattern-attempt-1','pattern-attempt-2','pattern-attempt-3','pattern-attempt-4','pattern-attempt-5','pattern-attempt-6']:
 for name in ['report.json','manifest.json']:
  if(b/folder/name).exists():keep(b/folder/name,'harness-attempts/'+folder+'/'+name)
 if folder=='pattern-attempt-3':
  for f in (b/folder).glob('*-native.png'):keep(f,'harness-attempts/'+folder+'/'+f.name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','github-repository-confirmation.json','github-delivery.json','source-archive-verification.json','commit.log','push.log','recovery.log','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites','radial','multistop']:keep(b/('regression-'+folder)/'acceptance.json','regressions/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-final'/name,'publish/'+name)
for f in (r/'samples/documents/patterns').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment42 bounded vector Pattern actual read/write/native/PDF/edit/merge; half-open and clone-ID defects fixed','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':len(prior),'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-42/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in m['files']:assert hashlib.sha256(z.read('increment-42/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
