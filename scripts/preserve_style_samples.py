#!/usr/bin/env python3
"""Append owned style evidence without reclassifying failed colour gates or replacing history."""
import argparse,hashlib,json,pathlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;base=a.base.resolve()
def read(name):return json.loads((base/name).read_text())
tests=E.parse(base/'tests-closed.xml').getroot();assert(tests.attrib['tests'],tests.attrib['failures'])==('449','0')
pack=read('packaged-guarded/acceptance.json');assert pack['passed']and len(pack['checks'])==23
main=read('styles-verified/acceptance.json');assert main['finiteFunctionalAcceptancePassed']and len(main['checks'])==87
assert main['passed']is False and main['independentExactColourGatePassed']is False and main['fullLibraryVisualAcceptancePassed']is False
rows=main['independentExactColourCentreRows'];assert len(rows)==51 and all(r['tolerance']==0 for r in rows)
assert max(r['maxChannelError']for r in rows if r['backend']=='pdftocairo')==1
assert all(r['passed']for r in rows if r['backend']!='pdftocairo')
review=read('independent/final-review.json');assert review['complete']and not review['pending']and review['boundedScopeSignoff']and review['fullLibraryVisualAcceptancePassed']is False
legacy=read('legacy-regression/diagnosis.json');oldLegacy=json.loads((root/'artifacts/samples/increment-32/diagnostic-delivery/diagnosis.json').read_text())
assert legacy['diagnosticCompleted']and legacy['passed']is False and len(legacy['diagnostics'])==180 and len(legacy['originalGates'])==8
assert legacy['diagnostics']==oldLegacy['diagnostics']and legacy['originalGates']==oldLegacy['originalGates']
assert [(r['backend'],r['maxChannelError'],r['tolerance'],r['passed'])for r in legacy['originalGates']]==[('pdftocairo',0,1,True)]*4+[('pdftoppm',29,1,False)]*4
assert read('grouped-regression/acceptance.json')['passed']and read('reference-replayed/replay.json')['currentSixMinimalBuffersByteExact']
raw=read('colour-control-qualified/diagnosis.json');assert raw['diagnosticCompleted']and raw['originalExactGatePassed']is False and raw['originalTolerance']==0 and raw['unroundedProductNotUsedToRetargetOriginalGate']
findings=read('upstream/findings.json');assert findings['diagnosticCompleted']and findings['allLibraryVisualAcceptancePassed']is False
assert len(findings['originalReferenceFilesHashVerifiedUnchanged'])==33 and all(r['matchesOriginalManifestSHA256']for r in findings['originalReferenceFilesHashVerifiedUnchanged'])
assert read('readme-replay.json')['passed']
archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-35/')};assert len(prior)==6151,len(prior)
target=root/'artifacts/samples/increment-35';target.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for dirname in ['styles-verified','upstream','independent','legacy-regression','reference-replayed','colour-control-qualified']:
 for f in sorted((base/dirname).rglob('*')):
  rel=f.relative_to(base/dirname)
  if not f.is_file()or any(v in ['bin','obj','classes','java-classes','empty-path','home','cache','__pycache__','java-home','jre-home']or v.endswith('-bin')for v in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,dirname+'/'+rel.as_posix())
# Minimal MIT-only original4-library closure, independently replayed with same probe DLL.
manifest=read('independent/minimal-replay-manifest.json');assert manifest['passed']and manifest['sameProbeBeforeAndCurrentActuallyExecuted'];minimal=manifest['cases'][0]
assert minimal['minimalBeforeDirectory']=='style-before-bin'
assert {e['name']for e in minimal['beforeFiles']}=={'Ofdrw.Core.dll','Ofdrw.Reader.dll','Ofdrw.Packaging.dll','Ofdrw.Font.dll','StyleCacheProbe.dll','StyleCacheProbe.runtimeconfig.json'}
for entry in minimal['beforeFiles']:
 name=minimal['minimalBeforeDirectory']+'/'+entry['name'];source=base/'independent'/name;assert hashlib.sha256(source.read_bytes()).hexdigest()==entry['sha256'];keep(source,'independent/'+name)
for f in base.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-upload.log','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['packaged','packaged-guarded']:
 for name in ['acceptance.json','tests.xml']:keep(base/folder/name,'publish/'+folder+'/'+name)
for folder in ['styles-initial','styles-second']:keep(base/folder/'acceptance.json','harness-attempts/'+folder+'.json')
keep(base/'grouped-regression/acceptance.json','regressions/grouped.json')
for f in(root/'samples/documents/styles').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(root/'artifacts'/name,'previous/'+name)
keep(root/'artifacts/local-increment-34/independent/post-recovery.json','previous/increment34-independent-post-recovery.json')
keep(root/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
manifest={'sourceStage':'increment35 typed and scoped cached drawing fields; document Layer DP in Composite; independent109/225 diagnosis','functionalAcceptanceCompleted':True,'styleWorkflowPassed':False,'exactColourGatePassed':False,'exactColourTolerance':0,'fullLibraryVisualAcceptancePassed':False,'newDependency':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for n,f in sorted(files.items())]}
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json'
for n,f in files.items():old['increment-35/'+n]=f.read_bytes()
temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(temporary)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-35/'+f['path'])).hexdigest()==f['sha256']
temporary.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'newManifestPayloads':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest(),'styleWorkflowPassed':False,'exactColourGatePassed':False,'fullLibraryVisualAcceptancePassed':False}))
