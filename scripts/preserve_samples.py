#!/usr/bin/env python3
"""Preserve only known authored acceptance outputs in ignored project artifacts.
Run after successful local acceptance and commit. No arbitrary file discovery,
upload, credential access or business input is involved.
"""
import argparse, hashlib, json, pathlib, shutil, subprocess, zipfile

p=argparse.ArgumentParser();p.add_argument('--pdf-work',required=True);p.add_argument('--images-work',required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
pdf=pathlib.Path(a.pdf_work).resolve();images=pathlib.Path(a.images_work).resolve()
for directory in [pdf,images]:assert json.loads((directory/'acceptance.json').read_text())['passed']is True
commit=subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip()
samples=root/'artifacts/samples';target=samples/'increment-06';target.mkdir(parents=True,exist_ok=True);selected=[]
for directory,names in [(pdf,['scenario.ofd','scenario.pdf','scenario-1.png','scenario-2.png','drawing.ofd','drawing.pdf','drawing-1.png']),
                         (images,['image-sample.ofd','image-sample.pdf','image-sample-1.png','image-sample-2.png','native-1.png','native-2.png','freetype-hscale.png','multi.ofd','multi.pdf','authored.jpg'])]:
    for name in names:shutil.copyfile(directory/name,target/name);selected.append(target/name)
for label,directory in [('pdf',pdf),('images',images)]:
    path=target/(label+'-acceptance.json');shutil.copyfile(directory/'acceptance.json',path);selected.append(path)
licenses=target/'licenses';licenses.mkdir(exist_ok=True)
fixture=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts'
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:shutil.copyfile(fixture/name,licenses/name);selected.append(licenses/name)
shutil.copyfile(root/'LICENSE',licenses/'CODE-MIT-LICENSE');selected.append(licenses/'CODE-MIT-LICENSE')
shared=samples/'licenses';shared.mkdir(exist_ok=True)
shared_files=[]
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json','CODE-MIT-LICENSE']:
    shutil.copyfile(licenses/name,shared/name);shared_files.append(shared/name)
manifest={'commit':commit,'scope':'Generated from authored pixels and licensed renamed OFL CJK font; test PDF/PNG samples, not full compatibility claims.',
          'fontLicense':'licenses/OFL.txt','files':[]}
for file in sorted(selected):
    manifest['files'].append({'path':file.relative_to(target).as_posix(),'bytes':file.stat().st_size,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
selected.append(target/'manifest.json')
# Only this explicit historical allowlist can enter the archive beside new outputs.
legacy=[samples/'increment-05'/name for name in ['scenario.ofd','scenario.pdf','scenario-1.png','scenario-2.png','drawing.ofd','drawing.pdf','drawing-1.png','acceptance.json','manifest.json']]
archive_files=selected+shared_files+[f for f in legacy if f.is_file()]
archive=root/'artifacts/OFDRW.NET.samples.zip';temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED)as z:
    for file in sorted(archive_files):z.write(file,file.relative_to(samples).as_posix())
temporary.replace(archive)
with zipfile.ZipFile(archive)as z:
    assert z.testzip()is None
    for entry in manifest['files']:assert hashlib.sha256(z.read('increment-06/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'commit':commit,'samples':str(target),'archive':str(archive),'sha256':hashlib.sha256(archive.read_bytes()).hexdigest(),'verifiedFiles':len(manifest['files'])}))
