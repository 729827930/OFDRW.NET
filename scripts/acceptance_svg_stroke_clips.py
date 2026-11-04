#!/usr/bin/env python3
"""Owned straight stroke-clip fixture: clean CLI, raw analytic OFD, FontTools/librsvg."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
from fractions import Fraction as F
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'))
from ofd_svg_stroke_clip_control import independent
from svg_rasterizer import render,validate
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','control','original-mixed','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));ns='{http://www.w3.org/2000/svg}';q='{http://www.ofdspec.org/2016}'
r=dict(functionalPassed=False,independentSvgGeometryPassed=False,strictSelectedPixelsPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
def pixels(actual,control,label):
 with Image.open(actual)as x,Image.open(control)as y:
  assert x.size==y.size;xx=x.convert('RGB').tobytes();yy=y.convert('RGB').tobytes();ds=[abs(a-b)for a,b in zip(xx,yy)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=xx==yy);r['pairs'].append(row);return row['passed']
def raw_audit(source,control):
 # The independently specified contours follow radius=width/2. For the
 # diagonal (6,8), the exact normal is (-8,6)/10*2=(-1.6,1.2).
 assert F(6)**2+F(8)**2==100 and F(-8,10)*2==F('-1.6')and F(6,10)*2==F('1.2')
 expected={
  ('Miter','Butt','4','4'):'M 2 0 L 14 0 L 14 10 L 10 10 L 10 4 L 2 4 C',
  ('Bevel','Butt','4','4'):'M 2 0 L 12 0 L 14 2 L 14 10 L 10 10 L 10 4 L 2 4 C',
  ('Miter','Square','4','4'):'M 0 0 L 14 0 L 14 12 L 10 12 L 10 4 L 0 4 C',
  ('Miter','Butt','4','1'):'M 2 0 L 12 0 L 14 2 L 14 10 L 10 10 L 10 4 L 2 4 C'}
 rows=[]
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(control)as c:
  assert z.namelist()==c.namelist()
  for name in z.namelist():
   x=z.read(name);y=c.read(name)
   if x==y:continue
   assert name.endswith('.xml');xx=E.fromstring(x);yy=E.fromstring(y);ps=xx.findall('.//'+q+'Area/'+q+'Path');pc=yy.findall('.//'+q+'Area/'+q+'Path');assert len(ps)==len(pc)>0
   for a,b in zip(ps,pc):
    src=a.find(q+'AbbreviatedData').text;dst=b.find(q+'AbbreviatedData').text;assert a.attrib['Stroke']=='true'and b.attrib['Stroke']=='false'and b.attrib['Fill']=='true';key=tuple(a.attrib[k]for k in ['Join','Cap','LineWidth','MiterLimit'])
    if '12 12'in src:
     assert a.attrib['Rule']==b.attrib['Rule']=='Even-Odd'and a.attrib['Fill']=='false'and key[2]=='2';expected_data='M 1 1 L 13 1 L 13 13 L 1 13 C M 5 5 L 9 5 L 9 9 L 5 9 C'
    elif src=='M 2 2 L 8 10':expected_data='M 0.4 3.2 L 6.4 11.2 L 9.6 8.8 L 3.6 0.8 C'
    else:assert src=='M 2 2 L 12 2 L 12 10';expected_data=expected[key]
    assert dst==expected_data,(src,dst,expected_data);rows.append(dict(part=name,pen=key,source=src,analytic=dst))
    for v in[a,b]:v.attrib.clear();v.find(q+'AbbreviatedData').text='VERIFIED_ANALYTIC_REPLACEMENT'
   assert E.tostring(xx)==E.tostring(yy),'Non-clip source/control bytes changed'
 assert len(rows)==10
 return dict(clipPaths=len(rows),exactFractionNormal=True,otherXmlAndResourcesUnchanged=True,paths=rows)
def regions(source,control,page):
 # Independent sampled geometry check. Does not reuse StrokeGeometry, product
 # pixels or Cairo; does not claim a proof between sampled points.
 import re,random
 def paths(cp):
  out=[]
  for e in cp:
   if e.tag==ns+'rect':continue
   assert e.tag==ns+'path'
   m=list(map(float,e.attrib.get('transform','matrix(1 0 0 1 0 0)')[7:-1].split()))
   tokens=re.findall(r'[MLZ]|[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?',e.attrib['d']);i=0;contours=[];pts=[]
   while i<len(tokens):
    op=tokens[i];i+=1;assert op in ['M','L','Z']
    if op=='Z':assert len(pts)>=3;contours.append(pts);pts=[];continue
    x,y=map(float,tokens[i:i+2]);i+=2
    if op=='M':assert not pts
    pts.append((m[0]*x+m[2]*y+m[4],m[1]*x+m[3]*y+m[5]))
   assert not pts;out.append((contours,e.attrib.get('clip-rule','nonzero')))
  return out
 def inside(point,path):
  x,y=point;winding=0
  for contour in path[0]:
   for (ax,ay),(bx,by)in zip(contour,contour[1:]+contour[:1]):
    cross=(bx-ax)*(y-ay)-(x-ax)*(by-ay)
    if ay<=y<by and cross>0:winding+=1
    elif by<=y<ay and cross<0:winding-=1
  return winding!=0 if path[1]=='nonzero'else winding%2!=0
 aa=E.fromstring(source.read_bytes()).findall('.//'+ns+'clipPath');bb=E.fromstring(control.read_bytes()).findall('.//'+ns+'clipPath');assert len(aa)==len(bb);rng=random.Random(175+page);tested=0;groups=0
 for a,b in zip(aa,bb):
  assert a.attrib['id']==b.attrib['id'];ps=paths(a);pc=paths(b)
  if not ps:assert not pc;continue
  groups+=1
  for _ in range(20000):
   point=(rng.random()*100,rng.random()*80);assert any(inside(point,v)for v in ps)==any(inside(point,v)for v in pc),(page,a.attrib['id'],point);tested+=1
 return dict(page=page,groups=groups,sampledPoints=tested,differentMemberships=0,scope='Deterministic off-grid sampled raw SVG polygon membership, independent of product stroke helper and raster pixels. Not continuous geometry proof.')

def pdf(path,pages):
 d=PdfReader(path,strict=True);assert len(d.pages)==pages;ts=[''.join(pg.extract_text().split())for pg in d.pages];assert ts==['中文测试Stroke','中文表单Clip','中文测试Stroke','中文表单Clip','中文测试Stroke'][:pages],ts;return ts
try:
 source=a.source.resolve();control=a.control.resolve();r['rawAudit']=raw_audit(source,control);primary=[]
 for label,ofd in [('source',source),('control',control)]:
  run(['convert-pdf',ofd,w/f'{label}.pdf']);r[label+'PdfText']=pdf(w/f'{label}.pdf',2)
  for page in[1,2]:
   run(['export-svg',ofd,page,2,w/f'{label}-{page}.svg']);run(['render',ofd,page,200,160,w/f'{label}-native-{page}.png']);root=validate((w/f'{label}-{page}.svg').read_bytes());assert root.find('.//'+ns+'mask')is None;assert all(v.attrib.get('stroke')=='none'for v in root.findall('.//'+ns+'clipPath/'+ns+'path'));render(w/f'{label}-{page}.svg',w/f'{label}-svg-{page}.png')
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/f'{label}.pdf'),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 r['sampledGeometry']=[regions(w/f'source-{page}.svg',w/f'control-{page}.svg',page)for page in[1,2]]
 for page in[1,2]:
  text=independent(control,page,w/f'independent-{page}.svg');assert text==['中文测试 Stroke','中文表单 Clip'][page-1];render(w/f'independent-{page}.svg',w/f'independent-{page}.png')
  primary.append(pixels(w/f'source-svg-{page}.png',w/f'independent-{page}.png',f'SVG-source-vs-independent-analytic-{page}'))
  primary.append(pixels(w/f'control-svg-{page}.png',w/f'independent-{page}.png',f'SVG-control-vs-independent-analytic-{page}'))
  assert pixels(w/f'source-native-{page}.png',w/f'control-native-{page}.png',f'native-source-vs-analytic-control-{page}')
  pixels(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'PDF-Cairo-source-vs-analytic-control-{page}')
  pixels(w/f'source-native-{page}.png',w/f'independent-{page}.png',f'native-vs-independent-SVG-{page}')
  pixels(w/f'source-cairo-{page}.png',w/f'independent-{page}.png',f'PDF-Cairo-vs-independent-SVG-{page}')
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);r['mergedPdfText']=pdf(w/'merged.pdf',5);run(['export-svg',w/'merged.ofd',5,2,w/'merged-5.svg']);merged=validate((w/'merged-5.svg').read_bytes());assert merged.attrib['width']=='160'and merged.attrib['height']=='200'
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'round-refused.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):
    node=E.fromstring(raw)
    for shape in node.findall('.//'+q+'Area/'+q+'Path'):shape.set('Cap','Round')
    raw=E.tostring(node,encoding='utf-8')
   out.writestr(name,raw)
 run(['export-svg',w/'round-refused.ofd',1,2,w/'refused.svg'],1);assert not(w/'refused.svg').exists()and'Butt/Square'in r['calls'][-1]['stderr']
 run(['export-svg',a.original_mixed.resolve(),1,2,w/'original-mixed-refused.svg'],1);assert not(w/'original-mixed-refused.svg').exists()and'exclusively unfilled'in r['calls'][-1]['stderr']
 r['functionalPassed']=True;r['independentSvgGeometryPassed']=all(primary);r['strictSelectedPixelsPassed']=all(x['passed']for x in r['pairs']);r['pdfRendererCalls']=4;r['staticSvgRasterizerCalls']=6;r['scope']='Owned straight-stroke analytic contours, raw control OFD+FontTools. No Java/Batik parity or full visual acceptance. Cross-backend strict failures retained.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2));sys.exit(0 if r['strictSelectedPixelsPassed']else 1)
