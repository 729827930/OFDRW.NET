#!/usr/bin/env python3
"""Real native point markers, public JDK shapes, exact circle and PDF/SVG reads.

The full ideal8x circle gate is separate from conservative interior/exterior
checks. No raster threshold is relaxed and no browser/HTML/network is used.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
from fractions import Fraction as F
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','java-classes','source','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();root=Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,strictNativeIdeal8xPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],coreChecks=[],javaChecks=[],browserCalls=0,WindowsTested=False,macOSTested=False,signature='NOT_VERIFIED',inheritedFailuresUnchanged=True)
def call(command,expected=0,external=False):
 cmd=list(map(str,command));v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exitCode=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def cli(*args,expected=0):return call([a.published.resolve()/'Ofdrw.Cli',*args],expected)
def case(source,target,kind,path=None):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
  doc=E.fromstring(z.read('Doc_0/Document.xml'));pg='Doc_0/'+doc.find(q+'Pages')[0].attrib['BaseLoc'];xml=E.fromstring(z.read(pg));layer=xml.find(q+'Content/'+q+'Layer');oid=next(iter(layer)).attrib['ID']
  for n in z.namelist():
   raw=z.read(n)
   if n==pg:
    for old in list(xml):xml.remove(old)
    area=E.SubElement(xml,q+'Area');E.SubElement(area,q+'PhysicalBox').text='0 0 40 30';content=E.SubElement(xml,q+'Content');lay=E.SubElement(content,q+'Layer',dict(ID=layer.attrib['ID']));attrs=dict(ID=oid,Boundary='0 0 40 30',Stroke='true',Fill='false',Cap='Round',LineWidth='4')
    if kind=='affine':attrs['CTM']='2 .25 .5 1 0 0'
    if kind=='overlap':attrs['Alpha']='128'
    ob=E.SubElement(lay,q+'PathObject',attrs);E.SubElement(ob,q+'StrokeColor',dict(Value='0 0 0'));E.SubElement(ob,q+'AbbreviatedData').text=path or('M 10 10 L 10 10 L 10 10'+(' M 11 10 L 11 10'if kind=='overlap'else''));raw=E.tostring(xml,encoding='utf-8')
   out.writestr(n,raw)
 return target

def safe_pixels(kind):
 # Margin0.5 local mm covers the full pixel footprint under these two matrices
 # and the pre-existing0.15 native-sample-unit circle flattening bound. It excludes
 # edge samples; a distinct full-buffer ideal8x gate below retains all pixels.
 rows=[];answers=[]
 for y in range(120):
  for x in range(160):
   px=(F(2*x+1,8));py=F(2*y+1,8);lx,ly=px,py
   if kind=='affine':lx=(px-F(1,2)*py)/F(15,8);ly=(-F(1,4)*px+2*py)/F(15,8)
   ds=[(lx-10)**2+(ly-10)**2]
   if kind=='overlap':ds.append((lx-11)**2+(ly-10)**2)
   inside=min(ds)<F(9,4);outside=min(ds)>F(25,4)
   if not inside and not outside:continue
   rows.append((x,y,float(px),float(py)));answers.append(inside)
 return rows,answers

def ideal_circle():
 data=bytearray([255])*(160*120*3)
 for y in range(28,52):
  for x in range(28,52):
   covered=0
   for sy in range(8):
    for sx in range(8):
     dx=16*x+2*sx+1-640;dy=16*y+2*sy+1-640;covered+=dx*dx+dy*dy<128*128
   shade=(255*(64-covered)+32)//64;at=(y*160+x)*3;data[at:at+3]=bytes([shade])*3
 return bytes(data)
try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 source=a.source.resolve();r['sourceSha256']=hashlib.sha256(source.read_bytes()).hexdigest()
 for kind in ['plain','affine','overlap']:
  ofd=case(source,w/(kind+'.ofd'),kind);cli('render',ofd,1,160,120,w/(kind+'-native.png'));cli('convert-pdf',ofd,w/(kind+'.pdf'));pdf=PdfReader(w/(kind+'.pdf'),strict=True);assert len(pdf.pages)==2;cli('export-svg',ofd,1,4,w/(kind+'.svg'));render(w/(kind+'.svg'),w/(kind+'-svg.png'));call(['/usr/bin/pdftocairo','-png','-f','1','-l','1','-singlefile','-scale-to-x','160','-scale-to-y','120',w/(kind+'.pdf'),w/(kind+'-pdf')],external=True)
  points,expected=safe_pixels(kind);query=w/(kind+'-queries.tsv');query.write_text(''.join(f'{px}\t{py}\n'for x,y,px,py in points));v=call(['/usr/bin/java','-Djava.awt.headless=true','-cp',a.java_classes.resolve(),'ZeroSegmentOracle',kind,query],external=True);assert v.stdout.strip()==''.join('1'if x else'0'for x in expected);r['javaChecks'].append(dict(kind=kind,queries=len(points),different=0,reference='compiled pinned DrawStyle -> JDK21.0.12.1 BasicStroke'))
  for suffix in ['native','pdf','svg']:
   with Image.open(w/(kind+'-'+suffix+'.png'))as im:
    im=im.convert('RGB');assert im.size==(160,120)
    for (x,y,_,_),inside in zip(points,expected):assert im.getpixel((x,y))==((127 if kind=='overlap'else 0,)*3 if inside else(255,255,255)),(kind,suffix,x,y,im.getpixel((x,y)),inside)
   r['coreChecks'].append(dict(kind=kind,route=suffix,pixels=len(points),differentChannels=0,scope='conservative interior/exterior only; edge band excluded'))
 expected=ideal_circle();Image.frombytes('RGB',(160,120),expected).save(w/'ideal-8x-circle.png')
 with Image.open(w/'plain-native.png')as im:actual=im.convert('RGB').tobytes()
 diff=[abs(x-y)for x,y in zip(actual,expected)];r['strictNativeIdeal8x']=dict(dimensions=[160,120],differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0,passed=actual==expected,reference='exact integer circle at all64 native sample positions; final half-away RGB quantization');r['strictNativeIdeal8xPassed']=actual==expected
 # Original whole document remains intact: real two pages and all source text.
 cli('convert-pdf',source,w/'source.pdf');pdf=PdfReader(w/'source.pdf',strict=True);assert len(pdf.pages)==2;assert '中文表单Points'==''.join(pdf.pages[0].extract_text().split());assert '中文测试Markers'==''.join(pdf.pages[1].extract_text().split())
 for page in [1,2]:cli('render',source,page,400,320,w/f'source-{page}.png');cli('export-svg',source,page,4,w/f'source-{page}.svg');render(w/f'source-{page}.svg',w/f'source-svg-{page}.png')
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])));cli('edit-ofd',plan,w/'edited.ofd',source);cli('merge-ofd',w/'merged.ofd',source,w/'edited.ofd');cli('convert-pdf',w/'merged.ofd',w/'merged.pdf');merged=PdfReader(w/'merged.pdf',strict=True);assert len(merged.pages)==5 and''.join(merged.pages[4].extract_text().split())=='中文表单Points';cli('render',w/'merged.ofd',5,320,400,w/'merged-5.png')
 with Image.open(w/'merged-5.png')as im:
  im=im.convert('RGB');assert im.getpixel((280,40))==(20,100,180)and im.getpixel((280,80))==(20,100,180)and im.getpixel((171,74))==(140,30,60)
 for name,path in [('bare','M 10 10'),('arc','M 10 10 A 1 1 0 0 0 10 10 L 10 10')]:
  no=case(source,w/(name+'.ofd'),'plain',path);cli('render',no,1,160,120,w/(name+'-refused.png'),expected=1);assert not(w/(name+'-refused.png')).exists()
 r['functionalPassed']=True
finally:
 (w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2));sys.exit(0 if r['functionalPassed']and r['strictNativeIdeal8xPassed']else 1)
