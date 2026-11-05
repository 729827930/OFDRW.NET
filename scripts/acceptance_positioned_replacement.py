#!/usr/bin/env python3
"""Fixed-position text: independent literal mutation, coordinates and Unicode controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir','ordinary-assets']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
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
 x=PdfReader(pdf,strict=True);y=PdfReader(pdfref,strict=True);text=lambda d,p:''.join(d.pages[p-1].extract_text().split());assert text(x,page)==text(y,refpage)and required in text(x,page)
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
 with zipfile.ZipFile(path)as z:return[[t for t in E.fromstring(z.read(p)).iter(q+'TextObject')if len(t.findall(q+'TextCode'))==3]for p in pages(z)]
def slots(t):return[c.attrib for c in t.findall(q+'TextCode')]
def delta(raw,count):
 values=[];tokens=(raw or'').split();i=0
 while i<len(tokens):
  n=1
  if tokens[i]=='g':n=int(tokens[i+1]);i+=2
  values.extend([float(tokens[i])]*n);i+=1
 while len(values)<max(0,count-1):values.append(values[-1]if values else 0)
 return values

def positions(t):
 # Match the renderer's declared-anchor semantics, not the previous code's cursor.
 b=list(map(float,t.attrib['Boundary'].split()));m=list(map(float,t.get('CTM','1 0 0 1 0 0').split()));m[4]+=b[0];m[5]+=b[1];x=y=0;result=[]
 for c in t.findall(q+'TextCode'):
  if'X'in c.attrib:x=float(c.attrib['X'])
  if'Y'in c.attrib:y=float(c.attrib['Y'])
  xx,yy=x,y;text=c.text or'';dx=delta(c.get('DeltaX'),len(text));dy=delta(c.get('DeltaY'),len(text))
  for i,ch in enumerate(text):
   result.append((m[0]*xx+m[2]*yy+m[4],m[1]*xx+m[3]*yy+m[5]))
   if i+1<len(text):xx+=dx[i];yy+=dy[i]
 return result

def prepare(source,target,texts):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
  pagepaths=set(pages(z))
  for n in z.namelist():
   raw=z.read(n)
   if n in pagepaths:
    root=E.fromstring(raw)
    for t in root.iter(q+'TextObject'):
     codes=t.findall(q+'TextCode')
     if len(codes)==3:
      for c,value in zip(codes,texts):c.text=value
    raw=E.tostring(root,encoding='utf-8')
   out.writestr(n,raw)

def plan(source,content):return dict(modificationDate='2026-11-05',operations=[dict(action='replace-positioned-text',page=i,object=int(t.attrib['ID']),texts=content)for i,row in enumerate(fields(source),1)for t in row])
def check(source,result,content):
 old=fields(source);new=fields(result);assert len(old)==len(new);count=0
 for a,b in zip(old,new):
  assert len(a)==len(b)
  for x,y in zip(a,b):
   assert slots(x)==slots(y);assert positions(x)==positions(y),(positions(x),positions(y));assert[x.get(n,'0')for n in ['ReadDirection','CharDirection']]==[y.get(n,'0')for n in ['ReadDirection','CharDirection']];assert[(c.text or'')for c in y.findall(q+'TextCode')]==content;count+=1
 return count
try:
 source=a.assets/'positioned.ofd';control=w/'literal-control.ofd';content=['单表','','文中'];prepare(source,control,content);edit=w/'replace.json';edit.write_text(json.dumps(plan(source,content),ensure_ascii=False));run(['edit-ofd',edit,w/'replaced.ofd',source]);r['exactAttributeAndBaselineFields']=check(source,w/'replaced.ofd',content);assert r['exactAttributeAndBaselineFields']==8
 rotate=w/'rotate.json';rotate.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for name,path in [('actual',w/'replaced.ofd'),('control',control)]:run(['edit-ofd',rotate,w/f'edited-{name}.ofd',path]);run(['merge-ofd',w/f'merged-{name}.ofd',w/f'edited-{name}.ofd',w/f'edited-{name}.ofd'])
 for name,path in [('replaced',w/'replaced.ofd'),('control',control),('merged-actual',w/'merged-actual.ofd'),('merged-control',w/'merged-control.ofd')]:run(['convert-pdf',path,w/(name+'.pdf')])
 for page in [1,2]:compare(w/'replaced.ofd',control,w/'replaced.pdf',w/'control.pdf',page,page,'replaced-'+str(page),120,100)
 assert len(PdfReader(w/'merged-actual.pdf').pages)==6
 for page,(ww,hh)in enumerate([(100,120),(120,100),(100,120)]*2,1):compare(w/'merged-actual.ofd',w/'merged-control.ofd',w/'merged-actual.pdf',w/'merged-control.pdf',page,page,'merged-'+str(page),ww,hh)
 # Independent owned synthetic font fixture: retain AB/BMP, map its existing final glyph to Han U+20000.
 with TTFont(a.ordinary_assets/'synthetic.ttf')as font:
  for table in font['cmap'].tables:
   if table.format==12:table.cmap[0x20000]=table.cmap.pop(0x1f600)
  data=io.BytesIO();font.save(data);fb=data.getvalue()
 (w/'owned-han.ttf').write_bytes(fb)
 document=f'<ofd:Document xmlns:ofd="{q[1:-1]}"><ofd:CommonData><ofd:MaxUnitID>5</ofd:MaxUnitID><ofd:PageArea><ofd:PhysicalBox>0 0 100 80</ofd:PhysicalBox></ofd:PageArea><ofd:PublicRes>Res.xml</ofd:PublicRes></ofd:CommonData><ofd:Pages><ofd:Page ID="2" BaseLoc="Page.xml"/></ofd:Pages></ofd:Document>'
 page=f'<ofd:Page xmlns:ofd="{q[1:-1]}"><ofd:Content><ofd:Layer ID="3"><ofd:TextObject ID="4" Boundary="5 10 55 35" Font="1" Size="4" HScale="0.9" ReadDirection="90" CharDirection="90"><ofd:TextCode X="8" Y="12" DeltaX=" g +1 9.0 " DeltaY="-1">AB</ofd:TextCode><ofd:TextCode X="25"/><ofd:TextCode DeltaX="g +1 8" DeltaY="g +1 -1">AB中</ofd:TextCode></ofd:TextObject></ofd:Layer></ofd:Content></ofd:Page>'
 with zipfile.ZipFile(w/'scalar.ofd','x',zipfile.ZIP_DEFLATED)as z:
  z.writestr('OFD.xml',f'<ofd:OFD xmlns:ofd="{q[1:-1]}" Version="1.0" DocType="OFD"><ofd:DocBody><ofd:DocInfo><ofd:DocID>scalar202</ofd:DocID></ofd:DocInfo><ofd:DocRoot>Doc/Document.xml</ofd:DocRoot></ofd:DocBody></ofd:OFD>');z.writestr('Doc/Document.xml',document);z.writestr('Doc/Page.xml',page);z.writestr('Doc/Res.xml',f'<ofd:Res xmlns:ofd="{q[1:-1]}" BaseLoc="."><ofd:Fonts><ofd:Font ID="1" FontName="OFDRW Synthetic"><ofd:FontFile>font.ttf</ofd:FontFile></ofd:Font></ofd:Fonts></ofd:Res>');z.writestr('Doc/font.ttf',fb)
 scalar=['中\U00020000','','中BA'];prepare(w/'scalar.ofd',w/'scalar-control.ofd',scalar);sp=w/'scalar.json';sp.write_text(json.dumps(plan(w/'scalar.ofd',scalar),ensure_ascii=False));run(['edit-ofd',sp,w/'scalar-replaced.ofd',w/'scalar.ofd']);assert check(w/'scalar.ofd',w/'scalar-replaced.ofd',scalar)==1
 for name in ['scalar-replaced','scalar-control']:run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
 compare(w/'scalar-replaced.ofd',w/'scalar-control.ofd',w/'scalar-replaced.pdf',w/'scalar-control.pdf',1,1,'scalar',100,80,'中\U00020000');r['scalarNotUtf16CountPassed']=True
 for kind in ['count','script','legacy','pending']:
  value=plan(source,content);value['operations']=value['operations'][:1]
  if kind=='count':value['operations'][0]['texts']=['单','表','文中']
  elif kind=='script':value['operations'][0]['texts']=['😀中','','文中']
  elif kind=='legacy':value['operations'][0]['action']='replace-text-codes'
  else:value['operations'].append(dict(value['operations'][0]))
  p=w/(kind+'.json');p.write_text(json.dumps(value,ensure_ascii=False));out=w/('refused-'+kind+'.ofd');run(['edit-ofd',p,out,source],1);assert not out.exists()
 sentinel=w/'preserved.ofd';sentinel.write_bytes(b'preserved');run(['edit-ofd',edit,sentinel,source],1);assert sentinel.read_bytes()==b'preserved';assert not list((w/'clean').iterdir());r.update(semanticPassed=True,strictPairsPassed=all(v['differentChannels']==0 for v in r['pairs']),scope='Direct original host TextCodes with equal per-code scalar counts only. Exact parsed X/Y/DX/DY strings and baselines retained; independent literal controls;27 samebackend pairs at2ppm. No vertical shaping/automatic advances, clips/maps/actions/stroke/template editing, redaction or whole-library visual pass. Original automatic APIs keep refusal.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(semanticPassed=r['semanticPassed'],strictPairsPassed=r['strictPairsPassed'],calls=len(r['calls']),pairs=len(r['pairs']))))
if not r['semanticPassed']or not r['strictPairsPassed']:raise SystemExit(1)
