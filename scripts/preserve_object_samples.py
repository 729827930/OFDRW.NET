#!/usr/bin/env python3
"""Persist authored/OFL object editing and exact failed-diagnostic evidence.
All older archive entries remain unchanged; no service upload or tool installation.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser()
for n in ['work-dir','rich-dir','independent-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();ind=pathlib.Path(a.independent_dir).resolve();rich=pathlib.Path(a.rich_dir).resolve();r=json.loads((work/'acceptance.json').read_text());rr=json.loads((rich/'acceptance.json').read_text());assert r['passed']and len(r['checks'])==38 and all(c['passed']for c in r['checks']);assert r['opaqueImageAlphaSoftClip']['passed'];assert rr['functionalChecksPassed']and len(rr['checks'])==28 and all(c['passed']for c in rr['checks']);assert rr['passed']==(not rr['unresolvedVisualDiagnostics'])
target=root/'artifacts/samples/increment-14';target.mkdir(parents=True,exist_ok=True);files=[]
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files.append(dest)
for name in ['source.ofd','source.pdf','edited.json','edited.ofd','edited.pdf','edited-native.png','edited-cairo.png','edited-splash.png','independent.pdf','mixed.ofd','materialized.json','materialized.ofd','materialized.pdf','rotate-then-edit.json','rotate-then-edit.ofd','rotate-then-edit.pdf','foreign.ofd']:
 keep(work/name,name)
for name in ['alpha-source.ofd','alpha.json','alpha.ofd','alpha.pdf','alpha-native.png','alpha-cairo.png','alpha-splash.png','cached-gif.ofd','cached-jpeg.ofd']:
 keep(work/name,name)
keep(work/'acceptance.json','acceptance.json');keep(rich/'acceptance.json','rich-acceptance.json')
for name in ['investigation-report.json','ttf-exact-tie-proof.json','ttf_exact_tie_proof.py','grouping-controls.json','grouping_controls.py','four-phase-counterexample.json','four_phase_counterexample.py','boundary-policy-counterexample.json','boundary_policy_counterexample.py','four-pass-budget-estimate.json','inspect-namespace-output.json','inspect-namespace-output-fixed.json','inspect_namespace_probe.py','inspect_namespace_probe_fixed.py','plain-pagination.json','rich-pagination.json']:
 keep(ind/name,'diagnostics/'+name)
for name in ['baseline.ofd','baseline.png','one-code-per-scalar.ofd','one-code-per-scalar.png','hypothetical-fourphase-triangle-source.png','hypothetical-fourphase-triangle-rotated.png','triangle-phase-legacy.ofd','triangle-phase-legacy-source.png','triangle-phase-legacy-rotated.ofd','triangle-phase-legacy-rotated.png']:
 keep(ind/name,'diagnostics/'+name)
for name in ['object-checks.json','object-alpha-checks.json','object_alpha_checks.py','opaque-image-form-control.json','opaque_image_form_control.py','object-alpha-reflection-source.ofd','object-alpha-reflection-plan.json','object-alpha-reflection-basic.ofd','object-alpha-reflection-basic.pdf','object-alpha-reflection-basic-native.png','object-alpha-reflection-basic-pdftocairo.png','object-alpha-reflection-basic-pdftoppm.png','isolated-image-form.pdf','isolated-image-form-pdftocairo.png','isolated-image-form-pdftoppm.png']:
 keep(ind/name,'diagnostics/'+name)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
keep(root/'LICENSE','licenses/CODE-MIT-LICENSE');keep(root/'docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright','licenses/Liberation-copyright-OFL.txt');keep(root/'docs/verification/increment-13-test-tool-notices/numpy-2.3.5-LICENSE.txt','licenses/numpy-2.3.5-LICENSE.txt')
keep(root/'artifacts/recovery-manifest.json','diagnostics/previous-recovery-manifest.json');keep(root/'artifacts/OFDRW.NET.recovery.tar.gz.sha256','diagnostics/previous-recovery-tar.sha256');keep(root/'artifacts/local-increment-14/library-save-retry.json','diagnostics/library-save-retry.json')
manifest={'sourceBaseCommit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'sourceStage':'increment-14; finalized source commit identified by outer recovery receipt','scope':'Owned original-host Text/Path/Image world affine edits with exact transformed Boundary clips and original licensed font/image data. independent.pdf is a selective original-PDF operator oracle, not product output. Raw namespace/control assets are authored. Default native3pixel exact mismatch and original richSplash .943089 gate remainfalse; four-phase sampling proposal is rejected/not shipped. Library authorized retry failed before preparation, no confirmed IDs.','objectsAcceptancePassed':True,'richVisualAcceptancePassed':rr['passed'],'additionalNativeAllByteExact':False,'unresolvedVisualDiagnostics':rr['unresolvedVisualDiagnostics'],'files':[]}
for f in sorted(files):manifest['files'].append({'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json');archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 for n in z.namelist():
  x=pathlib.PurePosixPath(n);assert not x.is_absolute()and'..'not in x.parts and'\\'not in n and x.parts[0]in['increment-05','increment-06','increment-07','increment-08','increment-09','increment-10','increment-11','increment-12','increment-13','increment-14','licenses'];old[n]=z.read(n)
previous={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-14/')}
for f in files:old['increment-14/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in sorted(old.items()):z.writestr(n,b)
with zipfile.ZipFile(temp)as z:
 assert z.testzip()is None
 for n,h in previous.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in manifest['files']:assert hashlib.sha256(z.read('increment-14/'+e['path'])).hexdigest()==e['sha256']
temp.replace(archive);print(json.dumps({'priorEntriesPreserved':len(previous),'manifestFiles':len(manifest['files']),'archiveEntries':len(old),'richVisualPassed':rr['passed'],'nativeAllByteExact':False,'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
