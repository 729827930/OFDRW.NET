#!/usr/bin/env python3
"""Preserve increment10 owned/OFL outputs and every historical sample ZIP byte payload."""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--work-dir',required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve()
report=json.loads((work/'acceptance.json').read_text());assert report['passed']and report['mergeSourcePixelsIdentical']and len(report['pages'])==7
target=root/'artifacts/samples/increment-10';target.mkdir(parents=True,exist_ok=True);files=[]
names=['acceptance.json','prose.txt','nine.txt','together.txt','nine.ofd','together.ofd']
for label,count in [('native-strokes',1),('native-stroke-clips',2),('native-text-clips',1),('merged',3)]:
 names.extend([label+'.ofd',label+'.pdf'])
 for i in range(1,count+1):names.extend([f'{label}-{i}-native.png',f'{label}-cairo-{i}.png',f'{label}-splash-{i}.png'])
for label in ['policy-narrow','policy-wide']:
 names.extend([label+'.ofd',label+'.pdf',label+'-native.png',label+'-freetype8x.png',label+'-cairo-1.png',label+'-cairo8x-downsampled.png',label+'-splash-1.png'])
for name in names:shutil.copyfile(work/name,target/name);files.append(target/name)
licenses=target/'licenses';licenses.mkdir(exist_ok=True)
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:
 shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,licenses/name);files.append(licenses/name)
shutil.copyfile(root/'LICENSE',licenses/'CODE-MIT-LICENSE');files.append(licenses/'CODE-MIT-LICENSE')
manifest={'commit':subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip(),'scope':'Owned multi-page stroke/clip/reflow/merge fixtures; separately licensed renamed Noto CJK OFL subset. Native640x480 complex mask passes;800x600 budget refusal explicit. Cairo1x Type3 text diagnostics retained including below-gate metrics; FreeType/native/Splash/Cairo8x gate results in acceptance.json. Full OFD parity/Windows/macOS/signing unverified.','files':[]}
for f in sorted(files):manifest['files'].append({'path':f.relative_to(target).as_posix(),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json')
archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
if archive.exists():
 with zipfile.ZipFile(archive)as z:
  assert z.testzip()is None
  for name in z.namelist():
   path=pathlib.PurePosixPath(name);assert not path.is_absolute()and'..'not in path.parts and path.parts[0]in['increment-05','increment-06','increment-07','increment-08','increment-09','increment-10','licenses'];old[name]=z.read(name)
previous={name:hashlib.sha256(data).hexdigest()for name,data in old.items()if not name.startswith('increment-10/')}
for f in files:old['increment-10/'+f.relative_to(target).as_posix()]=f.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for name,data in sorted(old.items()):z.writestr(name,data)
temp.replace(archive)
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 for name,sha in previous.items():assert hashlib.sha256(z.read(name)).hexdigest()==sha
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-10/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'newFiles':len(manifest['files']),'priorFilesPreserved':len(previous),'allArchiveFiles':len(old),'sha256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
