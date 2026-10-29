#!/usr/bin/env python3
"""Preserve all preceding evidence and add finite owned increment40 controls. No external upload."""
import argparse,pathlib,json,hashlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(n):return json.loads((b/n).read_text())
t=E.parse(b/'publish-verified/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('500','0');assert read('publish-verified/acceptance.json')['passed']and len(read('publish-verified/acceptance.json')['checks'])==23
x=read('multistop-guarded/acceptance.json');assert x['finiteFunctionalAcceptancePassed']and not x['passed']and not x['fullLibraryVisualAcceptancePassed']and len(x['checks'])==85 and len(x['decimal64CentreRows'])==120 and all(v['tolerance']==0 for v in x['decimal64CentreRows'])and sum(not v['passed']for v in x['decimal64CentreRows'])==24
assert sum(v['backend']=='native'and v['passed']for v in x['decimal64CentreRows'])==40 and not any(v['backend']=='native'and not v['passed']for v in x['decimal64CentreRows'])
nc=read('independent/numeric/acceptance.json');assert nc['passed']and nc['boundedFunctionalChecksPassed']and not nc['fullLibraryVisualAcceptancePassed']and not nc['externalStrictZeroPassed']and nc['nativePixelCount']==2816 and len(nc['checks'])==19 and len(nc['pdfFunctionChecks'])==8 and all(v['tolerance']==0 and v['passed']for v in nc['nativeRows'])and len(nc['externalDiagnosticRows'])==5632 and sum(not v['passed']for v in nc['externalDiagnosticRows'])==1824
raw=read('independent/raw-multistop/diagnosis.json');assert raw['diagnosticCompleted']and not raw['passed']and not raw['fullLibraryVisualAcceptancePassed']and len(raw['rows'])==80 and raw['rowsMatchProduct']==78 and not raw['all80MatchProduct']and all(v['tolerance']==0 for v in raw['rows'])
assert read('regressions.json')['expectedExitCalls']==716 and read('regressions.json')['radial48RowsUnchanged'];assert read('readme-replay.json')['passed'];review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-40/')};assert len(prior)==8080
out=r/'artifacts/samples/increment-40';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['multistop-guarded','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0]in ['history-audit','history-final']and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=3*1024*1024:keep(f,folder+'/'+rel.as_posix())
# Only independently enumerated owned MIT before-test closures, never SDK or system assemblies.
closures={'abi-replay-manifest.json':('abi-before-bin',{'Ofdrw.Core.dll','AbiConsumer.dll','AbiConsumer.runtimeconfig.json'}),'inspect-before-manifest.json':('inspect-before-bin',{'Ofdrw.Cli.dll','Ofdrw.Cli.deps.json','Ofdrw.Cli.runtimeconfig.json',*{'Ofdrw.'+n+'.dll'for n in ['Converter','Core','Font','Graphics','Imaging','Layout','Packaging','Reader','Tool','Writer']}})}
for manifest_name,(expected_directory,expected_names)in closures.items():
 m=read('independent/'+manifest_name);directory=m['minimalBeforeDirectory'];assert directory==expected_directory;allowed={e['name']for e in m['beforeFiles']};assert allowed==expected_names and len(allowed)==len(m['beforeFiles'])
 before=b/'independent'/directory;assert {p.name for p in before.iterdir()}==allowed
 for entry in m['beforeFiles']:
  f=before/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+directory+'/'+f.name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-repository-confirmation.json','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for name in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites','radial']:keep(b/('regression-'+name)/'acceptance.json','regressions/'+name+'.json')
for folder in ['multistop-initial','multistop-verified']:
 if(b/folder/'acceptance.json').exists():keep(b/folder/'acceptance.json','harness-attempts/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-verified'/name,'publish/'+name)
for f in (r/'samples/documents/multistop').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment40 bounded explicit piecewise Direct RGB ramps and truePDFstitching','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'newMultistopStrictPassed':False,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':8080,'redundantHistoricalPdfNativeOutputsNotCopied':True,'files':[{'path':n,'bytes':p.stat().st_size,'sha256':sha(p)}for n,p in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-40/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in m['files']:assert hashlib.sha256(z.read('increment-40/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':8080,'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
