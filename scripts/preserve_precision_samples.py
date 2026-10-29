#!/usr/bin/env python3
"""Preserve all prior payload bytes and append finite precision/wrapper/cache evidence."""
import argparse,hashlib,json,pathlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(n):return json.loads((b/n).read_text())
tests=E.parse(b/'packaged-guarded/tests.xml').getroot();assert(tests.attrib['tests'],tests.attrib['failures'])==('460','0');assert read('packaged-guarded/acceptance.json')['passed']
precision=read('precision-guarded/acceptance.json');assert precision['finiteFunctionalAcceptancePassed']and precision['passed']is False and len(precision['checks'])==88;assert len(precision['exactFractionCentreRows'])==24 and all(v['tolerance']==0 for v in precision['exactFractionCentreRows'])
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and review['fullLibraryVisualAcceptancePassed']is False
assert precision['fullLibraryVisualAcceptancePassed']is False and read('raw-qualified/diagnosis.json')['passed']is False
current=read('clip-current/diagnosis.json');original=json.loads((r/'artifacts/samples/increment-32/diagnostic-delivery/diagnosis.json').read_text());assert current['diagnostics']==original['diagnostics']and current['originalGates']==original['originalGates']and len(current['diagnostics'])==180 and len(current['originalGates'])==8
assert read('independent/cache-fixed/cache-fixed.json')['passed']
assert read('readme-replay.json')['passed'];assert read('upstream/history-audit/audit.json')['allHistoricalRuntimePDFBytesExact']is False
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-36/')};assert len(prior)==6596
out=r/'artifacts/samples/increment-36';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 d=out/name;d.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,d);files[name]=d
for directory in ['precision-guarded','raw-qualified','upstream','independent','clip-current','current-regressions','before-source']:
 for f in sorted((b/directory).rglob('*')):
  rel=f.relative_to(b/directory)
  if not f.is_file()or any(v in ['bin','obj','classes','empty-path','home','clean','published','__pycache__','cache','java-home']or v.endswith('-bin')for v in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,directory+'/'+rel.as_posix())
# One owned pre-cache-fix Graphics DLL, matching same-final APIs, with actually replayed receipt.
cache=read('independent/native-cache-before-manifest.json');assert {f.name for f in (b/'independent/native-cache-before-bin').iterdir()}=={'Ofdrw.Graphics.dll'}
assert len(cache['beforeFiles'])==1
for entry in cache['beforeFiles']:
 f=b/'independent/native-cache-before-bin'/entry['name'];assert f.name=='Ofdrw.Graphics.dll'and sha(f)==entry['sha256'];keep(f,'independent/native-cache-before-bin/'+f.name)
manifest=read('independent/minimal-replay-manifest.json');assert manifest['passed']and manifest['sameManagedCliClosureActuallyExecuted']
allowed={f'Ofdrw.{name}.dll'for name in ['Cli','Converter','Core','Font','Graphics','Imaging','Layout','Packaging','Reader','Tool','Writer']}|{'Ofdrw.Cli.deps.json','Ofdrw.Cli.runtimeconfig.json'}
assert {v['name']for v in manifest['beforeFiles']}==allowed and {f.name for f in (b/'independent'/manifest['minimalBeforeDirectory']).iterdir()}==allowed
for entry in manifest['beforeFiles']:
 f=b/'independent'/manifest['minimalBeforeDirectory']/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+manifest['minimalBeforeDirectory']+'/'+f.name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for n in ['recovery-verification.json','RECOVERY.txt']:
 keep(b/'legacy-proof'/n,'frozen35/'+n)
for n in ['tests.xml','acceptance.json']:keep(b/'packaged-guarded'/n,'publish/'+n)
for f in (r/'samples/documents/precision').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for n in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(r/'artifacts'/n,'previous/'+n)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for n in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/n,'licenses/'+n)
manifest={'sourceStage':'increment36 exact alpha products and final-only sampled RGB; bounded wrapper styles; image descriptor cache validation fix','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'allHistoricalRuntimeBytesExact':False,'originalReferencesAndTolerancesPreserved':True,'frozen35Checkpoint':'25317c6f174adf6c6aa88b8cfd429f4e3929f170','priorArchiveEntries':6596,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-36/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,v in sorted(old.items()):
  name=pathlib.PurePosixPath(n);assert not name.is_absolute()and'..'not in name.parts and'\\'not in n;z.writestr(n,v)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-36/'+entry['path'])).hexdigest()==entry['sha256']
tmp.replace(archive);result={'priorEntriesPreserved':6596,'newManifestPayloads':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':sha(archive),'allHistoricalRuntimeBytesExact':False,'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result))
