#!/usr/bin/env python3
"""Preserve owned/OFL composition samples without rewriting any prior sample entry.
Known rich visual failure stays false. No upload, implicit document import or install.
"""
import argparse, hashlib, json, pathlib, shutil, subprocess, zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve()
r=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text())
assert r['passed']and len(r['checks'])==69 and all(c['passed']for c in r['checks']);assert rr['functionalChecksPassed']and len(rr['checks'])==28 and all(c['passed']for c in rr['checks']);assert rr['passed']==(not rr['unresolvedVisualDiagnostics'])
target=root/'artifacts/samples/increment-13';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files.append(dest)
for n in ['source-a.ofd','source-b.ofd','OfdrwComposeCJK-Regular.otf','composed.json','composed.ofd','composed.pdf','independent.pdf']:
 keep(work/n,n)
keep(work/'acceptance.json','acceptance.json');keep(rich/'acceptance.json','rich-acceptance.json')
for angle in [90,180,270]:
 for suffix in ['json','ofd','pdf','png']:keep(work/f'rotate-{angle}.{suffix}',f'rotate-{angle}.{suffix}')
for i in range(1,7):
 for name in [f'composed-{i}.png',f'composed-{i}-cairo-{i}.png',f'composed-{i}-splash-{i}.png']:keep(work/name,name)
for name in ['affine-plan.json','affine_plan.py','design-review.json','coverage-triangles.json','coverage_triangles.py','coverage-triangles.pdf','coverage-triangles-cairo.png','coverage-triangles-splash.png','staging-overhead.json','runtime-harness.json','runtime-checks.json','runtime-checks-initial-template-oracle.json','viewport-checks.json','clip-pdf-rotation.json','segment-budget-negative.json']:
 keep(ind/name,'diagnostics/'+name)
keep(ind/'flags-balanced/clip-flags-rotation.json','diagnostics/clip-flags-rotation.json')

for name in ['plain-pagination.json','rich-pagination.json','original-clip-rotation.json','native-boundary-tie.json','native_boundary_tie.py','own-rotation-initial-exact-difference.json','rotation-checks.json','geometry-checks.json','flags-initial-oracle-assumption.json','clip-flags-unbalanced-outcome.json']:
 keep(ind/name,'diagnostics/'+name)
for label in ['exact-sample-center','off-center-control']:
 for suffix in ['.ofd','-rotated.ofd','-source.png','-rotated.png','.json']:
  name='tie-'+label+suffix;keep(ind/name,'diagnostics/'+name)
keep(root/'docs/verification/increment-13-test-tool-notices/numpy-2.3.5-LICENSE.txt','licenses/numpy-2.3.5-LICENSE.txt')
for base in ['above','own-rotate-90','own-rotate-180']:
 for suffix in ['.ofd','.pdf','-native.png'if base=='above'else'.png']:
  name=base+suffix;keep(ind/name,'diagnostics/'+name)


for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright','licenses/Liberation-copyright-OFL.txt')
keep(root/'artifacts/recovery-manifest.json','diagnostics/previous-recovery-manifest.json')
keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','diagnostics/previous-recovery-tar.sha256')
keep(root/'artifacts/local-increment-13/library-save-attempt.json','diagnostics/library-save-attempt.json')
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-13; exact finalized current source commit is in the outer recovery receipt','scope':'Owned six-page unsigned right-angle rotation/whole-scene overlay, explicit viewports/target canvas, real renamed OFL CFF derivative with remeasured advances. Product PDF uses vector glyph Forms/Unicode. independent.pdf is a separately composed reference. Full port/Java addMix/GUI/PDFUA/platform/signing unverified. Prior314sample entries stay unchanged. Library upload failed before preparation with no confirmed ID.','compositionAcceptancePassed':True,'additionalNativeAllByteExact':False,'additionalNativeDiagnostic':'Extra CJK/TTF90/180 differs3pixels/max13; source geometry and PDF checks pass. Native finite point-sample boundary tie controls retained; not arbitrary native rotation invariance.','richVisualAcceptancePassed':rr['passed'],'unresolvedVisualDiagnostics':rr['unresolvedVisualDiagnostics'],'files':[]}
for f in sorted(files):manifest['files'].append({'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 for n in z.namelist():
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n and path.parts[0]in['increment-05','increment-06','increment-07','increment-08','increment-09','increment-10','increment-11','increment-12','increment-13','licenses'];old[n]=z.read(n)
previous={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-13/')}
for f in files:old['increment-13/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,sha in previous.items():assert hashlib.sha256(z.read(n)).hexdigest()==sha
 for e in manifest['files']:assert hashlib.sha256(z.read('increment-13/'+e['path'])).hexdigest()==e['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(previous),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualAcceptancePassed':rr['passed'],'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
