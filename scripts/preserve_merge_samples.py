#!/usr/bin/env python3
"""Keep explicit owned increment07 examples; retain prior sample archive entries.
No upload or arbitrary filesystem discovery. Run after local commit and passed acceptance.
"""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--merge-work',required=True);a=p.parse_args()
root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.merge_work).resolve()
assert json.loads((work/'acceptance.json').read_text())['passed']is True
commit=subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip()
target=root/'artifacts/samples/increment-07';target.mkdir(parents=True,exist_ok=True)
names=['merged.ofd','merged.pdf',*[f'merged-{i}.png'for i in range(1,6)],'a/same.ofd','b/same.ofd','cjk-clip.ofd','cjk-clip-freetype.png',
       'plain.jpg','linear-profile.jpg','plain.png','linear-profile.png',*[f'stroke-{name}{suffix}'for name in ['path','text','shear','large-text']for suffix in ['.pdf','-1.png']]]
selected=[]
for name in names:
    path=target/name;path.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(work/name,path);selected.append(path)
shutil.copyfile(work/'acceptance.json',target/'acceptance.json');selected.append(target/'acceptance.json')
licenses=target/'licenses';licenses.mkdir(exist_ok=True);fixture=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts'
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:
    shutil.copyfile(fixture/name,licenses/name);selected.append(licenses/name)
for source,name in [(root/'LICENSE','CODE-MIT-LICENSE'),(root/'docs/verification/increment-03-test-tool-notices/Pillow/LICENSE','Pillow-LCMS-LICENSE')]:
    shutil.copyfile(source,licenses/name);selected.append(licenses/name)
font=json.loads((work/'acceptance.json').read_text())['licensedFont']
(licenses/'merge-font-derivative.json').write_text(json.dumps({'source':font,'method':'scripts/acceptance_merge.py: renamed CFF/name font; x outlines/hmtx advances/bearings scaled0.8, original copyright/OFL retained; no new font source'},ensure_ascii=False,indent=2)+'\n');selected.append(licenses/'merge-font-derivative.json')
manifest={'commit':commit,'scope':'Owned3input/5page merge, real different licensed CJK outlines, authored JPEG/ICC and clip examples; no business/private input','files':[]}
for file in sorted(selected):manifest['files'].append({'path':file.relative_to(target).as_posix(),'bytes':file.stat().st_size,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');selected.append(target/'manifest.json')
archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
if archive.exists():
    with zipfile.ZipFile(archive)as z:
        assert z.testzip()is None
        for name in z.namelist():
            path=pathlib.PurePosixPath(name);assert not path.is_absolute()and'..'not in path.parts
            assert path.parts[0]in['increment-05','increment-06','increment-07','licenses']
            old[name]=z.read(name)
for file in selected:old['increment-07/'+file.relative_to(target).as_posix()]=file.read_bytes()
temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED)as z:
    for name,data in sorted(old.items()):z.writestr(name,data)
temporary.replace(archive)
with zipfile.ZipFile(archive)as z:
    assert z.testzip()is None
    for entry in manifest['files']:assert hashlib.sha256(z.read('increment-07/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'commit':commit,'sampleDirectory':str(target),'sampleArchive':str(archive),'verifiedNewFiles':len(manifest['files']),'totalArchiveFiles':len(old),'sha256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
