#!/usr/bin/env python3
"""Bounded rotation: independent decimal trigonometry, raw OFD and published workflows."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from decimal import Decimal as D,localcontext
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def trig(degrees):
 with localcontext()as ctx:
  ctx.prec=80;x=D(str(degrees))*D('3.1415926535897932384626433832795028841971693993751058209749445923078164062862089986')/180
  sin=term=x
  for n in range(1,70):term=-term*x*x/(2*n*(2*n+1));sin+=term
  cos=term=D(1)
  for n in range(1,70):term=-term*x*x/((2*n-1)*2*n);cos+=term
  return cos,sin
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;d=[abs(x-y)for x,y in zip(aa.convert('RGB').tobytes(),bb.convert('RGB').tobytes())];v=dict(label=label,size=aa.size,differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0,passed=not any(d));r['pairs'].append(v);assert not any(d),v
def pdf(path,count):
 d=PdfReader(path,strict=True);assert len(d.pages)==count;assert[''.join((p.extract_text()or'').split())for p in d.pages]==['中文测试']*count;return d
try:
 source=a.assets/'canvas-rotation.ofd';control=w/'control.ofd';rows=[]
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(control,'x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):
    x=E.fromstring(raw);changed=False
    for e in x.iter():
     if e.tag not in[q+'PathObject',q+'TextObject',q+'ImageObject']or e.attrib.get('Alpha')!='165':continue
     angle=37.5 if '/Pages/'in name else -30;co,si=trig(angle)
     with localcontext()as ctx:
      ctx.prec=80
      expected=[co,si,-si,co,D(40),D(30)]if e.tag!=q+'ImageObject'else[20*co,20*si,-8*si,8*co,40-10*co-5*si,30-10*si+5*co]
     actual=list(map(D,e.attrib['CTM'].split()));errors=[abs(v-u)for v,u in zip(actual,expected)];assert all(v<=D('2e-14')for v in errors),(name,e.tag,errors)
     assert e.attrib['Boundary']=='10 10 80 60';assert e.find(q+'Clips')is not None;rows.append(dict(part=name,kind=e.tag.split('}')[-1],degrees=angle,actual=list(map(str,actual)),independent80DigitValues=list(map(str,expected)),maxAbsoluteMatrixError=str(max(errors)),geometryTolerance='2e-14 (not a pixel tolerance)'))
     e.set('CTM',' '.join(repr(float(v))for v in expected));changed=True
    if changed:raw=E.tostring(x,encoding='utf-8',xml_declaration=True)
   out.writestr(name,raw)
 assert len(rows)==6 and sum(v['kind']=='ImageObject'for v in rows)==2;r['independentMatrices']=rows
 for name,path in [('source',source),('control',control)]:
  run(['convert-pdf',path,w/(name+'.pdf')]);pdf(w/(name+'.pdf'),2)
  for page in [1,2]:
   run(['render',path,page,200,160,w/f'{name}-{page}.png']);run(['export-svg',path,page,2,w/f'{name}-{page}.svg'])
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(name+'.pdf')),str(w/f'{name}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
   cmd=['python3',str(root/'tests/reference/svg_rasterizer.py'),str(w/f'{name}-{page}.svg'),str(w/f'{name}-svg-{page}.png')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 for page in [1,2]:
  for backend in ['', '-cairo','-svg']:pair(w/f'source{backend}-{page}.png',w/f'control{backend}-{page}.png',f'{backend or "Native"} independent trig page{page}')
 # Original integer/default command keeps identical output; the optional degree input is real.
 for name,extra in [('legacy',[]),('ninety',['90']),('fraction',['37.5'])]:run(['create-vector-canvas',w/(name+'.ofd'),font,*extra])
 assert(w/'legacy.ofd').read_bytes()==(w/'ninety.ofd').read_bytes();assert(w/'fraction.ofd').read_bytes()!=(w/'legacy.ofd').read_bytes();r['legacyDefaultAndExplicit90RawOFDByteEqual']=True
 with zipfile.ZipFile(w/'fraction.ofd')as z:
  page=E.fromstring(z.read('Doc_0/Pages/Page_1/Content.xml'));last=page.findall('.//'+q+'PathObject')[-1];actual=list(map(D,last.attrib['CTM'].split()));c,s=trig(37.5);expected=[c,s,-s,c,D(45),D(10)];assert all(abs(v-u)<D('2e-15')for v,u in zip(actual,expected));r['publishedOptionalAngleMatrix']=list(map(str,actual))
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',edit,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf(w/'merged.pdf',5);run(['render',w/'merged.ofd',1,200,160,w/'merged.png']);pair(w/'source-1.png',w/'merged.png','Native merge');run(['render',w/'edited.ofd',3,160,200,w/'rotated.png'])
 with Image.open(w/'source-1.png')as im:im.convert('RGB').transpose(Image.Transpose.ROTATE_270).save(w/'rotated-control.png')
 try:pair(w/'rotated.png',w/'rotated-control.png','Native quarter turn after fractional canvas');r['strictQuarterTurnVisualPassed']=True
 except AssertionError:r['strictQuarterTurnVisualPassed']=False
 for angle in ['361','NaN','5e-324']:
  target=w/('refused-'+angle+'.ofd');run(['create-vector-canvas',target,font,angle],1);assert not target.exists();target.write_bytes(b'preserved-target');run(['create-vector-canvas',target,font,angle],1);assert target.read_bytes()==b'preserved-target'
 assert not list((w/'clean').iterdir());r.update(semanticWorkflowsPassed=True,functionalPassed=all(v['passed']for v in r['pairs']),sourcePages=2,mergedPages=5,scope='Bounded degree canvas transform, not full watermark layout/shaping/Java-bit parity. Independent 80-digit matrix geometry uses explicit numeric bound; pixel comparisons remain zero. Same-backend controls only; historical visual failures inherited.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=r['functionalPassed'],semanticWorkflowsPassed=r.get('semanticWorkflowsPassed',False),calls=len(r['calls']),pixelPairs=len(r['pairs']))))
if not r['functionalPassed']:raise SystemExit(1)
