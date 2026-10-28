# Owned independent FontTools/PDF visible path and hidden Unicode coordinate oracle; repository MIT.
from pathlib import Path
import io,json,re,posixpath,zipfile,xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen
from pypdf import PdfReader
from pypdf.generic import ContentStream
D=Path(__file__).resolve().parent;W=D/'frozen-controls';N='{http://www.ofdspec.org/2016}';I=(1,0,0,1,0,0)
def then(m,n):
 a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def loc(base,p):return posixpath.normpath(p.lstrip('/')if p.startswith('/')else posixpath.join(base,p))
def read(path):
 with zipfile.ZipFile(path)as z:pp={n:z.read(n)for n in z.namelist()}
 root=E.fromstring(pp['OFD.xml']);dp=root.find(N+'DocBody/'+N+'DocRoot').text;doc=E.fromstring(pp[dp]);base=posixpath.dirname(dp);fonts={};notes={};default=list(map(float,doc.find(N+'CommonData/'+N+'PageArea/'+N+'PhysicalBox').text.split()))
 for ref in list(doc.findall(N+'CommonData/'+N+'PublicRes'))+list(doc.findall(N+'CommonData/'+N+'DocumentRes')):
  rp=loc(base,ref.text);res=E.fromstring(pp[rp]);rb=loc(posixpath.dirname(rp),res.get('BaseLoc','.'))
  for f in res.iter(N+'Font'):fonts[f.get('ID')]=pp[loc(rb,f.find(N+'FontFile').text)]
 ip=loc(base,doc.find(N+'Annotations').text)
 for ref in E.fromstring(pp[ip]):notes[ref.get('PageID')]=list(E.fromstring(pp[loc(posixpath.dirname(ip),ref.find(N+'FileLoc').text)]))
 pages=[]
 for p in doc.find(N+'Pages'):
  page=E.fromstring(pp[loc(base,p.get('BaseLoc'))]);physical=page.find(N+'Area/'+N+'PhysicalBox');pages.append({'box':list(map(float,physical.text.split()))if physical is not None else default,'notes':notes[p.get('ID')]})
 return pages,fonts
class CubicPen(BasePen):
 def __init__(self,gs):super().__init__(gs);self.ops=[]
 def _moveTo(self,p):self.ops.append(('m',list(p)))
 def _lineTo(self,p):self.ops.append(('l',list(p)))
 def _curveToOne(self,a,b,c):self.ops.append(('c',list(a+b+c)))
 def _qCurveToOne(self,a,b):
  x,y=self._getCurrentPoint();self._curveToOne((x+2*(a[0]-x)/3,y+2*(a[1]-y)/3),(b[0]+2*(a[0]-b[0])/3,b[1]+2*(a[1]-b[1])/3),b)
 def _closePath(self):self.ops.append(('h',[]))
 def _endPath(self):pass
source,fonts=read(W/'own-text-0.ofd');fontBytes=fonts['1'];ft=TTFont(io.BytesIO(fontBytes));cmap=ft.getBestCmap();gs=ft.getGlyphSet();upem=ft['head'].unitsPerEm;glyphOps={}
def glyph(ch):
 if ch not in glyphOps:
  pen=CubicPen(gs);gs[cmap[ord(ch)]].draw(pen);glyphOps[ch]=pen.ops
 return glyphOps[ch]
original=[]
for page in source:
 n=page['notes'][0];app=n.find(N+'Appearance');g=app.find(N+'TextObject');code=g.find(N+'TextCode');b=list(map(float,app.get('Boundary').split()));matrix=tuple(map(float,g.get('CTM','1 0 0 1 0 0').split()));size=float(g.get('Size'));x=float(code.get('X'));y=float(code.get('Y'));text=code.text;advances=[ft['hmtx'][cmap[ord(c)]][0]*size/upem for c in text];deltas=list(map(float,code.get('DeltaX','').split()));assert len(deltas)==len(text)-1 and max(abs(a-b)for a,b in zip(deltas,advances[:-1]))<1e-12
 expected=[]
 for ch,advance in zip(text,advances):expected.append({'text':ch,'anchor':(x,y),'sourceMatrix':matrix,'boundary':b,'size':size});x+=advance
 original.append(expected)
results=[]
for rotation in [0,90,180,270]:
 pages,outfonts=read(W/f'own-text-{rotation}.ofd');pdf=PdfReader(W/f'own-text-{rotation}.pdf',strict=True);assert len(pdf.pages)==2;angle={0:I,90:(0,1,-1,0,80,0),180:(-1,0,0,-1,100,80),270:(0,-1,1,0,0,100)}[rotation]
 for index,(page,model,wanted)in enumerate(zip(pdf.pages,pages,original)):
  world=angle if index==0 else I;bx,by,pw,ph=model['box'];note=model['notes'][0];g=note.find(N+'Appearance/'+N+'TextObject');code=g.find(N+'TextCode');oldCode=source[index]['notes'][0].find(N+'Appearance/'+N+'TextObject/'+N+'TextCode');assert code.attrib==oldCode.attrib and code.text==oldCode.text;assert outfonts[g.get('Font')]==fontBytes
  maps={};widths={};fontmat={}
  for name,ref in page['/Resources']['/Font'].items():
   f=ref.get_object();mapping={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',f['/ToUnicode'].get_object().get_data(),re.S):
    for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):mapping[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
   maps[str(name)]=mapping;widths[str(name)]={int(f['/FirstChar'])+i:float(v)for i,v in enumerate(f['/Widths'])};fontmat[str(name)]=float(f['/FontMatrix'][0])
  expected=[]
  for src in wanted:
   ax,ay=point(src['sourceMatrix'],src['anchor']);x0,y0=src['boundary'][:2];expected.append((src['text'],point(world,(ax+x0,ay+y0))))
  cm=I;stack=[];tm=I;xpos=0;font=None;size=1;hz=1;mode=0;hidden=[];visible=[];controls=0;maxControl=0;maxShape=0
  def worldPoint(p):return(p[0]*25.4/72+bx,ph-p[1]*25.4/72+by)
  for operands,op in page.get_contents().operations:
   if op==b'q':stack.append(cm)
   elif op==b'Q':cm=stack.pop()
   elif op==b'cm':cm=then(tuple(map(float,operands)),cm)
   elif op==b'BT':tm=I;xpos=0
   elif op==b'Tm':tm=tuple(map(float,operands));xpos=0
   elif op==b'Tf':font=str(operands[0]);size=float(operands[1])
   elif op==b'Tz':hz=float(operands[0])/100
   elif op==b'Tr':mode=int(operands[0])
   elif op==b'TJ':
    assert mode==3
    for token in operands[0]:
     if isinstance(token,(int,float)):xpos-=float(token)/1000*size*hz
     else:
      for cc in(bytes(token)if isinstance(token,bytes)else token.original_bytes):
       hidden.append((maps[font][cc],worldPoint(point(then(tm,cm),(xpos,0)))));xpos+=widths[font][cc]*fontmat[font]*size*hz
   elif op==b'Do':
    name=str(operands[0]);assert name.startswith('/Glyph'),name;form=page['/Resources']['/XObject'][name].get_object();assert '/ActualText'not in form
    actual=[(op.decode(),list(map(float,a)))for a,op in ContentStream(form,pdf).operations if op!=b'f'];assert all(op in ['m','l','c','h']for op,a in actual)
    # Empty glyphs have no visible form; all nonempty glyphs appear once in source order.
    expectedVisible=[src for src in wanted if glyph(src['text'])];src=expectedVisible[len(visible)];want=glyph(src['text']);assert [a for a,b in actual]==[a for a,b in want],(name,src['text'],'operators')
    for (op,a),(_,b)in zip(actual,want):
     assert len(a)==len(b)
     for j in range(0,len(a),2):
      maxShape=max(maxShape,abs(a[j]-b[j]),abs(a[j+1]-b[j+1]));p=worldPoint(point(cm,(a[j],a[j+1])));x,y=src['anchor'];x+=b[j]*src['size']/upem;y-=b[j+1]*src['size']/upem;x,y=point(src['sourceMatrix'],(x,y));x0,y0=src['boundary'][:2];expect=point(world,(x+x0,y+y0));maxControl=max(maxControl,abs(p[0]-expect[0]),abs(p[1]-expect[1]));controls+=1
    visible.append(src['text'])
  assert ''.join(c for c,p in hidden)==''.join(c for c,p in expected)
  assert len(hidden)==len(expected);originError=max(abs(a-b)for(_,p),(_,q)in zip(hidden,expected)for a,b in zip(p,q));assert originError<1e-10,(rotation,index,originError);assert maxShape<1e-8,(rotation,index,maxShape);assert maxControl<1e-10,(rotation,index,maxControl)
  assert len(visible)==sum(bool(glyph(src['text']))for src in wanted)
  results.append({'rotation':rotation,'page':index+1,'literalUnicode':''.join(c for c,p in hidden),'hiddenGlyphs':len(hidden),'visibleGlyphForms':len(visible),'controlsCompared':controls,'maxFontToolsShapeErrorDesignUnits':maxShape,'maxVisibleWorldControlErrorMm':maxControl,'maxHiddenBaselineOriginErrorMm':originError,'formsContainNoTextOperatorsOrActualText':True,'fontBytesExact':True,'sourceBaselineAndDeltaXExact':True,'physicalPageOrigin':model['box'][:2]})
report={'passed':True,'scope':'Independent FontTools actual CFF outlines/hmtx vs every visible Glyph Form path/control point and every invisible searchable Unicode glyph origin, four page rotations, nonzero second-page origin; not pixel/backend/GUI/PDFUA acceptance','results':results,'totalHiddenGlyphs':sum(x['hiddenGlyphs']for x in results),'totalVisibleGlyphForms':sum(x['visibleGlyphForms']for x in results),'totalControls':sum(x['controlsCompared']for x in results),'noDuplicateOrMissingSourceUnicode':True,'allVisibleFormsVectorAndNoText':True};(D/'pdf-geometry-checks.json').write_text(json.dumps(report,indent=2,ensure_ascii=False));print(json.dumps(report,indent=2,ensure_ascii=False))
