#!/usr/bin/env python3
"""Owned raw-OFD/FontTools controls and exact independent plane intersections.
No browser, network, product reference pixels, or tolerance relaxation.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,itertools,json,math,os,random,subprocess,sys,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();sys.path.insert(0,str(root/'tests/reference'))
from ofd_svg_gradient_control import independent
from svg_rasterizer import render
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));assets=a.assets.resolve()/'svg-diagonal';q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}'
r=dict(passed=False,functionalPassed=False,calls=[],pairs=[],exactGeometry=[],pdfPages=0,oldBytes=[],wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr)
def page(ofd,i,label):
 out=w/(label+'.svg');control=w/(label+'-control.svg');run(['export-svg',ofd,i,2,out]);text=independent(ofd,i,control)
 for f in [out,control]:render(f,f.with_suffix('.png'))
 with Image.open(out.with_suffix('.png')) as x,Image.open(control.with_suffix('.png')) as y:
  assert x.size==y.size;diff=[abs(u-v)for u,v in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())];r['pairs'].append(dict(label=label,differentChannels=sum(d!=0 for d in diff),maxChannelError=max(diff),tolerance=0))
 return text
try:
 for e in [0,1,2]:
  for rev in ['False','True']:page(assets/f'simple-{e}-{rev}.ofd',1,f'simple-{e}-{rev}')
 for label,count in [('source',2),('edited',3),('merged',5)]:
  ofd=assets/(label+'.ofd');pdf=w/(label+'.pdf');run(['convert-pdf',ofd,pdf]);pr=PdfReader(pdf,strict=True);assert len(pr.pages)==count;r['pdfPages']+=count
  for i in range(1,count+1):
   text=page(ofd,i,f'{label}-{i}');assert ''.join(text.split())==''.join(pr.pages[i-1].extract_text().split());assert '中文表单' in ''.join(text.split())
  run(['render',ofd,1,160,120,w/(label+'-native.png')])
 # Independent numerical oracle: enumerate intersections of all boundary-line
 # pairs, retain those satisfying inequalities. No polygon clipping algorithm.
 rng=random.Random(209)
 for case in range(30):
  start=[rng.randint(-20,40)/10,rng.randint(-20,40)/10];end=[rng.randint(60,180)/10,rng.randint(60,180)/10];extend=case%3
  target=w/f'math-{case}.ofd'
  with zipfile.ZipFile(assets/'simple-0-False.ofd')as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    data=z.read(name)
    if name.endswith('Content.xml'):
     x=E.fromstring(data);axis=x.find('.//'+q+'AxialShd');axis.set('StartPoint',' '.join(map(str,start)));axis.set('EndPoint',' '.join(map(str,end)));axis.set('Extend',str(extend));data=E.tostring(x,encoding='utf-8')
    out.writestr(name,data)
  svg=w/f'math-{case}.svg';run(['export-svg',target,1,2,svg]);tree=E.fromstring(svg.read_bytes());fill=next(n for n in tree.iter(s+'path')if 'clip-path'in n.attrib);clip=next(n for n in tree.iter(s+'clipPath')if n.attrib['id']==fill.attrib['clip-path'][5:-1]);raw=clip.find(s+'path').attrib['d'].split();actual={(float(raw[i]),float(raw[i+1]))for i in range(1,len(raw)-1,3)}
  x0,y0=map(F,start);x1,y1=map(F,end);dx=x1-x0;dy=y1-y0;lines=[(F(1),F(0),F(-1)),(F(-1),F(0),F(-21)),(F(0),F(1),F(-1)),(F(0),F(-1),F(-21))]
  if not extend&1:lines.append((dx,dy,dx*x0+dy*y0))
  if not extend&2:lines.append((-dx,-dy,-dx*x1-dy*y1))
  expected=set()
  for (a1,b1,c1),(a2,b2,c2)in itertools.combinations(lines,2):
   det=a1*b2-a2*b1
   if not det:continue
   x=(c1*b2-c2*b1)/det;y=(a1*c2-a2*c1)/det
   if all(a*x+b*y>=c for a,b,c in lines):expected.add((float(x),float(y)))
  assert actual==expected,(case,actual,expected);r['exactGeometry'].append(dict(case=case,vertices=len(actual),exactRoundedVertices=True))
 for i in [1]:
  old=root/'samples/documents/svg-extents';out=w/f'old-{i}.svg';run(['export-svg',old/'source.ofd',i,2,out]);assert out.read_bytes()==(old/f'page-{i}.svg').read_bytes();r['oldBytes'].append(i)
 for label,mutation in [('repeat',lambda x:x.find('.//'+q+'AxialShd').set('MapType','Repeat')),('hidden-singular',lambda x:(x.find('.//'+q+'PathObject').set('CTM','0 0 0 0 0 0'),x.find('.//'+q+'PathObject').set('Visible','false')))]:
  bad=w/(label+'.ofd')
  with zipfile.ZipFile(assets/'simple-0-False.ofd')as z,zipfile.ZipFile(bad,'x',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    data=z.read(name)
    if name.endswith('Content.xml'):x=E.fromstring(data);mutation(x);data=E.tostring(x,encoding='utf-8')
    out.writestr(name,data)
  dest=w/(label+'.svg');run(['export-svg',bad,1,2,dest],1);assert not dest.exists();dest.write_bytes(b'preserved');run(['export-svg',bad,1,2,dest],1);assert dest.read_bytes()==b'preserved'
 assert not list((w/'clean').iterdir())
 r['functionalPassed']=True;r['passed']=all(p['differentChannels']==0 for p in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(functionalPassed=r['functionalPassed'],pairs=len(r['pairs']),failures=sum(x['differentChannels']!=0 for x in r['pairs']),exactGeometry=len(r['exactGeometry']),calls=len(r['calls']))))
raise SystemExit(0 if r['passed']else 1)
