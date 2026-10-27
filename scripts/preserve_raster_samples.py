#!/usr/bin/env python3
"""Preserve only authored/licensed raster acceptance outputs; retain every prior ZIP entry."""
import argparse,hashlib,json,pathlib,shutil,subprocess,zipfile
p=argparse.ArgumentParser();p.add_argument('--raster-work',required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.raster_work).resolve();report=json.loads((work/'acceptance.json').read_text());assert report['passed']and report['threshold']==.95
assert len(report['pages'])in[9,10];commit=subprocess.check_output(['git','-C',str(root),'rev-parse','HEAD'],text=True).strip();target=root/'artifacts/samples/increment-09';target.mkdir(parents=True,exist_ok=True)
names=['acceptance.json','arcs.ofd','arcs.pdf','arcs-native.png','arcs-analytic.png','arcs-poppler-1.png']
for label,count in [('narrow',5),('wide',3),('phases',1)]+([('ttf',1)]if any(r['case']=='ttf'for r in report['pages'])else[]):
 names.extend([label+'.ofd',label+'.pdf'])
 for i in range(1,count+1):names.extend([f'{label}-{i}-native.png',f'{label}-{i}-freetype8x.png',f'{label}-poppler-{i}.png'])
files=[]
for name in names:shutil.copyfile(work/name,target/name);files.append(target/name)
licenses=target/'licenses';licenses.mkdir(exist_ok=True);font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:shutil.copyfile(font/name,licenses/name);files.append(licenses/name)
shutil.copyfile(root/'LICENSE',licenses/'CODE-MIT-LICENSE');files.append(licenses/'CODE-MIT-LICENSE')
if any(r['case']=='ttf'for r in report['pages']):shutil.copyfile(root/'docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright',licenses/'Liberation-copyright-OFL.txt');files.append(licenses/'Liberation-copyright-OFL.txt')
manifest={'commit':commit,'scope':'Owned small-text/phase/filled-arc fixtures; unchanged licensed Noto derivative and optional unmodified audited Liberation font. Code MIT, font data separate OFL. Original failed increment08 diagnostic is retained unchanged in its historical directory.','files':[]}
for file in sorted(files):manifest['files'].append({'path':file.relative_to(target).as_posix(),'bytes':file.stat().st_size,'sha256':hashlib.sha256(file.read_bytes()).hexdigest()})
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files.append(target/'manifest.json')
archive=root/'artifacts/OFDRW.NET.samples.zip';old={}
if archive.exists():
 with zipfile.ZipFile(archive)as z:
  assert z.testzip()is None
  for name in z.namelist():
   path=pathlib.PurePosixPath(name);assert not path.is_absolute()and'..'not in path.parts and path.parts[0]in['increment-05','increment-06','increment-07','increment-08','increment-09','licenses'];old[name]=z.read(name)
previous={name:hashlib.sha256(data).hexdigest()for name,data in old.items()if not name.startswith('increment-09/')}
for file in files:old['increment-09/'+file.relative_to(target).as_posix()]=file.read_bytes()
temp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED)as z:
 for name,data in sorted(old.items()):z.writestr(name,data)
temp.replace(archive)
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 for name,sha in previous.items():assert hashlib.sha256(z.read(name)).hexdigest()==sha
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-09/'+entry['path'])).hexdigest()==entry['sha256']
print(json.dumps({'commit':commit,'sampleDirectory':str(target),'newFiles':len(manifest['files']),'priorFilesPreserved':len(previous),'allArchiveFiles':len(old),'archiveSha256':hashlib.sha256(archive.read_bytes()).hexdigest()}))
