#!/usr/bin/env python3
"""Classic BMP opaque bitfields; independent pixel decoding and real published consumers."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,io,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','font','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();a.assets=a.assets.resolve();a.font=a.font.resolve();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],references=[],pairs=[],pillowVersion=pillow_version,browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pixels(p):
 with Image.open(p)as im:return im.convert('RGBA')
def pair(actual,control,label):
 x=pixels(actual);y=pixels(control);assert x.size==y.size;ds=[abs(v-u)for v,u in zip(x.tobytes(),y.tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(row);assert not any(ds),row

def images(path):
 result=[]
 with zipfile.ZipFile(path)as z:
  for part in z.namelist():
   if not part.endswith('.xml'):continue
   root=E.fromstring(z.read(part))
   if root.tag!=q+'Res':continue
   base=posixpath.normpath(posixpath.join(posixpath.dirname(part),root.attrib.get('BaseLoc','.')))
   for e in root.iter(q+'MultiMedia'):
    assert e.attrib['Format']=='PNG';name=e.find(q+'MediaFile').text;name=name.lstrip('/')if name.startswith('/')else posixpath.normpath(posixpath.join(base,name))
    with Image.open(io.BytesIO(z.read(name)))as im:result.append(im.convert('RGBA'))
 return result
try:
 inputs=[]
 for mode in range(4):
  for order in ['top','bottom']:
   source=a.assets/f'bitfield-{mode}-{order}.bmp';target=w/f'decoded-{mode}-{order}.png';expected=a.assets/f'bitfield-{mode}-{order}-expected.png';run(['decode-bmp',source,target]);x=pixels(target);y=pixels(source);z=pixels(expected);assert x.size==y.size==z.size==(129,3);ds=[abs(v-u)for v,u in zip(x.tobytes(),y.tobytes())];row=dict(mode=mode,order=order,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['references'].append(row);assert not any(ds),row;assert x.tobytes()==z.tobytes();inputs.append(source)
 converted=w/'image-pages.ofd';run(['convert-images',converted,*inputs,'--page',129,3,'--ppm',1]);decoded=images(converted);assert len(decoded)==8
 expected=[pixels(a.assets/f'bitfield-{m}-top-expected.png')for m in range(4)]
 for i,im in enumerate(decoded):assert im.size==expected[i//2].size and im.tobytes()==expected[i//2].tobytes()
 # The crop/full-image pipeline must preserve exact pixels for the new16bit input.
 plan=dict(source=dict(x=2,y=1,width=31,height=2),destination=dict(x=4,y=5,width=24,height=18),transform=dict(a=1,b=.25,c=.5,d=1,e=4,f=3),alpha=.5,clip=dict(x=2,y=2,width=40,height=30));(w/'canvas.json').write_text(json.dumps(plan)+'\n')
 run(['create-image-canvas',w/'canvas.ofd',inputs[4],w/'canvas.json',a.font]);run(['create-image-canvas',w/'canvas-control.ofd',a.assets/'bitfield-2-top-expected.png',w/'canvas.json',a.font]);assert(w/'canvas.ofd').read_bytes()==(w/'canvas-control.ofd').read_bytes()
 full=expected[2];cropped=full.crop((2,1,33,3))
 for im in images(w/'canvas.ofd'):assert any(im.size==e.size and im.tobytes()==e.tobytes()for e in [full,cropped])
 for label,name in [('form','bitfield-form.ofd'),('control','bitfield-control.ofd')]:
  source=a.assets/name;run(['convert-pdf',source,w/(label+'.pdf')]);pdf=PdfReader(w/(label+'.pdf'),strict=True);assert len(pdf.pages)==2 and all('中文表单测试'in''.join(p.extract_text().split())for p in pdf.pages)
  for page in [1,2]:
   run(['render',source,page,200,160,w/f'{label}-{page}.png']);v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-{page}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:pair(w/f'form-{page}.png',w/f'control-{page}.png',f'Native page{page}');pair(w/f'form-{page}-cairo.png',w/f'control-{page}-cairo.png',f'Cairo page{page}')
 run(['convert-pdf',a.assets/'bitfield-merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf',strict=True).pages)==5
 for command,source,suffix in [('decode-bmp',a.assets/'bitfield-refused.bmp','.png'),('convert-pdf',a.assets/'bitfield-refused.ofd','.pdf')]:
  target=w/('refused'+suffix)
  for existing in [False,True]:
   if existing:target.write_bytes(b'preserved-target')
   run([command,source,target],1);assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,exactCanvasOfdVersusPng=True,scopedFormats='Classic40byte BI_RGB16 RGB555 and BI_BITFIELDS16 RGB555/RGB565,32 RGB888 only; alpha unused bits opaque. 5/6-bit mapping is floor(value*255/max), not full Windows/Java/ICC equivalence. Old JPEG strict3/max1 remains separate and unchanged.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],cliCalls=len(report['calls']),independentDecoderCases=len(report['references']),sameBackendPairs=len(report['pairs']))))
