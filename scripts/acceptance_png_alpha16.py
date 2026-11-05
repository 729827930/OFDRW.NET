#!/usr/bin/env python3
"""PNG16 Alpha raw-word reference and complete Chinese document controls.
No browser, alternate Home, SDK invocation or network is used here.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,struct,subprocess,sys,zipfile,zlib
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'png-alpha16';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,strictPillowSurfacePassed=False,passed=False,calls=[],rawReferences=[],surface=[],legacy=[],pairs=[],pdfImages=[],pdfTextPages=0,wholeLibraryVisualPassed=False,browserCalls=0,pillowVersion=pillow_version)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def picture(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def difference(a,b,label):
 assert a.size==b.size;values=[abs(x-y)for x,y in zip(a.tobytes(),b.tobytes())];return dict(label=label,differentChannels=sum(x!=0 for x in values),maxChannelError=max(values),tolerance=0)
def pair(a,b,label):
 v=difference(picture(a),picture(b),label);r['pairs'].append(v);assert v['differentChannels']==0,v

def drawn_images(stream,res,reader,depth=0):
 assert depth<16;images=[]
 for operands,operator in ContentStream(stream,reader).operations:
  if operator!=b'Do':continue
  obj=res['/XObject'][operands[0]].get_object()
  if obj.get('/Subtype')=='/Image':images.append(obj)
  elif obj.get('/Subtype')=='/Form':images.extend(drawn_images(obj,obj.get('/Resources',res),reader,depth+1))
 return images

def emit(label,actual,control,dims,rgba):
 expectedRGB=bytes(v for i,v in enumerate(rgba)if i%4!=3);expectedAlpha=rgba[3::4]
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf,'--flatten-annotations']);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(dims)
  for i,(width,height)in enumerate(dims):
   page=reader.pages[i];assert'中文表单'in''.join(page.extract_text().split());r['pdfTextPages']+=1
   images=drawn_images(page['/Contents'],page['/Resources'],reader)
   for img in images:
    assert(img['/Width'],img['/Height'])==(9,9)and img['/ColorSpace']=='/DeviceRGB'and img['/BitsPerComponent']==8
    assert img.get_data()==expectedRGB and img['/SMask'].get_object().get_data()==expectedAlpha
   r['pdfImages'].append(dict(label=label,kind=kind,page=i+1,actualImageDo=len(images),rawRGBAndSMaskExact=True))
   prefix=w/f'{label}-{kind}-{i+1}';run(['render',ofd,i+1,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,i+1,2,prefix.with_suffix('.svg'),'--flatten-annotations']);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/f'{prefix.name}-svg.png')
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i+1),'-l',str(i+1),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/f'{prefix.name}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for i in range(len(dims)):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:pair(w/f'{label}-actual-{i+1}{suffix}',w/f'{label}-control-{i+1}{suffix}',f'{label} page{i+1} {backend}')

def chunk(tag,data):return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))
def png(width,height,typ,raw,depth=16,extra=None):
 return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',width,height,depth,typ,0,0,0))+(chunk(*extra)if extra else b'')+chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b'')
try:
 r['ffmpegVersion']=subprocess.check_output(['ffmpeg','-version'],text=True).splitlines()[0]
 cases=json.loads((assets/'cases.json').read_text())
 for row in cases:
  name=row['name'];src=assets/(name+'.png');raw=src.read_bytes();assert hashlib.sha256(raw).hexdigest()==row['sha256'];words=list(struct.unpack('>'+'H'*(len((assets/(name+'.words')).read_bytes())//2),(assets/(name+'.words')).read_bytes()));expectedWords=words if row['type']==6 else [v for i in range(0,len(words),2)for v in [words[i],words[i],words[i],words[i+1]]];expected16=struct.pack('>'+'H'*len(expectedWords),*expectedWords)
  v=subprocess.run(['ffmpeg','-v','error','-i',str(src),'-f','rawvideo','-pix_fmt','rgba64be','-threads','1','-'],capture_output=True,timeout=120);assert v.returncode==0,v.stderr;assert v.stdout==expected16;expected=bytes(x>>8 for x in expectedWords);assert picture(assets/(name+'-expected.png')).tobytes()==expected
  out=w/(name+'-decoded.png');run(['decode-png',src,out]);assert picture(out).tobytes()==expected;surface=difference(picture(src),picture(out),name+' PillowRGBA');r['surface'].append(surface);r['rawReferences'].append(dict(name=name,original16BitWordsExact=True,highByteRGBA8Exact=True,hiddenRGBRetained=expected[:3]!=bytes(3)and expected[3]==0))
  run(['convert-images',w/(name+'.ofd'),src]);run(['convert-images',w/(name+'-normalized.ofd'),src,'--normalize-png'])
  for label,normalized in [(name,False),(name+'-normalized',True)]:
   with zipfile.ZipFile(w/(label+'.ofd'))as z:
    payloads=[z.read(n)for n in z.namelist()if n.endswith('.png')];assert len(payloads)==1
    if normalized:assert payloads[0][24]==8 and Image.open(io.BytesIO(payloads[0])).convert('RGBA').tobytes()==expected
    else:assert payloads[0]==raw
 for src in sorted((root/'samples/documents/png16').glob('png16-*-*-*.png')):
  if src.name.endswith('-rgba8.png'):continue
  expected=src.with_name(src.stem+'-rgba8.png');assert expected.exists();out=w/('legacy-'+src.name);run(['decode-png',src,out]);assert picture(out).tobytes()==picture(expected).tobytes();r['legacy'].append(dict(name=src.name,currentVsFrozenRGBA8Exact=True))
 assert len(r['legacy'])==8
 source=assets/'source.ofd';control=assets/'control.ofd';rgba=picture(assets/'type6-adam1-expected.png').tobytes();emit('source',source,control,[(160,120)]*2,rgba)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,src in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',src])
 emit('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)],rgba)
 for kind,src in [('actual',source),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',src])
 emit('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)],rgba)
 bads={}
 for typ in [4,6]:
  n=5 if typ==4 else 9
  for label,raw in [('short',bytes(n-1)),('extra',bytes(n+1)),('filter',bytes([5])+bytes(n-1))]:bads[f't{typ}-{label}']=png(1,1,typ,raw)
  bads[f't{typ}-key']=png(1,1,typ,bytes(n),extra=(b'tRNS',bytes(2 if typ==4 else 6)));bads[f't{typ}-gamma']=png(1,1,typ,bytes(n),extra=(b'gAMA',b'\0\0\0\1'))
 bads['preinflate-budget']=png(2097153,1,6,b'')
 for label,raw in bads.items():
  src=w/('refused-'+label+'.png');src.write_bytes(raw);out=w/('refused-'+label+'-out.png');run(['decode-png',src,out],1);assert not out.exists();out.write_bytes(b'preserved target');run(['decode-png',src,out],1);assert out.read_bytes()==b'preserved target'
 # Two old negative fixtures now have actual supported semantics; keep exact input, not a skipped check.
 for typ,n in [(4,5),(6,9)]:
  src=w/f'formerly-unsupported-{typ}.png';src.write_bytes(png(1,1,typ,bytes(n)));out=w/f'formerly-unsupported-{typ}-out.png';run(['decode-png',src,out]);assert picture(out).tobytes()==bytes(4)
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['strictPillowSurfacePassed']=all(v['differentChannels']==0 for v in r['surface']);r['passed']=r['functionalPassed']and r['strictPillowSurfacePassed']
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(functionalPassed=r['functionalPassed'],strictPillowSurfacePassed=r['strictPillowSurfacePassed'],calls=len(r['calls']),pairs=len(r['pairs']),rawReferences=len(r['rawReferences']))))
raise SystemExit(0 if r['passed']else 1)
