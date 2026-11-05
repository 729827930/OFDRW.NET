#!/usr/bin/env python3
"""Independent Pillow/libTIFF pixel, pypdf RGB/SMask/text and same-backend controls.
No product decoder used for expected values. No SDK, browser, network or deployment.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,os,sys,json,subprocess,zipfile,io,xml.etree.ElementTree as E,importlib.metadata
from PIL import Image,features
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();fixtures=root/'tests/Ofdrw.Tests/Fixtures/RgbaTiff';assets=a.assets.resolve()/'rgba-tiff'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
q='{http://www.ofdspec.org/2016}';report=dict(passed=False,calls=[],pixels=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},libtiff=features.version('libtiff'),wholeLibraryVisualPassed=False)
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
try:
 m=json.loads((fixtures/'manifest.json').read_text())
 for c in m['cases']:
  with Image.open(fixtures/(c['name']+'.tif'))as im:im.load();size=im.size;rgba=im.convert('RGBA').tobytes()
  expected=bytes.fromhex(c['rgba']);assert size==(c['width'],c['height']);diff=[abs(x-y)for x,y in zip(rgba,expected)];report['pixels'].append(dict(name=c['name'],pillowDifferentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),tolerance=0))
  out=w/(c['name']+'.ofd');run(['convert-images',out,fixtures/(c['name']+'.tif'),'--page',80,60,'--ppm',2]);pngs=[b for n,b in parts(out).items()if n.endswith('.png')];assert len(pngs)==1
  with Image.open(io.BytesIO(pngs[0]))as im:assert im.size==size and im.convert('RGBA').tobytes()==expected
  report['pixels'][-1]['productImportedExact']=True
 # Preserve both full-page alpha inputs in multipage conversion.
 run(['convert-images',w/'document.ofd',fixtures/'document.tif','--expand-tiff-pages','--page',80,60,'--ppm',2]);images=[Image.open(io.BytesIO(b)).convert('RGBA').tobytes()for n,b in parts(w/'document.ofd').items()if n.endswith('.png')];assert sorted(images)==sorted(bytes.fromhex(c['rgba'])for c in m['document'])
 for f in sorted(fixtures.glob('bad-*.tif')):
  out=w/(f.stem+'.ofd');run(['convert-images',out,f,'--expand-tiff-pages'],1);assert not out.exists()
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['convert-images',sentinel,fixtures/'document.tif','--expand-tiff-pages'],1);assert sentinel.read_bytes()==b'caller sentinel'
 run(['convert-images',w/'no-expand.ofd',fixtures/'document.tif'],1);assert not(w/'no-expand.ofd').exists()
 # Independently replace every embedded TIFF by Pillow-decoded PNG; source resource IDs/geometry untouched.
 source=parts(assets/'source.ofd');control=dict(source);expected_images=[]
 for n,b in source.items():
  if n.endswith('.tif')or b[:4]in[b'II*\0',b'MM\0*']:
   with Image.open(io.BytesIO(b))as im:im.load();im=im.convert('RGBA');expected_images.append((im.size,im.tobytes()));buf=io.BytesIO();im.save(buf,format='PNG');control[n]=buf.getvalue()
 for n,b in source.items():
  if n.endswith('.xml'):
   x=E.fromstring(b);changed=False
   for media in x.iter(q+'MultiMedia'):
    if media.get('Format')in['TIFF','TIF']:media.set('Format','PNG');changed=True
   if changed:control[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 assert len(expected_images)==2
 with zipfile.ZipFile(w/'control.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,b in control.items():z.writestr(n,b)
 def pdf_images(resources):
  for ref in resources.get('/XObject',{}).values():
   obj=ref.get_object()
   if obj.get('/Subtype')=='/Image':yield obj
   elif '/Resources'in obj:yield from pdf_images(obj['/Resources'])
 def pages(name,path,sizes):
  out=w/(name+'.pdf');run(['convert-pdf',path,out]);doc=PdfReader(out,strict=True);assert len(doc.pages)==len(sizes)
  seen=set()
  for i,(width,height)in enumerate(sizes,1):
   page=doc.pages[i-1];assert ''.join((page.extract_text()or'').split())=='中文表单';report['pdfPages']+=1
   for im in pdf_images(page['/Resources']):
    found=[]
    for k,(size,rgba)in enumerate(expected_images):
     if(im['/Width'],im['/Height'])==size and im.get_data()==bytes(v for j,v in enumerate(rgba)if j%4!=3)and '/SMask'in im and im['/SMask'].get_data()==rgba[3::4]:found.append(k)
    assert found;seen.update(found)
   run(['render',path,i,width,height,w/f'{name}-{i}.png']);run(['export-svg',path,i,2,w/f'{name}-{i}.svg']);validate((w/f'{name}-{i}.svg').read_bytes());render(w/f'{name}-{i}.svg',w/f'{name}-{i}-svg.png')
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x',str(width),'-scale-to-y',str(height),str(out),str(w/f'{name}-{i}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
  assert seen=={0,1}
 pages('actual',assets/'source.ofd',[(160,120)]*2);pages('control',w/'control.ofd',[(160,120)]*2);pages('edited',assets/'edited.ofd',[(120,160),(160,120)]);pages('merged',assets/'merged.ofd',[(120,160),(160,120)])
 for i in[1,2]:
  for suffix in['.png','-svg.png','-cairo.png']:
   for label,left,right in[(f'actual-control{i}',f'actual-{i}',f'control-{i}'),(f'merge{i}',f'merged-{i}',('edited-'if i==1 else'actual-')+str(i))]:
    with Image.open(w/(left+suffix))as im:ls=im.size;lb=im.convert('RGBA').tobytes()
    with Image.open(w/(right+suffix))as im:rs=im.size;rb=im.convert('RGBA').tobytes()
    assert ls==rs;diff=[abs(x-y)for x,y in zip(lb,rb)];report['pairs'].append(dict(label=label+suffix,differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),tolerance=0))
 report['functionalPassed']=True;report['passed']=all(p['pillowDifferentChannels']==0 for p in report['pixels'])and all(p['differentChannels']==0 for p in report['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
