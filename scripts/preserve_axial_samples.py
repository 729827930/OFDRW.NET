#!/usr/bin/env python3
"""Append current axial evidence; preserve every prior archive byte and omit duplicate historical outputs."""
import argparse,pathlib,json,hashlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(name):return json.loads((b/name).read_text())
tests=E.parse(b/'packaged-clip/tests.xml').getroot();assert(tests.attrib['tests'],tests.attrib['failures'])==('471','0');assert read('packaged-clip/acceptance.json')['passed']and len(read('packaged-clip/acceptance.json')['checks'])==23
axial=read('axial-verified/acceptance.json');assert axial['finiteFunctionalAcceptancePassed']and axial['passed']is False and len(axial['checks'])==75 and len(axial['fractionCentreRows'])==48 and sum(not v['passed']for v in axial['fractionCentreRows'])==16 and all(v['tolerance']==0 for v in axial['fractionCentreRows'])
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and review['fullLibraryVisualAcceptancePassed']is False
assert read('readme-replay.json')['passed']and read('raw-portable/raw-axial.json')['passed']is False
assert read('independent/writer-guard-checks.json')['passed']
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-37/')};assert len(prior)==7188
out=r/'artifacts/samples/increment-37';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['axial-verified','raw-portable','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,folder+'/'+rel.as_posix())
manifest=read('independent/minimal-replay-manifest.json');assert manifest['passed']and manifest['sameProbeBeforeAndCurrentActuallyExecuted']
allowed={'Ofdrw.Core.dll','Ofdrw.Writer.dll','Ofdrw.Reader.dll','Ofdrw.Packaging.dll','Ofdrw.Font.dll','WriterOuterProbe.dll','WriterOuterProbe.runtimeconfig.json'};before=b/'independent'/manifest['minimalBeforeDirectory'];assert {f.name for f in before.iterdir()}==allowed and {f['name']for f in manifest['beforeFiles']}==allowed
for entry in manifest['beforeFiles']:
 f=before/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+manifest['minimalBeforeDirectory']+'/'+f.name)
pdb=read('independent/before-source-pdb-verification.json');assert pdb['passed']and pdb['ownedPdbOnly'];assert {v['pdb']for v in pdb['records']}=={'Ofdrw.Writer.pdb','Ofdrw.Core.pdb'}
for record in pdb['records']:
 f=b/'independent/reconstructed-before'/record['pdb'];assert sha(f)==record['pdbSHA256']and record['exactMatch']and record['pdbMatchesBeforeDllCodeViewGuid'];keep(f,'independent/reconstructed-before/'+f.name)
 source=b/'independent'/record['reconstructedPath'];assert sha(source)==record['pdbDocumentSHA256']
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-upload.log','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for name in ['tests.xml','acceptance.json']:keep(b/'packaged-clip'/name,'publish/'+name)
for f in (r/'samples/documents/axial').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for folder in ['axial-initial','axial-second','axial-guarded','axial-combined','axial-edits']:
 for name in ['acceptance.json']:
  if(b/folder/name).exists():keep(b/folder/name,'harness-attempts/'+folder+'-'+name)
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(r/'artifacts'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment37 bounded Direct axial inlinePath fill, independent localCTM/stopCS and actualPDFShading','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'strictAxialPassed':False,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':7188,'redundantCurrentHistoricalWorkflowOutputsNotCopied':True,'files':[{'path':n,'bytes':p.stat().st_size,'sha256':sha(p)}for n,p in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-37/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,v)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for entry in m['files']:assert hashlib.sha256(z.read('increment-37/'+entry['path'])).hexdigest()==entry['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':7188,'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
