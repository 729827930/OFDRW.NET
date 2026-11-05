#!/usr/bin/env python3
"""PNG Gray16/RGB16 raw independent reference and real published OFD workflows.
FFmpeg RGBA64BE plus explicit fixed high-byte policy is independent of Pillow's8-bit surface API.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,struct,subprocess,sys,zipfile,zlib,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],rawReferences=[],pillowSurfaceObservations=[],pairs=[],browserCalls=0,push=False,deployment=False,pillowVersion=pillow_version)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def picture(raw):
 with Image.open(io.BytesIO(raw))as im:return im.convert('RGBA').copy()
def difference(x,y,label):
 assert x.size==y.size,(label,x.size,y.size);ds=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0)
def stored(path):
 import posixpath
 with zipfile.ZipFile(path)as z:
  found=[]
  for n in z.namelist():
   if not n.endswith('.xml'):continue
   x=E.fromstring(z.read(n))
   if x.tag!=q+'Res':continue
   base=posixpath.normpath(posixpath.join(posixpath.dirname(n),x.get('BaseLoc','.')))
   for e in x.iter(q+'MultiMedia'):
    loc=e.find(q+'MediaFile').text;target=posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc));assert e.get('Format')=='PNG';found.append(z.read(target))
  assert len(found)==1;return found[0]
def pair(x,y,label):
 row=difference(picture(x.read_bytes()),picture(y.read_bytes()),label);report['pairs'].append(row);assert row['differentChannels']==0,row
def chunk(tag,data):return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data))
def png(width,height,kind,raw,extra=None):
 h=struct.pack('>IIBBBBB',width,height,16,kind,0,0,0);return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',h)+(chunk(*extra)if extra else b'')+chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b'')
def emit(label,actual,control,width,height,pages):
 for kind,ofd in [('actual',actual),('control',control)]:
  prefix=w/f'{label}-{kind}';run(['convert-pdf',ofd,prefix.with_suffix('.pdf'),'--flatten-annotations']);pdf=PdfReader(prefix.with_suffix('.pdf'),strict=True);assert len(pdf.pages)==pages and all('中文表单'in''.join(p.extract_text().split())for p in pdf.pages);run(['render',ofd,1,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,1,2,prefix.with_suffix('.svg'),'--flatten-annotations']);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/f'{prefix.name}-svg.png');v=subprocess.run(['pdftocairo','-png','-singlefile','-f','1','-l','1','-scale-to-x',str(width),'-scale-to-y',str(height),str(prefix.with_suffix('.pdf')),str(w/f'{prefix.name}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for suffix,backend in [('.png','Native'),('-cairo.png','Cairo'),('-svg.png','RSVG')]:pair(w/f'{label}-actual{suffix}',w/f'{label}-control{suffix}',label+' '+backend)
try:
 version=subprocess.run(['ffmpeg','-version'],capture_output=True,text=True,check=True).stdout.splitlines()[0];report['ffmpegVersion']=version
 for typ in [0,2]:
  for adam in [0,1]:
   for key in [0,1]:
    label=f'png16-{typ}-{adam}-{key}';src=a.assets/(label+'.png');before=src.read_bytes();reference=subprocess.run(['ffmpeg','-v','error','-i',str(src),'-f','rawvideo','-pix_fmt','rgba64be','-threads','1','-'],capture_output=True,timeout=120);assert reference.returncode==0,reference.stderr;assert len(reference.stdout)==9*9*8;expected=reference.stdout[::2];run(['decode-png',src,w/(label+'-decoded.png')]);actual=picture((w/(label+'-decoded.png')).read_bytes());assert actual.tobytes()==expected;assert picture((a.assets/(label+'-rgba8.png')).read_bytes()).tobytes()==expected
    if key:assert expected[3]==0 and expected[7]==255 and expected[:3]==expected[4:7]
    with Image.open(src)as original:
     if typ==0:assert list(original.getdata())==list(struct.unpack('>'+'H'*(9*9*4),reference.stdout))[::4]
     surface=original.convert('RGBA');observation=difference(actual,surface,label+' Pillow convertRGBA');report['pillowSurfaceObservations'].append(observation);surface.save(w/(label+'-pillow-surface.png'))
    Image.frombytes('RGBA',(9,9),expected).save(w/(label+'-ffmpeg-upper.png'));report['rawReferences'].append(dict(label=label,rawRGBA64Sha256=hashlib.sha256(reference.stdout).hexdigest(),exactHighByteRGBA8=True,fullWordTrns=bool(key),grayRawPillowAlsoMatched=typ==0))
    source_ofd=w/(label+'.ofd');normalized=w/(label+'-normalized.ofd');run(['convert-images',source_ofd,src]);run(['convert-images',normalized,src,'--normalize-png']);assert stored(source_ofd)==before;encoded=stored(normalized);assert encoded[24]==8 and picture(encoded).tobytes()==expected and src.read_bytes()==before
 source=a.assets/'png16.ofd';control=a.assets/'png16-control.ofd';emit('original',source,control,160,120,2)
 edit=dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'edit.json').write_text(json.dumps(edit)+'\n')
 for kind,src in [('actual',source),('control',control)]:run(['edit-ofd',w/'edit.json',w/f'edited-{kind}.ofd',src])
 emit('edited',w/'edited-actual.ofd',w/'edited-control.ofd',120,160,3)
 crop=dict(modificationDate='2026-11-05',operations=[dict(action='crop',page=1,box=[5,10,70,45])]);(w/'crop.json').write_text(json.dumps(crop)+'\n')
 for kind,src in [('actual',source),('control',control)]:run(['edit-ofd',w/'crop.json',w/f'cropped-{kind}.ofd',src])
 emit('cropped',w/'cropped-actual.ofd',w/'cropped-control.ofd',140,90,2)
 run(['merge-ofd',w/'merged.ofd',w/'edited-actual.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations']);assert len(PdfReader(w/'merged.pdf',strict=True).pages)==5
 bads={'alpha16':png(1,1,6,b'\0'*9),'grayAlpha16':png(1,1,4,b'\0'*5),'indexed16':png(1,1,3,b'\0'*3),'short':png(1,1,0,b'\0'*2),'extra':png(1,1,0,b'\0'*4),'filter':png(1,1,0,b'\5\0\0'),'byte-budget':png(16*1024*1024//6+1,1,2,b''),'gamma':png(1,1,0,b'\0'*3,(b'gAMA',b'\0\0\0\1'))}
 for label,raw in bads.items():
  src=w/f'refused-{label}.png';src.write_bytes(raw);target=w/f'output-{label}.png'
  for exists in [False,True]:
   if exists:target.write_bytes(b'preserved-target')
   v=run(['decode-png',src,target],1);assert target.read_bytes()==b'preserved-target'if exists else not target.exists()
   if label=='byte-budget':assert'envelope'in v.stderr
 # Same original64 valid Gray16 black input; its old Unsupported assertion was superseded,
 # while the first1484/1485 failure remains frozen separately.
 run(['decode-png',a.assets/'original64-gray16.png',w/'original64-decoded.png']);assert picture((w/'original64-decoded.png').read_bytes()).tobytes()==bytes([0,0,0,255])
 assert not list((w/'clean').iterdir());surface_ok=all(v['differentChannels']==0 for v in report['pillowSurfaceObservations']);report.update(functionalPassed=True,raw16ReferencesPassed=True,strictSameBackendControlsPassed=True,strictPillowSurfacePassed=surface_ok,acceptancePassed=surface_ok,scope='Gray16/RGB16 network-order samples, original16-bit tRNS match then declared upper-byte RGB8 display policy, no continuous16-bit alpha/profile/gamma/APNG. FFmpeg raw16 and gray Pillow raw words independently exact; ordinary Pillow8 surface is a separate zero gate retained even when its16-bit conversion differs. No whole-library visual/platform/API/crypto parity.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:report.get(k)for k in ['functionalPassed','raw16ReferencesPassed','strictSameBackendControlsPassed','strictPillowSurfacePassed','acceptancePassed']}));raise SystemExit(0 if report.get('acceptancePassed',False)else 1)
