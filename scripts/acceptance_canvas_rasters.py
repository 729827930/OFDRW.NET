#!/usr/bin/env python3
"""Published bounded raster canvas integration; exact PNG crops and decoder comparisons kept separate."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','font','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.font=a.font.resolve();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],decoderReferences=[],canvasReferences=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def pixels(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def difference(x,y,label):
 assert x.size==y.size;ds=[abs(v-u)for v,u in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0)
def pair(x,y,label):
 v=difference(pixels(x),pixels(y),label);report['pairs'].append(v);assert v['differentChannels']==0,v
def pngs(path):
 with zipfile.ZipFile(path)as z:
  result={}
  def resolve(base,value):
   n=posixpath.normpath(value.lstrip('/')if value.startswith('/')else posixpath.join(base,value));assert n!='..'and not n.startswith('../');return n
  for n in z.namelist():
   if not n.endswith('.xml'):continue
   root=E.fromstring(z.read(n))
   if root.tag!=q+'Res':continue
   base=resolve(posixpath.dirname(n),root.attrib.get('BaseLoc','.'))
   for e in root.iter(q+'MultiMedia'):
    assert e.attrib['Format']=='PNG';part=resolve(base,e.find(q+'MediaFile').text);result[part]=z.read(part)
  return result
def crop_image(im,box):return im.crop((box['x'],box['y'],box['x']+box['width'],box['y']+box['height']))
try:
 import io
 source_names=['sequential.jpg','progressive.jpg','rgb.bmp','indexed.bmp','palette.gif','packbits.tif','deflate.tif','original.png'];inputs=[a.assets/('canvas-raster-'+n)for n in source_names]
 authored=Image.new('RGB',(8,6));authored.putdata([((x*29+y*3)%256,(x*7+y*31)%256,(x*17+y*11)%256)for y in range(6)for x in range(8)]);authored.save(w/'color.jpg',quality=93,subsampling=0);inputs.append(w/'color.jpg')
 for ordinal,source in enumerate(inputs):
  label=source_names[ordinal]if ordinal<8 else'color.jpg';stem=w/('case-'+str(ordinal));normal=w/('decoded-'+str(ordinal)+'.png');ext=source.suffix.lower()
  if ext=='.png':normal.write_bytes(source.read_bytes())
  else:run([{'jpg':'decode-jpeg','bmp':'decode-bmp','gif':'decode-gif','tif':'decode-tiff'}[ext[1:]],source,normal])
  actual=pixels(normal);reference=pixels(source);gate=difference(actual,reference,label+' shared decoder versus Pillow');report['decoderReferences'].append(gate)
  # Keep a possible shared JPEG decoder difference as a separate original zero-error failure.
  if label!='color.jpg':assert gate['differentChannels']==0,gate
  width,height=actual.size;box=dict(x=1 if width>2 else 0,y=1 if height>2 else 0,width=min(2,width),height=min(2,height));plan=dict(source=box,destination=dict(x=4,y=5,width=24,height=18),transform=dict(a=1,b=.25,c=.5,d=1,e=4,f=3),alpha=.5,clip=dict(x=2,y=2,width=40,height=30));f=w/('plan-'+str(ordinal)+'.json');f.write_text(json.dumps(plan,indent=2)+'\n');target=stem.with_suffix('.ofd');control=w/('control-'+str(ordinal)+'.ofd')
  run(['create-image-canvas',target,source,f,a.font]);run(['create-image-canvas',control,normal,f,a.font]);assert target.read_bytes()==control.read_bytes();report['canvasReferences'].append(dict(input=label,exactOfdBytesVersusExplicitDecodedPng=True))
  expected=[actual,crop_image(actual,box)];encoded=pngs(target);assert len(encoded)==3
  for raw in encoded.values():
   with Image.open(io.BytesIO(raw))as im:
    im=im.convert('RGBA');matches=[v for v in expected if v.size==im.size];assert len(matches)==1;assert im.tobytes()==matches[0].tobytes()
  pdf=stem.with_suffix('.pdf');run(['convert-pdf',target,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==2;assert all('中文绘制测试'in''.join(pg.extract_text().split())for pg in reader.pages);run(['render',target,1,200,180,stem.with_suffix('.png')])
 mixed=a.assets/'canvas-raster.ofd';control=a.assets/'canvas-raster-control.ofd'
 for name,source in [('mixed',mixed),('mixed-control',control)]:
  run(['convert-pdf',source,w/(name+'.pdf')]);run(['render',source,1,200,180,w/(name+'.png')]);v=subprocess.run(['pdftocairo','-png','-singlefile','-f','1','-l','1','-scale-to-x','200','-scale-to-y','180',str(w/(name+'.pdf')),str(w/(name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 pair(w/'mixed.png',w/'mixed-control.png','Mixed-format versus explicit decoded PNG, Native');pair(w/'mixed-cairo.png',w/'mixed-control-cairo.png','Mixed-format versus explicit decoded PNG, Cairo')
 edit=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'edit.json').write_text(json.dumps(edit,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',mixed]);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',mixed]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf',strict=True).pages)==5
 overlay=dict(modificationDate='2026-11-04',operations=[dict(action='overlay',page=1,source=2,sourcePage=1,behind=True,annotationLayers=True)]);(w/'overlay.json').write_text(json.dumps(overlay,indent=2)+'\n');run(['edit-ofd',w/'overlay.json',w/'form.ofd',a.assets/'annotation-context-source.ofd',mixed]);run(['convert-pdf',w/'form.ofd',w/'form.pdf','--flatten-annotations','--embed-attachments']);form=PdfReader(w/'form.pdf',strict=True);assert len(form.pages)==2 and len(form.named_destinations)==5 and[v for vv in form.attachments.values()for v in vv]==[b'owned payload']
 bad=w/'bad.json';bad.write_text(json.dumps(dict(source=dict(x=999999,y=0,width=1,height=1)))+'\n')
 for existing in [False,True]:
  target=w/'refused.ofd'
  if existing:target.write_bytes(b'preserved-target')
  run(['create-image-canvas',target,inputs[0],bad,a.font],1);assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,strictAllIndependentDecoderPixelsPassed=all(v['differentChannels']==0 for v in report['decoderReferences']),scope='Selected existing codecs only; Canvas crops exactly their decoded samples to PNG. Shared decoder/Pillow zero-error gates are separate and never redefined as Canvas success. No metadata/encoded-byte, all-format/Java/GUI/platform/whole-library visual equivalence.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],strictIndependentDecoderPixelsPassed=report['strictAllIndependentDecoderPixelsPassed'],calls=len(report['calls']),pairs=len(report['pairs']))))
raise SystemExit(0 if report['strictAllIndependentDecoderPixelsPassed']else 1)
