#!/usr/bin/env python3
"""Declared-sRGB PNG metadata: independent chunks, sample pairs and real documents.
This is not a general color-management or cross-backend pixel-parity test.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,io,json,os,struct,subprocess,sys,zipfile,zlib
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();(w/'java').mkdir();assets=a.assets.resolve()/'png-srgb';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,functionalPassed=False,metadataSamples=[],pairs=[],calls=[],pdfImages=[],pdfPages=0,pillowVersion=pillow_version,wholeLibraryVisualPassed=False)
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
 rgba=image(assets/'rgba8-expected.png').tobytes();rgb=bytes(v for i,v in enumerate(rgba)if i%4!=3);alpha=rgba[3::4]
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
 r['javaVersion']=subprocess.run(['java','-version'],capture_output=True,text=True,check=True).stderr.strip();subprocess.run(['java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',str(w/'java'),str(root/'tests/reference/PngSrgbReference.java')],check=True,capture_output=True)
 for row in json.loads((assets/'cases.json').read_text()):
  name=row['name'];source=assets/(name+'.png');bare=assets/(name+'-bare.png');rows=chunks(source.read_bytes());metadata={tag:data for tag,data in rows if tag in [b'sRGB',b'gAMA',b'cHRM']};assert metadata=={b'sRGB':b'\0',b'gAMA':struct.pack('>I',45455),b'cHRM':struct.pack('>8I',31270,32900,64000,33000,30000,60000,15000,6000)}
  assert[(tag,data)for tag,data in rows if tag not in metadata]==chunks(bare.read_bytes())
  output=w/(name+'-decoded.png');run(['decode-png',source,output]);assert image(output).tobytes()==image(assets/(name+'-expected.png')).tobytes()
  pillow=diff(image(source),image(bare),name+' metadata Pillow pair')
  for label,src in [('tagged',source),('bare',bare)]:subprocess.run(['java','-Djava.awt.headless=true','-cp',str(w/'java'),'PngSrgbReference',str(src),str(w/(name+'-'+label+'.rgba'))],check=True,capture_output=True)
  j=(w/(name+'-tagged.rgba')).read_bytes();jb=(w/(name+'-bare.rgba')).read_bytes();assert len(j)==len(jb);jd=[abs(x-y)for x,y in zip(j,jb)]
  r['metadataSamples'].append(dict(name=name,allNonColorChunksIdentical=True,decodedAuthoredSamplesExact=True,pillow=pillow,javaDifferentChannels=sum(x!=0 for x in jd),javaMaxError=max(jd),comparison='each independent decoder tagged vs bare, not Java/Pillow vs product raw samples'))
 for normalize in [False,True]:
  target=w/f'import-{normalize}.ofd';run(['convert-images',target,assets/'rgba8.png',*(['--normalize-png']if normalize else[])])
  with zipfile.ZipFile(target)as z:
   imgs=[z.read(n)for n in z.namelist()if n.endswith('.png')];assert len(imgs)==1
   if normalize:assert Image.open(io.BytesIO(imgs[0])).convert('RGBA').tobytes()==image(assets/'rgba8-expected.png').tobytes()
   else:assert imgs[0]==(assets/'rgba8.png').read_bytes()
 source=assets/'source.ofd';control=assets/'control.ofd';document('source',source,control,[(160,120)]*2)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)])
 for kind,ofd in [('actual',source),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',ofd])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)])
 base=chunks((assets/'rgba8-bare.png').read_bytes());gamma=(b'gAMA',struct.pack('>I',45455));srgb=(b'sRGB',b'\0');chroma=(b'cHRM',struct.pack('>8I',31270,32900,64000,33000,30000,60000,15000,6000))
 bads={'empty-srgb':[base[0],(b'sRGB',b''),*base[1:]],'invalid-intent':[base[0],(b'sRGB',b'\4'),*base[1:]],'duplicate-srgb':[base[0],srgb,srgb,*base[1:]],'late-srgb':[*base[:-1],srgb,base[-1]],'gamma-alone':[base[0],gamma,*base[1:]],'chroma-alone':[base[0],chroma,*base[1:]],'wrong-gamma':[base[0],srgb,(b'gAMA',struct.pack('>I',100000)),*base[1:]],'wrong-chroma':[base[0],srgb,(b'cHRM',bytes(32)),*base[1:]],'duplicate-gamma':[base[0],srgb,gamma,gamma,*base[1:]]}
 for name,rows in bads.items():
  src=w/(name+'.png');src.write_bytes(pack(rows));out=w/(name+'-out.png');run(['decode-png',src,out],1);assert not out.exists();out.write_bytes(b'preserved target');run(['decode-png',src,out],1);assert out.read_bytes()==b'preserved target'
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(x['differentChannels']==0 for x in r['pairs'])and all(x['pillow']['differentChannels']==0 and x['javaDifferentChannels']==0 for x in r['metadataSamples'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],calls=len(r['calls']),pairs=len(r['pairs']),metadataCases=len(r['metadataSamples']))))
raise SystemExit(0 if r['passed']else 1)
