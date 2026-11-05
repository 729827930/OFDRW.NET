#!/usr/bin/env python3
"""Bounded Canvas Q/B capture: literal source geometry and all-page unmerged controls.
No browser, source rewrites, reference replacement or relaxed pixel thresholds.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from decimal import Decimal as D
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';r=dict(passed=False,calls=[],pairs=[],pages=[],browserCalls=0,push=False,deployment=False,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 command=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(command,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=command,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr);return v

def pair(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size,(label,x.size,y.size);diff=[abs(v-u)for v,u in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0))
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def pdf_text(pdf,page):return''.join(pdf.pages[page-1].extract_text().split())
try:
 source=a.assets.resolve()/'canvas-curve.ofd';control=a.assets.resolve()/'canvas-curve-control.ofd';r['sourceSHA256']=hashlib.sha256(source.read_bytes()).hexdigest();r['controlSHA256']=hashlib.sha256(control.read_bytes()).hexdigest()
 # Exact Decimal transform of literal source/control pairs; independent of Canvas/writer.
 commands=[('M',[2,2]),('L',[28,2]),('Q',[38,2,38,12]),('B',[38,28,16,30,2,20]),('C',[])];expected=[]
 for op,values in commands:
  transformed=[]
  for x,y in zip(values[::2],values[1::2]):transformed.extend([D(x)+D('.5')*D(y)+2,D('.25')*D(x)+D(y)+3])
  expected.append((op,transformed))
 captured='M 5 5.5 L 31 12 Q 41 14.5 46 24.5 B 54 40.5 33 37 14 23.5 C';tokens=captured.split();cursor=0
 for op,values in expected:
  assert tokens[cursor]==op;cursor+=1;assert list(map(D,tokens[cursor:cursor+len(values)]))==values;cursor+=len(values)
 assert cursor==len(tokens)
 for path in [source,control]:
  with zipfile.ZipFile(path)as z:
   clips=[]
   for n in z.namelist():
    if n.endswith('.xml'):
     root=E.fromstring(z.read(n))
     for clip in root.iter(q+'Clips'):
      assert clip.get('TransFlag')=='false';data=clip.find('.//'+q+'AbbreviatedData').text;assert data==captured;clips.append(data)
   assert len(clips)==3,(path,clips)
 r['independentLiteralCurveGeometryPassed']=True;r['capturedPath']=captured
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,s in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',s])
 run(['merge-ofd',w/'merged.ofd',w/'edited-actual.ofd',source])
 for name,s in [('source',source),('control',control),('edited-control',w/'edited-control.ofd'),('merged',w/'merged.ofd')]:run(['convert-pdf',s,w/(name+'.pdf')])
 pdfs={n:PdfReader(w/(n+'.pdf'),strict=True)for n in ['source','control','edited-control','merged']};assert len(pdfs['merged'].pages)==5
 rows=[('source',source,1,control,1,'control',80,65),('source',source,2,control,2,'control',80,65)]
 mapping=[(1,65,80),(2,80,65),(3,65,80),(1,80,65),(2,80,65)]
 for i,(page,width,height)in enumerate(mapping,1):rows.append(('merged',w/'merged.ofd',i,w/'edited-control.ofd'if i<=3 else control,page,'edited-control'if i<=3 else'control',width,height))
 for label,actual,page,ref,ref_page,pdf_ref,mmw,mmh in rows:
  prefix=f'{label}-{page}';expected_text=pdf_text(pdfs[pdf_ref],ref_page);assert'中文表单'in expected_text and expected_text.count('中文')>=2;assert pdf_text(pdfs[label],page)==expected_text
  for doc,n in [(pdfs[label],page),(pdfs[pdf_ref],ref_page)]:
   box=doc.pages[n-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
  width,height=mmw*2,mmh*2
  for item,n,name in [(actual,page,'actual'),(ref,ref_page,'control')]:
   path=w/f'{prefix}-{name}';run(['render',item,n,width,height,path.with_suffix('.png')]);run(['export-svg',item,n,2,path.with_suffix('.svg')]);validate(path.with_suffix('.svg').read_bytes());render(path.with_suffix('.svg'),w/f'{prefix}-{name}-svg.png')
  pair(w/f'{prefix}-actual.png',w/f'{prefix}-control.png',prefix+' Native')
  cairo(w/(label+'.pdf'),page,width,height,w/f'{prefix}-actual-cairo');cairo(w/(pdf_ref+'.pdf'),ref_page,width,height,w/f'{prefix}-control-cairo');pair(w/f'{prefix}-actual-cairo.png',w/f'{prefix}-control-cairo.png',prefix+' Cairo');pair(w/f'{prefix}-actual-svg.png',w/f'{prefix}-control-svg.png',prefix+' RSVG');r['pages'].append(dict(label=prefix,reference=pdf_ref,referencePage=ref_page,physicalMM=[mmw,mmh],unicode=expected_text))
 for existing in [False,True]:
  out=w/f'refused-{existing}.svg'
  if existing:out.write_bytes(b'preserve-existing')
  run(['export-svg',source,0,2,out],1);assert out.read_bytes()==b'preserve-existing'if existing else not out.exists()
 assert not list((w/'clean').iterdir());r.update(allPageUnicodePassed=True,semanticWorkflowsPassed=True,passed=all(v['differentChannels']==0 for v in r['pairs']),scope='Captured Q/B affine geometry;21 same-backend pairs for2source+5merged pages versus literal pre-merge controls. Existing ClipSet.Compile remains polygon-only. No full DrawContext, arbitrary arcs, cross-backend equality, browser or old failure closure claim.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],pairs=len(r['pairs']),calls=len(r['calls']),allPageUnicodePassed=r.get('allPageUnicodePassed',False))))
if not r['passed']:raise SystemExit(1)
