#!/usr/bin/env python3
"""Preserve all prior sample payloads, adding bounded nested-vector evidence without duplicated history outputs."""
import argparse,pathlib,json,hashlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(n):return json.loads((b/n).read_text())
t=E.parse(b/'publish-fixed/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('482','0');assert read('publish-fixed/acceptance.json')['passed']and len(read('publish-fixed/acceptance.json')['checks'])==23
n=read('nested-verified/acceptance.json');assert n['finiteFunctionalAcceptancePassed']and n['passed']is False and len(n['checks'])==65;assert [v['maxChannelError']for v in n['independentFlatPixels']]==[0,0,9,0,0,0]
assert read('regressions.json')['expectedExitCalls']==556 and read('regressions.json')['exactOld51Style24Precision48AxialRowsUnchanged'];assert read('readme-replay.json')['passed'];review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-38/')};assert len(prior)==7513
out=r/'artifacts/samples/increment-38';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['nested-verified','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0]=='history-audit'and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,folder+'/'+rel.as_posix())
manifest=read('independent/minimal-replay-manifest.json');before=b/'independent'/manifest['minimalBeforeDirectory'];allowed={'Ofdrw.Core.dll','Ofdrw.Reader.dll','Ofdrw.Packaging.dll','Ofdrw.Font.dll','AdmissionProbe.dll','AdmissionProbe.runtimeconfig.json'};assert manifest['minimalBeforeDirectory']=='minimal-admission-before-bin'and {entry['name']for entry in manifest['beforeFiles']}==allowed and len(manifest['beforeFiles'])==len(allowed);assert {f.name for f in before.iterdir()}==allowed
for entry in manifest['beforeFiles']:
 f=before/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+manifest['minimalBeforeDirectory']+'/'+f.name)
pdb=read('independent/before-source-pdb-verification.json');assert pdb['passed']and pdb['codeViewGuidMatchesBeforeDLL'];f=b/'independent/reconstructed-before/Ofdrw.Reader.before.pdb';assert sha(f)==pdb['pdbSHA256'];keep(f,'independent/reconstructed-before/'+f.name);assert sha(b/'independent/reconstructed-before/Composites.cs.before.reconstructed.txt')==pdb['pdbDocumentSHA256']
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-repository-confirmation.json','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['composites','blocks','grouped_content','styles','precision','axial']:keep(b/('regression-'+folder)/'acceptance.json','regressions/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-fixed'/name,'publish/'+name)
for f in (r/'samples/documents/nested-composites').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(r/'artifacts'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment38 bounded docscope acyclic nested Composite, depth8, pending closure reservations and per-occurrence plans','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'newSplashSampleStrictPassed':False,'oldCentreFailuresUnchanged':True,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':7513,'redundantHistoricalPdfAndNativeOutputsNotCopied':True,'files':[{'path':n,'bytes':p.stat().st_size,'sha256':sha(p)}for n,p in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-38/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,v)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for entry in m['files']:assert hashlib.sha256(z.read('increment-38/'+entry['path'])).hexdigest()==entry['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':7513,'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
