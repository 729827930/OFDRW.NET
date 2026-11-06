#!/usr/bin/env python3
"""Independent Pillow/libTIFF pixel, pypdf RGB/SMask/text and same-backend controls.
No product decoder used for expected values. No SDK, browser, network or deployment.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,os,sys,json,subprocess,zipfile,io,math,ctypes,ctypes.util,xml.etree.ElementTree as E,importlib.metadata
from PIL import Image,features
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();fixtures=root/'tests/Ofdrw.Tests/Fixtures/GrayAlphaTiff';assets=a.assets.resolve()/'gray-alpha-tiff'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
q='{http://www.ofdspec.org/2016}';report=dict(passed=False,calls=[],pixels=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},libtiff=features.version('libtiff'),wholeLibraryVisualPassed=False)
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
lib=ctypes.CDLL(ctypes.util.find_library('tiff'));lib.TIFFOpen.argtypes=[ctypes.c_char_p,ctypes.c_char_p];lib.TIFFOpen.restype=ctypes.c_void_p;lib.TIFFClose.argtypes=[ctypes.c_void_p];lib.TIFFScanlineSize64.argtypes=[ctypes.c_void_p];lib.TIFFScanlineSize64.restype=ctypes.c_uint64;lib.TIFFReadScanline.argtypes=[ctypes.c_void_p,ctypes.c_void_p,ctypes.c_uint32,ctypes.c_uint16];lib.TIFFReadScanline.restype=ctypes.c_int
sys.path.insert(0,str(root/'tests/reference'));from generate_rgba_tiff import oriented
cases=json.loads((fixtures/'manifest.json').read_text())['cases'];bybytes={(fixtures/(c['name']+'.tif')).read_bytes():c for c in cases}
def reference(path):
 c=bybytes[path.read_bytes()];handle=lib.TIFFOpen(os.fsencode(path),b'r');assert handle
 try:
  assert lib.TIFFScanlineSize64(handle)==14
  rows=[]
  for y in range(5):
   row=ctypes.create_string_buffer(14);assert lib.TIFFReadScanline(handle,row,y,0)==1;rows.append(row.raw)
  raw=b''.join(rows);assert raw==bytes.fromhex(c['grayAlpha'])
 finally:lib.TIFFClose(handle)
 rgba=bytearray()
 for i in range(0,len(raw),2):
  v=(255-raw[i]if c['photo']==0 else raw[i])/255;gray=math.floor(255*(12.92*v if v<=0.0031308 else 1.055*v**(1/2.4)-0.055)+0.5);rgba.extend([gray]*3+[raw[i+1]])
 data,width,height=oriented(bytes(rgba),7,5,c['orientation']);assert data==bytes.fromhex(c['rgba']);return (width,height),data

try:
 m=json.loads((fixtures/'manifest.json').read_text())
 for c in m['cases']:
  file=fixtures/(c['name']+'.tif');size,expected=reference(file);row=dict(name=c['name'],libtiffRawAndFormulaExact=True,tolerance=0)
  try:
   with Image.open(file)as im:im.load();rgba=im.convert('RGBA').tobytes()
   diff=[abs(x-y)for x,y in zip(rgba,expected)];row.update(pillowDifferentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff))
  except Exception as e:row.update(pillowError=type(e).__name__+': '+str(e))
  report['pixels'].append(row)
  out=w/(c['name']+'.ofd');run(['convert-images',out,fixtures/(c['name']+'.tif'),'--page',80,60,'--ppm',2]);pngs=[b for n,b in parts(out).items()if n.endswith('.png')];assert len(pngs)==1
  with Image.open(io.BytesIO(pngs[0]))as im:assert im.size==size and im.convert('RGBA').tobytes()==expected
  report['pixels'][-1]['productImportedExact']=True
 for f in sorted(fixtures.glob('bad-*.tif')):
  out=w/(f.stem+'.ofd');run(['convert-images',out,f],1);assert not out.exists()
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['convert-images',sentinel,fixtures/'bad-associated.tif'],1);assert sentinel.read_bytes()==b'caller sentinel'
 # Independently replace every embedded TIFF by Pillow-decoded PNG; source resource IDs/geometry untouched.
 source=parts(assets/'source.ofd');control=dict(source);expected_images=[]
 for n,b in source.items():
  if n.endswith('.tif')or b[:4]in[b'II*\0',b'MM\0*']:
   c=bybytes[b];size,data=reference(fixtures/(c['name']+'.tif'));expected_images.append((size,data));im=Image.frombytes('RGBA',size,data);buf=io.BytesIO();im.save(buf,format='PNG');control[n]=buf.getvalue()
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
 report['functionalPassed']=all(p['differentChannels']==0 for p in report['pairs']);report['scope']='39libTIFF raw scanlines plus independent linearGray-to-sRGB formula; direct Pillow strict comparison retained separately, not relaxed';report['passed']=all(p.get('pillowDifferentChannels')==0 for p in report['pixels'])and all(p['differentChannels']==0 for p in report['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
