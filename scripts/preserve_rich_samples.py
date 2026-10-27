#!/usr/bin/env python3
"""Preserve owned/OFL rich samples AND the unresolved visual result, without waiving it.
All older sample entries stay byte-for-byte. The acceptance command must still exit1
while its recorded Splash1x gate fails; preservation is not a pass certificate.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--work-dir',required=True);p.add_argument('--diagnostics-dir');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve()
report=json.loads((work/'acceptance.json').read_text());assert report['functionalChecksPassed']and len(report['checks'])==28 and all(c['passed']for c in report['checks']);assert len(report['oldEightCairo1x'])==8 and all(c['passed']for c in report['oldEightCairo1x'])
assert report['passed']==(not report['unresolvedVisualDiagnostics']);assert all(d['case']=='rich-wide'and d['renderer']=='Splash1x'and not d['metric']['passed']for d in report['unresolvedVisualDiagnostics'])
target=root/'artifacts/samples/increment-11';target.mkdir(parents=True,exist_ok=True);files=[]
names=['acceptance.json','merged-rich.ofd','merged-rich.pdf','optimized-mask.png','optimized-mask.pdf','optimized-mask-cairo-1.png']
for label in ['rich-narrow','rich-wide']:names.extend([label+'.json',label+'.ofd',label+'.pdf',label+'-native.png',label+'-freetype8x.png',label+'-cairo-1.png',label+'-splash-1.png'])
for label,count in [('narrow',5),('wide',3)]:
 names.append('old-'+label+'.pdf');names.extend(f'old-{label}-cairo-{i}.png'for i in range(1,count+1))
for name in names:shutil.copyfile(work/name,target/name);files.append(target/name)
licenses=target/'licenses';licenses.mkdir(exist_ok=True)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,licenses/name);files.append(licenses/name)
for src,name in [(root/'LICENSE','CODE-MIT-LICENSE'),(root/'docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright','Liberation-copyright-OFL.txt')]:shutil.copyfile(src,licenses/name);files.append(licenses/name)
if a.diagnostics_dir:
 diag=pathlib.Path(a.diagnostics_dir).resolve();dest=target/'diagnostics';dest.mkdir(exist_ok=True)
 for name in ['diagnostic-report.json','fractional-origin-control.json','phase-d0.pdf','phase-d0.png','phase-form.pdf','phase-form.png','d1-bbox-variants.json','d1-tight-pad0.pdf','d1-tight-pad0-pdftoppm.png','rich-splash/comparison.json','rich-splash/style-regions.json','rich-splash/quantization.json']:
  src=diag/name;out=dest/name.replace('/','-');shutil.copyfile(src,out);files.append(out)
manifest={'commit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'scope':'Owned mixed-font/sizes/RGBA/spacing prose, original OFL Noto derivative and audited unmodified OFL Liberation font embedded in OFD. Actual rich gate is NOT fully passed: preserved acceptance.json records Splash1x wide IoU below.95 and exits1. Native/Cairo and all original8 FT gates pass; original references unchanged. Root-cause phase controls and rejected d1 candidate are diagnostic owned/OFL inputs, not product output claims. Full port/signing/Windows/macOS unverified.','acceptancePassed':report['passed'],'functionalChecksPassed':True,'unresolvedVisualDiagnostics':report['unresolvedVisualDiagnostics'],'files':[]}
for file in sorted(files):manifest['files'].append({'path':file.relative_to(target).as_posix(),'bytes':file.stat().st_size,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json')
archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
if archive.exists():
 with zipfile.ZipFile(archive)as z:
  assert z.testzip()is None
  for name in z.namelist():
   path=pathlib.PurePosixPath(name);assert not path.is_absolute()and'..'not in path.parts and path.parts[0]in['increment-05','increment-06','increment-07','increment-08','increment-09','increment-10','increment-11','licenses'];old[name]=z.read(name)
previous={name:hashlib.sha256(data).hexdigest()for name,data in old.items()if not name.startswith('increment-11/')}
for file in files:old['increment-11/'+file.relative_to(target).as_posix()]=file.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for name,data in sorted(old.items()):z.writestr(name,data)
temp.replace(archive)
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 for name,sha in previous.items():assert hashlib.sha256(z.read(name)).hexdigest()==sha
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-11/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'acceptancePassed':report['passed'],'newFiles':len(manifest['files']),'priorFilesPreserved':len(previous),'allArchiveFiles':len(old),'sha256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
