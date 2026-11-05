#!/usr/bin/env python3
"""Embedded ICC PNG: independent LittleCMS transform, exact streams and real documents.
This is not a general color-management or cross-backend pixel-parity test.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,io,json,os,struct,subprocess,sys,zipfile,zlib
from pathlib import Path
from PIL import Image,ImageCms,features,__version__ as pillow_version
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'png-icc';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,functionalPassed=False,iccSamples=[],pairs=[],calls=[],pdfImages=[],pdfPages=0,pillowVersion=pillow_version,littleCmsVersion=features.version_module("littlecms2"),wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr)
def image(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def diff(x,y,label):
 assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0)
def chunks(raw):
 assert raw[:8]==b'\x89PNG\r\n\x1a\n';out=[];at=8
 while at<len(raw):
  n=struct.unpack_from('>I',raw,at)[0];tag=raw[at+4:at+8];data=raw[at+8:at+8+n];assert zlib.crc32(tag+data)==struct.unpack_from('>I',raw,at+8+n)[0];out.append((tag,data));at+=12+n
 assert at==len(raw);return out
def pack(rows):return b'\x89PNG\r\n\x1a\n'+b''.join(struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))for tag,data in rows)
def drawn(stream,res,reader,depth=0):
 assert depth<16;out=[]
 for values,op in ContentStream(stream,reader).operations:
  if op!=b'Do':continue
  item=res['/XObject'][values[0]].get_object()
  if item.get('/Subtype')=='/Image':out.append(item)
  elif item.get('/Subtype')=='/Form':out+=drawn(item,item.get('/Resources',res),reader,depth+1)
 return out
def document(label,actual,control,dimensions):
 rgba=image(assets/'rgba-converted.png').tobytes();rgb=bytes(v for i,v in enumerate(rgba)if i%4!=3);alpha=rgba[3::4]
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf,'--flatten-annotations']);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(dimensions)
  for i,(width,height)in enumerate(dimensions,1):
   page=reader.pages[i-1];assert'中文表单'in''.join(page.extract_text().split());r['pdfPages']+=1;images=drawn(page['/Contents'],page['/Resources'],reader);assert images
   for item in images:
    assert(item['/Width'],item['/Height'],item['/BitsPerComponent'],item['/ColorSpace'])==(3,2,8,'/DeviceRGB');assert item.get_data()==rgb;assert item['/SMask'].get_object().get_data()==alpha
   r['pdfImages'].append(dict(label=label,kind=kind,page=i,imageDo=len(images),rawRGBAndAlphaExact=True))
   prefix=w/f'{label}-{kind}-{i}';run(['render',ofd,i,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,i,2,prefix.with_suffix('.svg'),'--flatten-annotations']);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for i in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:r['pairs'].append(diff(image(w/f'{label}-actual-{i}{suffix}'),image(w/f'{label}-control-{i}{suffix}'),f'{label}/{i}/{backend}'))
try:
 profile=(assets/'linear-rgb.icc').read_bytes();cms=ImageCms.ImageCmsProfile(io.BytesIO(profile));target=ImageCms.createProfile('sRGB')
 for row in json.loads((assets/'cases.json').read_text()):
  name=row['name'];source=assets/(name+'.png');bare=assets/(name+'-bare.png');rows=chunks(source.read_bytes());icc=[data for tag,data in rows if tag==b'iCCP'];assert len(icc)==1;assert icc[0].startswith(b'ICC\0\0');assert zlib.decompress(icc[0][5:])==profile;assert[(tag,data)for tag,data in rows if tag!=b'iCCP']==chunks(bare.read_bytes())
  output=w/(name+'-decoded.png');run(['decode-png',source,output]);actual=image(output);assert actual.tobytes()==image(assets/(name+'-converted.png')).tobytes()
  original=image(bare);expected=ImageCms.profileToProfile(original.convert('RGB'),cms,target,renderingIntent=1,outputMode='RGB').convert('RGBA');expected.putalpha(original.getchannel('A'));expected.save(w/(name+'-lcms.png'))
  result=diff(actual,expected,name+' LittleCMS relative colorimetric');result.update(alphaUnchanged=actual.getchannel('A').tobytes()==original.getchannel('A').tobytes());assert result['alphaUnchanged'];r['iccSamples'].append(result)
 for normalize in [False,True]:
  target=w/f'import-{normalize}.ofd';run(['convert-images',target,assets/'rgba.png',*(['--normalize-png']if normalize else[])])
  with zipfile.ZipFile(target)as z:
   imgs=[z.read(n)for n in z.namelist()if n.endswith('.png')];assert len(imgs)==1
   if normalize:assert Image.open(io.BytesIO(imgs[0])).convert('RGBA').tobytes()==image(assets/'rgba-converted.png').tobytes()
   else:assert imgs[0]==(assets/'rgba.png').read_bytes()
 source=assets/'source.ofd';control=assets/'control.ofd';document('source',source,control,[(160,120)]*2)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)])
 for kind,ofd in [('actual',source),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',ofd])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)])
 base=chunks((assets/'rgba-bare.png').read_bytes());valid=b'ICC\0\0'+zlib.compress(profile);icc=(b'iCCP',valid)
 bads={'duplicate-icc':[base[0],icc,icc,*base[1:]],'icc-srgb':[base[0],icc,(b'sRGB',b'\0'),*base[1:]],'late-icc':[*base[:-1],icc,base[-1]],'trailing-zlib':[base[0],(b'iCCP',valid+b'\0'),*base[1:]],'invalid-keyword':[base[0],(b'iCCP',b' bad\0\0'+zlib.compress(profile)),*base[1:]]}
 for name,rows in bads.items():
  src=w/(name+'.png');src.write_bytes(pack(rows));out=w/(name+'-out.png');run(['decode-png',src,out],1);assert not out.exists();out.write_bytes(b'preserved target');run(['decode-png',src,out],1);assert out.read_bytes()==b'preserved target'
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(x['differentChannels']==0 for x in r['pairs'])and all(x['differentChannels']==0 for x in r['iccSamples'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],calls=len(r['calls']),pairs=len(r['pairs']),iccCases=len(r['iccSamples']))))
raise SystemExit(0 if r['passed']else 1)
