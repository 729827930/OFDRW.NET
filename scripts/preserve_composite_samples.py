#!/usr/bin/env python3
"""Append verified reusable-vector validation evidence without changing prior archive payloads."""
import argparse,hashlib,json,pathlib,shutil,zipfile
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;base=a.base.resolve();target=root/'artifacts/samples/increment-31';target.mkdir(parents=True,exist_ok=True);files={}
accepted=json.loads((base/'composites-delivery/acceptance.json').read_text())
assert accepted['passed']and len(accepted['checks'])==125 and accepted['functionalAcceptancePassed']and accepted['rootFlatControlPixelsPassed'] and accepted['fullLibraryVisualAcceptancePassed']is False
assert json.loads((base/'independent/final-review.json').read_text())['boundedRuntimeReviewPassed']
runtime=json.loads((base/'independent/runtime-review.json').read_text());visual=runtime['newVisualDiagnostic']
assert runtime['boundedRuntimeReviewPassed']and runtime['fullLibraryVisualAcceptancePassed']is False
assert visual['originalSoftmaskSplash']==[29,29,29,29]and visual['sameOriginalFullBufferTolerance']==1 and visual['newFeatureFullVisualAccepted']is False
replay=json.loads((base/'independent/final-cohort-replay.json').read_text())
assert replay['functionalReplayPassed']and replay['analyticalFullBufferVisualGatePassed']is False and replay['hardclipCandidateRejectedAndRetained']
def keep(src,name):
    dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dest);files[name]=dest
for directory,prefix in [(base/'composites-delivery','composites'),(base/'independent','independent'),(base/'upstream','upstream'),(base/'rejected','rejected')]:
    for f in sorted(directory.rglob('*')):
        rel=f.relative_to(directory)
        if not f.is_file()or any(v in ['bin','obj','classes','java-classes','empty-path','cache','home','suite-assets','test-assets']or v.endswith('-bin')for v in rel.parts):continue
        if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.rsp','.py','.java','.log','.txt','.bin','.patch','.rgb','.raw']and f.stat().st_size<=2*1024*1024:keep(f,prefix+'/'+rel.as_posix())
before=base/'independent/api-before-bin'
for f in before.iterdir():
    if f.is_file()and (f.name.startswith('Ofdrw.')or f.name.startswith('ClosureFailureProbe'))and (f.suffix=='.dll'or f.name.endswith('.runtimeconfig.json')):
        assert f.stat().st_size<=2*1024*1024
        keep(f,'independent/retained-before-runtime/'+f.name)
for name in ['composite-evenodd.ofd','composite-evenodd.pdf','composite-singular.ofd','composite-singular.pdf']:
    keep(base/'packaged-final/assets'/name,'native-clip-fixtures/'+name)
for f in base.iterdir():
    if f.is_file()and f.suffix in ['.json','.log','.py','.xml']and f.name not in ['preservation-result.json','recovery.log','github-delivery.json','source-archive-verification.json','commit.log','push.log','github-clone.log','fetch-tracking.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for directory in base.glob('*-regression*'):
    if(directory/'acceptance.json').is_file():keep(directory/'acceptance.json','regressions/'+directory.name+'.json')
for directory in ['packaged','packaged-fixed','packaged-hard','packaged-closed','packaged-final']:
    for name in ['acceptance.json','tests.xml']:
        f=base/directory/name
        if f.is_file():keep(f,'publish/'+directory+'/'+name)
for directory in ['local-regions-initial']:
    f=base/directory/'acceptance.json'
    if f.is_file():keep(f,'diagnostics/'+directory+'-acceptance.json')
# No new network reference/download; prior denied reference receipts remain in older manifests.
for f in(root/'samples/documents/composites').iterdir():
    if f.is_file():keep(f,'public-sample/'+f.name)
for f in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(root/'artifacts'/f,'previous/'+f)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE')
for f in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/f,'licenses/'+f)
manifest={'sourceStage':'increment31 bounded document-level single-level reusable composite vectors; wrapperAlpha255 and explicit style/scope/nesting refusals; new independentSplash29>1 false and hardclipcandidate235 rejected; exact final source commit in outer receipt','functionalAcceptancePassed':True,'compositeFunctionalVerified':True,'rootFlatControlPixelsPassed':True,'independentClipSplashPassed':False,'independentClipSplashMaxChannel':29,'hardClipCandidateAccepted':False,'fullLibraryVisualAcceptancePassed':False,'allHistoricalFailuresRetained':True,'newDependency':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for n,f in sorted(files.items())]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json';archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(data).hexdigest()for n,data in old.items()if not n.startswith('increment-31/')}
for n in old:
    path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n
for name,f in files.items():old['increment-31/'+name]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
    for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
    assert z.testzip()is None
    for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
    for f in manifest['files']:assert hashlib.sha256(z.read('increment-31/'+f['path'])).hexdigest()==f['sha256']
tmp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest(),'fullLibraryVisualPassed':False}))
