#!/usr/bin/env python3
"""Owned padded axial/radial fixtures: independent raw OFD/FontTools -> SVG controls.

Uses the already allowed, static SVG-only librsvg renderer. No browser, HTML,
network, SDK, product scene traversal, or tolerance adjustment is used here.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,math,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','work-dir']:p.add_argument('--'+n,required=True,type=Path)
p.add_argument('--paint-kind',choices=['axial','radial','extent'],default='axial')
a=p.parse_args();root=Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';E.register_namespace('',s[1:-1]);env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,strictIndependentSvgPairsPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],inheritedVisualFailuresUnchanged=True,WindowsTested=False,macOSTested=False,GUI=False,browserCalls=0)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exitCode=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

from ofd_svg_gradient_control import pathdata,independent

def pair(actual,control,label):
 ap=w/(label+'-actual.png');cp=w/(label+'-control.png');render(actual,ap);render(control,cp)
 with Image.open(ap)as x,Image.open(cp)as y:
  assert x.size==y.size;aa=x.convert('RGBA').tobytes();bb=y.convert('RGBA').tobytes();d=[abs(a-b)for a,b in zip(aa,bb)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0,passed=aa==bb);r['pairs'].append(row)
 return row
try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 source=a.source.resolve();r['sourceSha256']=hashlib.sha256(source.read_bytes()).hexdigest();run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf',strict=True);assert len(pdf.pages)==2
 for page in [1,2]:
  run(['export-svg',source,page,2,w/f'page-{page}.svg']);run(['render',source,page,200,160,w/f'native-{page}.png']);text=independent(source,page,w/f'control-{page}.svg');actual=E.parse(w/f'page-{page}.svg').getroot();assert''.join(x.attrib.get('data-ofd-source-text','')for x in actual.iter())==text;assert''.join(pdf.pages[page-1].extract_text().split())==''.join(text.split());pair(w/f'page-{page}.svg',w/f'control-{page}.svg',f'source-{page}')
 # Constant terminal colors outside the axis remain real padded ink, not transparent.
 with Image.open(w/'source-1-actual.png')as im:
  if a.paint_kind=='axial':assert im.convert('RGB').getpixel((15,20))==(220,40,80)and im.convert('RGB').getpixel((185,20))==(40,60,220)
  elif a.paint_kind=='radial':assert im.convert('RGB').getpixel((100,20))==(220,40,80)and im.convert('RGB').getpixel((15,20))==(40,60,220)
 if a.paint_kind=='extent':
  with Image.open(w/'source-1-actual.png')as im:
   im=im.convert('RGB');white=(255,255,255)
   assert im.getpixel((15,20))==white and im.getpixel((45,20))==white and im.getpixel((10,20))!=white
   assert im.getpixel((15,44))!=white and im.getpixel((45,44))==white
   assert im.getpixel((15,68))==white and im.getpixel((45,68))!=white
   assert im.getpixel((75,44))==white and im.getpixel((105,44))!=white
  with Image.open(w/'source-2-actual.png')as im:
   im=im.convert('RGB');assert im.getpixel((30,12))==white and im.getpixel((30,28))==white and im.getpixel((30,20))!=white
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])));run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);m=PdfReader(w/'merged.pdf',strict=True);assert len(m.pages)==5
 run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg']);text=independent(w/'merged.ofd',5,w/'merged-control.svg');assert''.join(m.pages[4].extract_text().split())==''.join(text.split());pair(w/'merged.svg',w/'merged-control.svg','merged-rotated')
 # Unsupported extensions must still fail atomically, including at the CLI path.
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'unsupported.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for n in z.namelist():
   raw=z.read(n)
   if n.endswith('.xml'):
    x=E.fromstring(raw)
    for axis in x.iter(q+('RadialShd'if a.paint_kind=='radial'else'AxialShd')):
     axis.set('Extend','0')
     if a.paint_kind!='radial':
      start=list(map(float,axis.attrib['StartPoint'].split()));axis.set('EndPoint',f'{start[0]+1} {start[1]+1}')
    raw=E.tostring(x,encoding='utf-8')
   out.writestr(n,raw)
 run(['export-svg',w/'unsupported.ofd',1,2,w/'refused.svg'],1);assert not(w/'refused.svg').exists()
 r['functionalPassed']=True;r['strictIndependentSvgPairsPassed']=all(x['passed']for x in r['pairs'])
finally:
 (w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2));sys.exit(0 if r['functionalPassed']and r['strictIndependentSvgPairsPassed']else 1)
