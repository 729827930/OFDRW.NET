#!/usr/bin/env python3
"""Append verified internal-link/preview validation evidence without changing prior archive payloads."""
import argparse,hashlib,json,pathlib,shutil,zipfile
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;base=a.base.resolve();target=root/'artifacts/samples/increment-30';target.mkdir(parents=True,exist_ok=True);files={}
accepted=json.loads((base/'local-regions-first/acceptance.json').read_text())
assert accepted['passed']and len(accepted['checks'])==68 and accepted['fullLibraryVisualAcceptancePassed']is False
assert json.loads((base/'independent/final-review.json').read_text())['boundedRuntimeReviewPassed']
def keep(src,name):
    dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dest);files[name]=dest
for directory,prefix in [(base/'local-regions-first','regions'),(base/'independent','independent'),(base/'upstream','upstream')]:
    for f in sorted(directory.rglob('*')):
        rel=f.relative_to(directory)
        if not f.is_file()or any(v in ['bin','obj','classes','java-classes','empty-path','cache','home','suite-assets','test-assets']or v.endswith('-bin')for v in rel.parts):continue
        if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.rsp','.py','.java','.log','.txt','.bin']and f.stat().st_size<=2*1024*1024:keep(f,prefix+'/'+rel.as_posix())
for f in base.iterdir():
    if f.is_file()and f.suffix in ['.json','.log','.py','.xml']and f.name not in ['preservation-result.json','recovery.log','github-delivery.json','source-archive-verification.json','commit.log','push.log','github-clone.log','fetch-tracking.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for directory in base.glob('*-regression*'):
    if(directory/'acceptance.json').is_file():keep(directory/'acceptance.json','regressions/'+directory.name+'.json')
for directory in ['packaged','packaged-final','packaged-bounded','packaged-verified','packaged-delivery']:
    for name in ['acceptance.json','tests.xml']:
        f=base/directory/name
        if f.is_file():keep(f,'publish/'+directory+'/'+name)
for directory in ['local-regions-initial']:
    f=base/directory/'acceptance.json'
    if f.is_file():keep(f,'diagnostics/'+directory+'-acceptance.json')
# No new network reference/download; prior denied reference receipts remain in older manifests.
for f in(root/'samples/documents/local-regions').iterdir():
    if f.is_file():keep(f,'public-sample/'+f.name)
for f in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(root/'artifacts'/f,'previous/'+f)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE')
for f in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/f,'licenses/'+f)
manifest={'sourceStage':'increment30 Boundary-local Region interpretation with nonzero owner origin, identityCTM and exact pure source translations; action-specific/OFDGUI unverified; exact final source commit in outer receipt','functionalAcceptancePassed':True,'regionBoundedLocalCoordinatesVerified':True,'targetOnlyUpdatePreservesRegion':True,'fullLibraryVisualAcceptancePassed':False,'allHistoricalFailuresRetained':True,'newDependency':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for n,f in sorted(files.items())]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json';archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(data).hexdigest()for n,data in old.items()if not n.startswith('increment-30/')}
for n in old:
    path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n
for name,f in files.items():old['increment-30/'+name]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
    for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
    assert z.testzip()is None
    for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
    for f in manifest['files']:assert hashlib.sha256(z.read('increment-30/'+f['path'])).hexdigest()==f['sha256']
tmp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest(),'fullLibraryVisualPassed':False}))
