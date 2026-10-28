# Independent FontTools/anchor/PDF text-state oracle; repository MIT license.
from pathlib import Path
import io,json,os,posixpath,re,subprocess,zipfile,xml.etree.ElementTree as E
import numpy as np
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import DecomposingRecordingPen
from pypdf import PdfReader
from PIL import Image
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=repo/'artifacts/local-increment-17/packaged/published/Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';I=(1,0,0,1,0,0);env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');commands=[]
def run(args,exit=0):
 p=subprocess.run(list(map(str,args)),cwd=w,env=env,capture_output=True,text=True,timeout=120);commands.append({'command':list(map(str,args)),'exit':p.returncode,'expected':exit,'stderr':p.stderr.strip()});assert p.returncode==exit and'Unhandled exception'not in p.stderr,(args,p.stderr);return p

def then(m,n):
 a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def matrix(e):return tuple(map(float,e.attrib.get('CTM','1 0 0 1 0 0').split()))
def world(e,p):x,y=point(matrix(e),p);bx,by,*_=map(float,e.attrib['Boundary'].split());return(x+bx,y+by)
def resolve(base,v):return posixpath.normpath(v.lstrip('/')if v.startswith('/')else posixpath.join(base,v)).lstrip('/')
def xml(b):return E.fromstring(b,parser=E.XMLParser(target=E.TreeBuilder(insert_comments=True)))
def read(path):
 with zipfile.ZipFile(path)as z:data={n:z.read(n)for n in z.namelist()}
 d=xml(data['Doc_0/Document.xml']);pages=[xml(data[resolve('Doc_0',p.attrib['BaseLoc'])])for p in d.findall(q+'Pages/'+q+'Page')];fonts={}
 for node in d.findall(q+'CommonData/'+q+'PublicRes')+d.findall(q+'CommonData/'+q+'DocumentRes'):
  name=resolve('Doc_0',node.text);r=xml(data[name]);base=resolve(posixpath.dirname(name),r.attrib.get('BaseLoc',''))
  for f in r.iter(q+'Font'):fonts[f.attrib['ID']]=data[resolve(base,f.find(q+'FontFile').text)]
 return pages,fonts,data
src,oldfonts,olddata=read(w/'anchors-source.ofd');old=next(e for e in src[0].iter(q+'TextObject')if e.attrib['ID']=='8');out,fonts,parts=read(w/'anchors-edited.ofd');baseline,_,_=read(w/'anchors-baseline-edited.ofd');ex=json.loads((w/'anchor-expectations.json').read_text());full=ex['replacement'];values=[full,['','测试','','','','A',''],['']*7];R=(0,1,-1,0,80,0);W=then((-1,.1,.2,1,95,-1),R);worlds=[W,I,I];tt=TTFont(io.BytesIO(oldfonts[old.attrib['Font']]));gs=tt.getGlyphSet();cmap=tt.getBestCmap();results=[];wantGlyphs=[]
headerObject=next(e for n,b in olddata.items()if n.startswith('Doc_0/Templates/')and n.endswith('.xml')for e in xml(b).iter(q+'TextObject')if e.attrib['Size']=='3')
headerCode=headerObject.find(q+'TextCode');headerDeltas=list(map(float,headerCode.attrib.get('DeltaX','').split()));headerSource=[];hx=float(headerCode.attrib['X']);hy=float(headerCode.attrib['Y'])
for i,ch in enumerate(headerCode.text):
 headerSource.append((ch,world(headerObject,(hx,hy))))
 if i<len(headerCode.text)-1:hx+=headerDeltas[i]
def nodes(e):return['comment:'+str(c.text)if c.tag is E.Comment else c.tag.split('}')[-1]for c in e]
assert nodes(next(e for e in baseline[0].iter(q+'TextObject')if e.attrib['Size']=='6'))==nodes(old)
for page,vals,wm in zip(out,values,worlds):
 target=next(e for e in page.iter(q+'TextObject')if e.attrib['Size']=='6');assert fonts[target.attrib['Font']]==oldfonts[old.attrib['Font']];codes=target.findall(q+'TextCode');assert len(codes)==7;ax=ay=0;maximum=0;controls=0;positions=[];glyphs=[]
 for i,(code,text,(x,y))in enumerate(zip(codes,vals,ex['positions'])):
  assert(code.text or'')==text;assert('X'in code.attrib)==(x is not None)and('Y'in code.attrib)==(y is not None)
  if x is not None:assert float(code.attrib['X'])==x;ax=x
  if y is not None:assert float(code.attrib['Y'])==y;ay=y
  positions.append((ax,ay));cursor=ax;expected=[tt['hmtx'][cmap[ord(c)]][0]*6/tt['head'].unitsPerEm*1.2 for c in text];deltas=list(map(float,code.attrib.get('DeltaX','').split()));assert len(deltas)==max(0,len(text)-1)and all(abs(a-b)<1e-12 for a,b in zip(deltas,expected[:-1]))
  for ch,adv in zip(text,expected):
   glyphs.append((ch,point(wm,world(old,(cursor,ay)))));pen=DecomposingRecordingPen(gs);gs[cmap[ord(ch)]].draw(pen)
   for op,pairs in pen.value:
    for p in pairs:
     if p is None:continue
     local=(cursor+p[0]*6/tt['head'].unitsPerEm*1.2,ay-p[1]*6/tt['head'].unitsPerEm);a=world(target,local);b=point(wm,world(old,local));maximum=max(maximum,*[abs(a-b)for a,b in zip(a,b)]);controls+=1
   cursor+=adv
 assert positions==[(2,9),(2,9),(35,9),(35,21),(6,33),(6,33),(45,33)]and maximum<1e-10
 header=[(c,point(R if wm==W else I,p))for c,p in headerSource];wantGlyphs.append(header+glyphs);results.append({'textCodes':vals,'resolvedAnchors':positions,'controls':controls,'maxWorldErrorMm':maximum,'fontBytesExact':True,'optionalAxisPresenceExact':True})
run([cli,'convert-pdf',w/'anchors-edited.ofd',w/'anchors-edited-verified.pdf']);pdf=PdfReader(w/'anchors-edited-verified.pdf',strict=True);logical=[];pdfErrors=[]
for page,wanted in zip(pdf.pages,wantGlyphs):
 maps={};widths={};fontmat={}
 for name,f in page['/Resources']['/Font'].items():
  f=f.get_object();mapping={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',f['/ToUnicode'].get_object().get_data(),re.S):
   for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):mapping[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
  maps[str(name)]=mapping;widths[str(name)]={int(f['/FirstChar'])+i:float(v)for i,v in enumerate(f['/Widths'])};fontmat[str(name)]=float(f['/FontMatrix'][0])
 cm=I;stack=[];tm=I;font=None;size=1;hz=1;xpos=0;mode=0;actual=[];height=float(page.mediabox.height)*25.4/72
 for v,op in page.get_contents().operations:
  if op==b'q':stack.append(cm)
  elif op==b'Q':cm=stack.pop()
  elif op==b'cm':cm=then(tuple(map(float,v)),cm)
  elif op==b'BT':tm=I;xpos=0
  elif op==b'Tm':tm=tuple(map(float,v));xpos=0
  elif op==b'Tf':font=str(v[0]);size=float(v[1])
  elif op==b'Tz':hz=float(v[0])/100
  elif op==b'Tr':mode=int(v[0])
  elif op==b'TJ':
   assert mode==3
   for token in v[0]:
    if isinstance(token,(int,float)):xpos-=float(token)/1000*size*hz
    else:
     for code in(bytes(token)if isinstance(token,bytes)else token.original_bytes):
      x,y=point(then(tm,cm),(xpos,0));actual.append((maps[font][code],(x*25.4/72,height-y*25.4/72)));xpos+=widths[font][code]*fontmat[font]*size*hz
 assert ''.join(t for t,p in actual)==''.join(t for t,p in wanted)
 assert len(actual)==len(wanted);error=max((abs(a-b)for(_,p),(_,q0)in zip(actual,wanted)for a,b in zip(p,q0)),default=0);assert error<1e-10,error;logical.append(''.join(t for t,p in actual));pdfErrors.append({'glyphs':len(actual),'maxOriginErrorMm':error,'actual':[{'text':t,'originMm':p}for t,p in actual]})
# Raw XML + FontTools measured reference independently bypasses replacement API.
for name in['anchors-baseline-edited','anchors-reference']:
 run([cli,'convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);run([cli,'render',w/(name+'.ofd'),1,800,640,w/(name+'-native.png')])
 for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/(name+'.pdf'),w/(name+'-'+tool)])
identity={tool:np.array_equal(np.array(Image.open(w/('anchors-baseline-edited-'+tool+'.png'))),np.array(Image.open(w/('anchors-reference-'+tool+'.png'))))for tool in['native','pdftocairo','pdftoppm']};assert all(identity.values()),identity
# Strict actual CLI failures retain protected source/output semantics.
negatives=[{'action':'replace-text-codes','page':1,'object':8,'texts':full[:-1]},{'action':'replace-text-codes','page':1,'object':8,'texts':full[:-1]+[None]},{'action':'replace-text-codes','page':1,'object':8,'texts':[]},{'action':'replace-text-codes','page':1,'object':8,'texts':['']*257},{'action':'replace-text','page':1,'object':8,'text':'中文'}]
for i,op in enumerate(negatives):
 p=w/f'negative-{i}.json';p.write_text(json.dumps({'operations':[op]},ensure_ascii=False));output=w/f'negative-{i}.ofd';run([cli,'edit-ofd',p,output,w/'anchors-source.ofd'],1);assert not output.exists()
r={'passed':True,'geometryAndAnchors':results,'sourceNodeCommentColorOrderExact':True,'literalToUnicode':logical,'everyHiddenPdfGlyphOrigin':pdfErrors,'rawXmlFontToolsReferencePixelIdentity':identity,'referenceLimit':'FontToolsmetrics/rawXMLindependent;existingproductrenderpathsreplayed,nofullfontengineparityclaim.','cliRefusalsNoOutput':len(negatives),'commands':commands};(w/'geometry-pdf-checks.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':True,'controls':sum(v['controls']for v in results),'maxPdfGlyphOriginErrorMm':max(v['maxOriginErrorMm']for v in pdfErrors),'glyphOrigins':sum(v['glyphs']for v in pdfErrors),'identity':identity,'logical':logical},ensure_ascii=False))
