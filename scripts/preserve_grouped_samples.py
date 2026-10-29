#!/usr/bin/env python3
"""Append licensed grouped-content evidence; verify and retain every earlier archive payload."""
import argparse,hashlib,json,pathlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;base=a.base.resolve()
def read(name):return json.loads((base/name).read_text())
assert read('grouped-verified/acceptance.json')['passed']and len(read('grouped-verified/acceptance.json')['checks'])==108
assert read('grouped-verified/acceptance.json')['fullLibraryVisualAcceptancePassed']is False
tests=E.parse(base/'packaged-guarded/tests.xml').getroot();assert(tests.attrib['tests'],tests.attrib['failures'])==('439','0')
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and review['fullLibraryVisualAcceptancePassed']is False
assert read('legacy-unchanged.json')['original32PixelRowsAll180ByteHashesAndValuesUnchanged']
legacy=read('legacy-regression/diagnosis.json');priorLegacy=json.loads((root/'artifacts/samples/increment-32/diagnostic-delivery/diagnosis.json').read_text())
assert legacy['diagnosticCompleted']and legacy['passed']is False and legacy['fullLibraryVisualAcceptancePassed']is False
assert len(legacy['diagnostics'])==180 and len(legacy['originalGates'])==8
assert legacy['diagnostics']==priorLegacy['diagnostics']and legacy['originalGates']==priorLegacy['originalGates']
assert [(r['backend'],r['maxChannelError'],r['tolerance'],r['passed'])for r in legacy['originalGates']]==[('pdftocairo',0,1,True)]*4+[('pdftoppm',29,1,False)]*4
assert read('prior-awt-verified/prior-awt109.json')['allVisualPassed']is False
awt=read('prior-awt-verified/prior-awt109.json');assert awt['currentNativeAllFourOldBuffersByteExact']and [r['maxChannelError']for r in awt['rows']if r['backend']=='awt']==[109,0,109,0]
java=read('upstream/java-grouped-render-checks.json');assert java['allSameBackendGroupingChecksPassed']and len(java['sameBackendGroupingChecks'])==6
assert java['allNativeReferenceVisualComparisonsPassed']is False and [(r['maxChannelErrorVsNative'],r['passedNativeComparison'])for r in java['crossBackendObservations']]==[(225,False)]*4
assert read('readme-replay.json')['passed']
archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
for n in old:
 p=pathlib.PurePosixPath(n);assert not p.is_absolute()and'..'not in p.parts and'\\'not in n
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-34/')}
assert len(prior)==5666,len(prior)
target=root/'artifacts/samples/increment-34';target.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for dirname in ['grouped-verified','upstream','independent','legacy-regression','prior-awt-verified']:
 for f in sorted((base/dirname).rglob('*')):
  rel=f.relative_to(base/dirname)
  if not f.is_file()or any(v in ['bin','obj','classes','java-classes','empty-path','home','cache','__pycache__','java-home','jre-home']or v.endswith('-bin')for v in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,dirname+'/'+rel.as_posix())
# Independently tested minimal MIT-only closures, not complete old publish trees.
minimal=read('independent/minimal-replay-manifest.json');assert minimal['passed']and minimal['sameProbeBeforeAndCurrentActuallyExecuted']
for case in minimal['cases']:
 for entry in case['beforeFiles']:
  name=case['minimalBeforeDirectory']+'/'+entry['name'];source=base/'independent'/name;assert hashlib.sha256(source.read_bytes()).hexdigest()==entry['sha256'];keep(source,'independent/'+name)
for f in base.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-upload.log','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['packaged','packaged-guarded']:
 for name in ['acceptance.json','tests.xml']:keep(base/folder/name,'publish/'+folder+'/'+name)
for folder in ['blocks-regression','composites-regression']:keep(base/folder/'acceptance.json','regressions/'+folder+'.json')
for folder in ['grouped-initial','grouped-second','grouped-third']:
 keep(base/folder/'acceptance.json','harness-attempts/'+folder+'.json')
for f in(root/'samples/documents/grouped-content').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(root/'artifacts'/name,'previous/'+name)
keep(root/'artifacts/local-increment-33/independent/post-recovery.json','previous/increment33-independent-post-recovery.json')
keep(root/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
manifest={'sourceStage':'increment34 transparent vector Content and single-primitive Annotation Appearance PageBlocks; fixed all-node and Composite resource-count limits','functionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'oldFourSplashPassed':False,'java33Png109Passed':False,'java34CrossNative225Passed':False,'newDependency':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for n,f in sorted(files.items())]}
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json'
for n,f in files.items():old['increment-34/'+n]=f.read_bytes()
temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(temporary)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-34/'+f['path'])).hexdigest()==f['sha256']
temporary.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'newManifestPayloads':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest(),'fullLibraryVisualAcceptancePassed':False}))
