#!/usr/bin/env python3
"""Add finite radial evidence while preserving every preceding archive payload."""
import argparse,pathlib,json,hashlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(n):return json.loads((b/n).read_text())
t=E.parse(b/'publish-initial/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('492','0');assert read('publish-initial/acceptance.json')['passed']and len(read('publish-initial/acceptance.json')['checks'])==23
x=read('radial-guarded/acceptance.json');assert x['finiteFunctionalAcceptancePassed']and x['passed']is False and len(x['checks'])==95 and len(x['decimal64CentreRows'])==48 and sum(not v['passed']for v in x['decimal64CentreRows'])==9
assert read('regressions.json')['expectedExitCalls']==621 and read('regressions.json')['exactOld51Style24Precision48AxialRowsUnchanged'];assert read('readme-replay.json')['passed'];review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed'];nc=read('independent/native-and-cap/acceptance.json');assert nc['passed']and nc['nativePixelsCompared']==1408 and len(nc['nativeRows'])==1408 and all(v['tolerance']==0 and v['passed']for v in nc['nativeRows']);assert nc['sharedPDFShadingLimit']['4096Accepted']and nc['sharedPDFShadingLimit']['4097RejectedNoOutput']
raw=read('independent/raw-radial/diagnosis.json');assert raw['diagnosticCompleted']and raw['passed']is False and raw['fullLibraryVisualAcceptancePassed']is False and len(raw['rows'])==32 and all(v['tolerance']==0 for v in raw['rows'])and raw['all32RawSelectedRGBsExactlyMatchOFDProduct']
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-39/')};assert len(prior)==7801
out=r/'artifacts/samples/increment-39';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['radial-guarded','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0]=='history-audit'and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,folder+'/'+rel.as_posix())
m=read('independent/abi-replay-manifest.json');allowed={'Ofdrw.Core.dll','AbiProbe.dll','AbiProbe.runtimeconfig.json'};assert m['minimalBeforeDirectory']=='abi-before-bin'and len(m['beforeFiles'])==3 and {e['name']for e in m['beforeFiles']}==allowed;before=b/'independent'/m['minimalBeforeDirectory'];assert {f.name for f in before.iterdir()}==allowed
for entry in m['beforeFiles']:
 f=before/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+m['minimalBeforeDirectory']+'/'+f.name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-repository-confirmation.json','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for name in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites']:keep(b/('regression-'+name)/'acceptance.json','regressions/'+name+'.json')
for folder in ['radial-initial','radial-verified']:keep(b/folder/'acceptance.json','harness-attempts/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-initial'/name,'publish/'+name)
for f in (r/'samples/documents/radial').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment39 Direct concentric circular radial paint, independent Decimal64 and truePDFType3','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'newRadialStrictPassed':False,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':7801,'redundantHistoricalPdfAndNativeOutputsNotCopied':True,'files':[{'path':n,'bytes':p.stat().st_size,'sha256':sha(p)}for n,p in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-39/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in m['files']:assert hashlib.sha256(z.read('increment-39/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':7801,'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
