# Independent FontTools/control point/ToUnicode/reference-pixel oracle; repository MIT.
from pathlib import Path
import io,json,os,posixpath,re,subprocess,zipfile,xml.etree.ElementTree as E,hashlib
import numpy as np
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import DecomposingRecordingPen
from pypdf import PdfReader
from PIL import Image
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=repo/'artifacts/local-increment-16/packaged/published/Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');commands=[];I=(1,0,0,1,0,0)
def run(a):
 p=subprocess.run(list(map(str,a)),env=env,cwd=w,capture_output=True,text=True,timeout=120);commands.append({'command':list(map(str,a)),'exit':p.returncode,'stderr':p.stderr.strip()});assert p.returncode==0,(a,p.stderr);return p

def then(m,n):
 a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def matrix(e):return tuple(map(float,e.attrib.get('CTM','1 0 0 1 0 0').split()))
def box(e):return tuple(map(float,e.attrib['Boundary'].split()))
def world(e,p):a,b=point(matrix(e),p);bb=box(e);return(a+bb[0],b+bb[1])
def resolve(base,v):return posixpath.normpath(v.lstrip('/')if v.startswith('/')else posixpath.join(base,v)).lstrip('/')
def read(path):
 with zipfile.ZipFile(path)as z:data={n:z.read(n)for n in z.namelist()}
 doc=E.fromstring(data['Doc_0/Document.xml']);pages=[E.fromstring(data[resolve('Doc_0',p.attrib['BaseLoc'])])for p in doc.findall(q+'Pages/'+q+'Page')];fonts={}
 for node in doc.findall(q+'CommonData/'+q+'PublicRes')+doc.findall(q+'CommonData/'+q+'DocumentRes'):
  name=resolve('Doc_0',node.text);r=E.fromstring(data[name]);base=resolve(posixpath.dirname(name),r.attrib.get('BaseLoc',''))
  for e in r.iter(q+'Font'):fonts[e.attrib['ID']]=data[resolve(base,e.find(q+'FontFile').text)]
 return pages,fonts,data
sources={label:read(w/('scope-'+label+'.ofd'))for label in['A','B']};out,fonts,data=read(w/'text-own-edited.ofd');expect=json.loads((w/'metric-expectations.json').read_text());results=[]
W=then((-1,.15,.25,1,80,-3),(0,1,-1,0,110,10))
for page,label,txt,wm in[(0,'A','A中 A',W),(1,'B','AA',I),(2,'A','',I)]:
 old=next(e for e in sources[label][0][0].iter(q+'TextObject')if e.attrib['ID']=='8');new=next(e for e in out[page].iter(q+'TextObject')if e.attrib['Size']=='5');c=new.find(q+'TextCode');assert c.text in[txt,None]and(c.text or'')==txt;assert float(c.attrib['X'])==2 and float(c.attrib['Y'])==7 and float(new.attrib['HScale'])==1.2
 binary=fonts[new.attrib['Font']];assert binary==sources[label][1][old.attrib['Font']];tt=TTFont(io.BytesIO(binary));gs=tt.getGlyphSet();cmap=tt.getBestCmap();expected=[tt['hmtx'][cmap[ord(ch)]][0]*5/tt['head'].unitsPerEm*1.2 for ch in txt];deltas=list(map(float,c.attrib.get('DeltaX','').split()));assert len(deltas)==max(0,len(txt)-1)and all(abs(a-b)<1e-12 for a,b in zip(deltas,expected[:-1]));cursor=2;maximum=0;points=0
 for ch,advance in zip(txt,expected):
  pen=DecomposingRecordingPen(gs);gs[cmap[ord(ch)]].draw(pen)
  for op,values in pen.value:
   for p in values:
    if p is None:continue
    local=(cursor+p[0]*5/tt['head'].unitsPerEm*1.2,7-p[1]*5/tt['head'].unitsPerEm);a=world(new,local);b=point(wm,world(old,local));maximum=max(maximum,*[abs(x-y)for x,y in zip(a,b)]);points+=1
  cursor+=advance
 assert maximum<1e-10
 results.append({'page':page+1,'fontScope':label,'text':txt,'measuredDeltaX':deltas,'fontToolsExpected':expected[:-1],'fontBytesExact':True,'controlPoints':points,'maxWorldErrorMm':maximum})
run([cli,'convert-pdf',w/'text-own-edited.ofd',w/'text-own-edited.pdf']);pdf=PdfReader(w/'text-own-edited.pdf',strict=True);logical=[]
for p in pdf.pages:
 maps={}
 for name,f in p['/Resources']['/Font'].items():
  d={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',f.get_object()['/ToUnicode'].get_object().get_data(),re.S):
   for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):d[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
  maps[str(name)]=d
 text='';font=None;mode=0
 for operands,op in p.get_contents().operations:
  if op==b'Tf':font=str(operands[0])
  elif op==b'Tr':mode=int(operands[0])
  elif op==b'TJ':
   assert mode==3
   for token in operands[0]:
    if not isinstance(token,(int,float)):
     for v in(bytes(token)if isinstance(token,bytes)else token.original_bytes):text+=maps[font][v]
 logical.append(text)
assert logical==['OFDRW.NETA中 A','OFDRW.NETAA','OFDRW.NET'],logical
# ReferenceB is independently authored raw TextCode+FontToolsDeltaX, bypassing editor.
# This checks replacement pixels with the existing rasterizers, not independent font-engine parity.
run([cli,'convert-pdf',w/'reference-B.ofd',w/'reference-B.pdf']);run([cli,'render',w/'text-own-edited.ofd',2,800,640,w/'text-own-page2-native.png']);run([cli,'render',w/'reference-B.ofd',1,800,640,w/'reference-B-native.png']);exact={'native':np.array_equal(np.array(Image.open(w/'text-own-page2-native.png')),np.array(Image.open(w/'reference-B-native.png')))}
for tool in['pdftocairo','pdftoppm']:
 for name,page in[('text-own-edited',2),('reference-B',1)]:run(['/usr/bin/'+tool,'-f',page,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/(name+'.pdf'),w/(name+'-'+tool)])
 exact[tool]=np.array_equal(np.array(Image.open(w/('text-own-edited-'+tool+'.png'))),np.array(Image.open(w/('reference-B-'+tool+'.png'))))
assert all(exact.values()),exact
report={'passed':True,'geometryAndMetrics':results,'exactLogicalToUnicode':logical,'independentlyAuthoredReferenceBPixelIdentity':exact,'referenceScope':'IndependentFontTools advances+rawXML text edit; existing product native/PDF render paths replayed, no standalonefontengine/completevisualparityclaim.','commands':commands};(w/'geometry-pdf-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='commands'},ensure_ascii=False))
