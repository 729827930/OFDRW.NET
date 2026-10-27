#!/usr/bin/env python3
"""Preserve known authored flow examples and every previous sample archive entry."""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--layout-work',required=True);p.add_argument('--diagnostic-work');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.layout_work).resolve()
report=json.loads((work/'acceptance.json').read_text());assert report['passed'];pages=report['sample']['pages'];assert 1<=pages<=1000
commit=subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip();target=root/'artifacts/samples/increment-08';target.mkdir(parents=True,exist_ok=True)
names=['layout.ofd','layout.pdf','layout-freetype.png',*[f'layout-{i}.png'for i in range(1,pages+1)],'narrow.ofd','narrow.pdf','wide.ofd','wide.pdf','prose.txt','acceptance.json'];files=[]
for name in names:shutil.copyfile(work/name,target/name);files.append(target/name)
if a.diagnostic_work:
    source=pathlib.Path(a.diagnostic_work).resolve();diagnostics=target/'diagnostics';diagnostics.mkdir(exist_ok=True)
    for name in ['narrow-input.json','narrow.ofd','narrow.pdf','narrow-1.png','narrow-1-freetype8x.png','narrow-poppler-1.png','eightfold-pixels-report.json','pdf-pixels-report.json']:
        shutil.copyfile(source/name,diagnostics/name);files.append(diagnostics/name)
    (diagnostics/'README.txt').write_text('Known unaccepted native small-text accuracy diagnostic. narrow-1.png is native4x; narrow-1-freetype8x.png is independentreference; narrow-poppler-1.png is independently renderedPDF. Native IoU below0.95 on some pages; PDF passes. Root cause not established. Owned text and audited LayoutFont/OFL; see adjacent reports.\n');files.append(diagnostics/'README.txt')
license=target/'licenses';license.mkdir(exist_ok=True);font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:shutil.copyfile(font/name,license/name);files.append(license/name)
shutil.copyfile(root/'LICENSE',license/'CODE-MIT-LICENSE');files.append(license/'CODE-MIT-LICENSE')
manifest={'commit':commit,'scope':'Actual measured auto-flow of owned Chinese/Latin prose, image and basic table; no private inputs. Licensed renamed Noto derivative with separate OFL copyright/provenance.','files':[]}
for file in sorted(files):manifest['files'].append({'path':file.relative_to(target).as_posix(),'bytes':file.stat().st_size,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json')
archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
if archive.exists():
    with zipfile.ZipFile(archive)as z:
        assert z.testzip()is None
        for name in z.namelist():
            path=pathlib.PurePosixPath(name);assert not path.is_absolute()and'..'not in path.parts and path.parts[0]in['increment-05','increment-06','increment-07','increment-08','licenses'];old[name]=z.read(name)
for file in files:old['increment-08/'+file.relative_to(target).as_posix()]=file.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
    for name,data in sorted(old.items()):z.writestr(name,data)
temp.replace(archive)
with zipfile.ZipFile(archive)as z:
    assert z.testzip()is None
    for entry in manifest['files']:assert hashlib.sha256(z.read('increment-08/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'commit':commit,'sampleDirectory':str(target),'newFiles':len(manifest['files']),'allArchiveFiles':len(old),'archiveSha256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
