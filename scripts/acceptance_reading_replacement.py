#!/usr/bin/env python3
"""Reading-axis replacement: pinned Java offsets, FontTools and literal XML controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir','upstream','font']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'
assert os.environ.get('DOTNET_CLI_HOME')and Path(os.environ['DOTNET_CLI_HOME']).is_dir()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';r=dict(semanticPassed=False,strictPairsPassed=False,calls=[],pairs=[],pages=[],browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pair(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size;d=[abs(v-u)for v,u in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def compare(actual,control,pdf,pdfref,page,refpage,label,mmw,mmh,required="中文表单"):
 x=PdfReader(pdf,strict=True);y=PdfReader(pdfref,strict=True);text=lambda d,p:''.join(d.pages[p-1].extract_text().split());assert text(x,page)==text(y,refpage)and required in text(x,page);assert text(x,page).count('Wi中A文')==8
 for d,n in [(x,page),(y,refpage)]:
  box=d.pages[n-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
 width,height=mmw*2,mmh*2
 for path,n,kind in [(actual,page,'actual'),(control,refpage,'control')]:
  base=w/(label+'-'+kind);run(['render',path,n,width,height,base.with_suffix('.png')]);run(['export-svg',path,n,2,base.with_suffix('.svg')]);validate(base.with_suffix('.svg').read_bytes());render(base.with_suffix('.svg'),w/(label+'-'+kind+'-svg.png'))
 pair(w/(label+'-actual.png'),w/(label+'-control.png'),label+' Native');pair(w/(label+'-actual-svg.png'),w/(label+'-control-svg.png'),label+' RSVG');cairo(pdf,page,width,height,w/(label+'-actual-cairo'));cairo(pdfref,refpage,width,height,w/(label+'-control-cairo'));pair(w/(label+'-actual-cairo.png'),w/(label+'-control-cairo.png'),label+' Cairo');
 for kind in ['actual','control']:
  for suffix in ['.png','-svg.png','-cairo.png']:
   with Image.open(w/(label+'-'+kind+suffix))as image:assert image.size==(width,height),(label,kind,suffix,image.size,(width,height))
 r['pages'].append(dict(label=label,unicode=text(x,page),physicalMM=[mmw,mmh]))

def location(base,path):
 import posixpath
 return posixpath.normpath(path.lstrip('/')if path.startswith('/')else posixpath.join(base,path))
def pages(z):
 root=E.fromstring(z.read('OFD.xml'));docpath=location('',root.find(q+'DocBody/'+q+'DocRoot').text);doc=E.fromstring(z.read(docpath));return[location(str(Path(docpath).parent),p.attrib['BaseLoc'])for p in doc.find(q+'Pages')]
def fields(path):
 with zipfile.ZipFile(path)as z:return[[t for t in E.fromstring(z.read(p)).iter(q+'TextObject')if 'ReadDirection'in t.attrib]for p in pages(z)]
assert subprocess.check_output(['git','rev-parse','HEAD'],cwd=a.upstream,text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
j=w/'java';j.mkdir();r['javaSourceHashes']={}
base=a.upstream/'ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas'
for n in ['TextMeasureTool.java','MeasureBody.java','TextMetricsArea.java']:
 b=(base/n).read_bytes();(j/n).write_bytes(b);r['javaSourceHashes'][n]=hashlib.sha256(b).hexdigest()
(j/'FontSetting.java').write_text('''package org.ofdrw.layout.element.canvas;
public class FontSetting {int r,c;double s,l;String t;double[] w;
public int getReadDirection(){return r;} public int getCharDirection(){return c;}
public Double getFontSize(){return s;} public Double getLetterSpacing(){return l;}
public double charWidth(char x){return w[t.indexOf(x)];}
public java.awt.geom.Rectangle2D box(char x){return new java.awt.geom.Rectangle2D.Double(0,0,charWidth(x),s);}}
''')
(j/'Oracle.java').write_text('''package org.ofdrw.layout.element.canvas;
public class Oracle {public static void main(String[] a){FontSetting f=new FontSetting();f.t=a[0];f.s=Double.parseDouble(a[1]);f.l=Double.parseDouble(a[2]);f.w=new double[a.length-3];for(int i=3;i<a.length;i++)f.w[i-3]=Double.parseDouble(a[i]);
for(int r=0;r<360;r+=90)for(int c=0;c<360;c+=90){f.r=r;f.c=c;MeasureBody b=TextMeasureTool.measureWithWith(f.t,f);System.out.print(r+" "+c+" "+b.width+" "+b.firstCharOffsetX+" "+b.firstCharOffsetY);for(double v:b.offset)System.out.print(" "+v);System.out.println();}}}
''')
subprocess.run(['java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',str(j),*map(str,j.glob('*.java'))],check=True,capture_output=True,text=True)
r['javaVersion']=subprocess.run(['java','-version'],check=True,capture_output=True,text=True).stderr
r['fontToolsChecks']=0;r['javaOffsetChecks']=0
content='Wi中A文'
with TTFont(a.font)as f:
 cmap=f.getBestCmap();widths=[f['hmtx'].metrics[cmap[ord(c)]][0]*(4/f['head'].unitsPerEm)*.75 for c in content]
line=subprocess.check_output(['java','-cp',str(j),'org.ofdrw.layout.element.canvas.Oracle',content,'4','0',*map(str,widths)],text=True)
(w/'java-offsets.txt').write_text(line);oracle={}
for row in line.splitlines():
 values=row.split();oracle[(int(values[0]),int(values[1]))]=list(map(float,values[5:]))
def plan(source):return dict(modificationDate='2026-11-05',operations=[dict(action='replace-reading-text',page=i,object=int(t.attrib['ID']),texts=[content])for i,row in enumerate(fields(source),1)for t in row])
def prepared(source,target):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
  pp=set(pages(z))
  for name in z.namelist():
   raw=z.read(name)
   if name in pp:
    root=E.fromstring(raw)
    for t in root.iter(q+'TextObject'):
     read=int(t.get('ReadDirection','0'));char=int(t.get('CharDirection','0'));c=t.find(q+'TextCode');c.text=content
     for n in ['DeltaX','DeltaY']:c.attrib.pop(n,None)
     offsets=oracle[(read,char)];c.set('DeltaY'if read%180 else'DeltaX',' '.join(format(v,'.17g')for v in offsets))
    raw=E.tostring(root,encoding='utf-8')
   out.writestr(name,raw)
def check(source,result):
 before=fields(source);after=fields(result)
 assert len(before)==len(after)==2
 for aa,bb in zip(before,after):
  assert len(aa)==len(bb)==8
  for a,b in zip(aa,bb):
   read=int(a.get('ReadDirection','0'));char=int(a.get('CharDirection','0'));ca=a.find(q+'TextCode');cb=b.find(q+'TextCode')
   assert cb.text==content
   for n in ['X','Y']:assert ca.get(n)==cb.get(n)
   for n in ['Boundary','HScale','ReadDirection','CharDirection','Size']:assert a.get(n)==b.get(n)
   assert list(map(float,a.get('CTM','1 0 0 1 0 0').split()))==list(map(float,b.get('CTM','1 0 0 1 0 0').split()))
   attr='DeltaY'if read%180 else'DeltaX';assert cb.get('DeltaX'if read%180 else'DeltaY')is None
   actual=list(map(float,cb.get(attr).split()));expected=oracle[(read,char)];assert len(actual)==len(expected)==4
   assert all(abs(x-y)<1e-12 for x,y in zip(actual,expected)),(actual,expected)
   r['javaOffsetChecks']+=1
   following=read%180==char%180 and read!=char
   formula=[(-1 if read>=180 else 1)*(widths[i+int(following)]if read%180==char%180 else 4)for i in range(4)]
   assert all(abs(x-y)<1e-12 for x,y in zip(actual,formula));r['fontToolsChecks']+=1
try:
 source=a.assets/'reading-replacement/source.ofd';control=w/'control.ofd';prepared(source,control)
 p=w/'replace.json';p.write_text(json.dumps(plan(source),ensure_ascii=False));actual=w/'actual.ofd';run(['edit-ofd',p,actual,source]);check(source,actual)
 rotate=w/'rotate.json';rotate.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=2,before=3)])))
 for name,path in [('actual',actual),('control',control)]:
  run(['edit-ofd',rotate,w/f'edited-{name}.ofd',path]);run(['merge-ofd',w/f'merged-{name}.ofd',w/f'edited-{name}.ofd',w/f'edited-{name}.ofd'])
 for name in ['actual','control','merged-actual','merged-control']:run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
 for page in [1,2]:compare(actual,control,w/'actual.pdf',w/'control.pdf',page,page,'replace-'+str(page),200,120)
 for page,(ww,hh)in enumerate([(120,200),(200,120),(200,120)]*2,1):compare(w/'merged-actual.ofd',w/'merged-control.ofd',w/'merged-actual.pdf',w/'merged-control.pdf',page,page,'merged-'+str(page),ww,hh)
 for kind in ['overflow','script','count','pending','legacy']:
  value=plan(source);value['operations']=value['operations'][:1]
  if kind=='overflow':value['operations'][0]['texts']=['中'*100]
  elif kind=='script':value['operations'][0]['texts']=['A\u0301']
  elif kind=='count':value['operations'][0]['texts']=[]
  elif kind=='legacy':value['operations'][0]['action']='replace-positioned-text'
  else:value['operations'].append(dict(value['operations'][0]))
  f=w/(kind+'.json');f.write_text(json.dumps(value));out=w/('refused-'+kind+'.ofd');run(['edit-ofd',f,out,source],1);assert not out.exists()
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'preserved');run(['edit-ofd',p,sentinel,source],1);assert sentinel.read_bytes()==b'preserved'
 assert not list((w/'clean').iterdir());r.update(semanticPassed=True,strictPairsPassed=all(x['differentChannels']==0 for x in r['pairs']),scope='Explicit reading-axis remeasurement. Baselines retained; Java offsets at supplied FontTools widths, no canvas initial offset. Not shaping, redaction, wrap or complete editor equivalence.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(semanticPassed=r['semanticPassed'],strictPairsPassed=r['strictPairsPassed'],calls=len(r['calls']),pairs=len(r['pairs']),java=r['javaOffsetChecks'])))
if not r['semanticPassed']or not r['strictPairsPassed']:raise SystemExit(1)
