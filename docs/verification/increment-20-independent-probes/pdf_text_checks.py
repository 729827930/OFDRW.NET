# Original independent parser of OFD coordinates and PDF hidden logical streams. Repository MIT.
from pathlib import Path
import re,json,zipfile,posixpath,xml.etree.ElementTree as E
from pypdf import PdfReader
from pypdf.generic import ContentStream
D=Path(__file__).resolve().parent;R=D.parents[2];W=R/'artifacts/local-increment-20/composition-complete';Q='{http://www.ofdspec.org/2016}'
def locate(base,x):return posixpath.normpath(x.lstrip('/')if x.startswith('/')else posixpath.join(base,x))
def mul(m,c):
 a,b,d,e,x,y=m;aa,bb,dd,ee,xx,yy=c;return[a*aa+b*dd,a*bb+b*ee,d*aa+e*dd,d*bb+e*ee,x*aa+y*dd+xx,x*bb+y*ee+yy]
def target(path):
 with zipfile.ZipFile(path)as z:
  root=E.fromstring(z.read('OFD.xml'));dp=root.find(Q+'DocBody/'+Q+'DocRoot').text;doc=E.fromstring(z.read(dp));default=doc.find(Q+'CommonData/'+Q+'PageArea/'+Q+'PhysicalBox');out=[]
  for ref in doc.find(Q+'Pages'):
   p=E.fromstring(z.read(locate(posixpath.dirname(dp),ref.get('BaseLoc'))));box=p.find(Q+'Area/'+Q+'PhysicalBox');box=list(map(float,(default if box is None else box).text.split()));text=[];origins=[]
   assert p.find(Q+'Template')is None,'oracle target requires materialized composition'
   for obj in p.findall('.//'+Q+'TextObject'):
    bx,by,_,_=map(float,obj.get('Boundary').split());a,b,c,d,e,f=map(float,obj.get('CTM','1 0 0 1 0 0').split());x=y=0;first=True
    for code in obj.findall(Q+'TextCode'):
     if code.get('X')is not None:x=float(code.get('X'))
     if code.get('Y')is not None:y=float(code.get('Y'))
     value=''.join(code.itertext());text.append(value)
     if first and value:origins.append([bx+a*x+c*y+e,by+b*x+d*y+f]);first=False
   out.append(dict(text=''.join(text),origins=origins,box=box))
  return out
records=[]
for name in ['rotate-90','rotate-180','rotate-270','above','behind','composed','body-edited','clipped']:
 wanted=target(W/(name+'.ofd'));r=PdfReader(W/(name+'.pdf'),strict=True);pages=[]
 for page,want in zip(r.pages,wanted):
  maps={}
  for fname,f in page['/Resources'].get('/Font',{}).items():
   mapping={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',f.get_object()['/ToUnicode'].get_object().get_data(),re.S):
    for a,b in re.findall(rb'<([0-9a-fA-F]+)>\s*<([0-9a-fA-F]+)>',block):mapping[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
   maps[str(fname)]=mapping
  cm=[1,0,0,1,0,0];stack=[];out=[];origins=[];mode=0;font=None;first=False;logical=False;glyphs=0
  for v,op in page.get_contents().operations:
   if op==b'q':stack.append(cm[:])
   elif op==b'Q':cm=stack.pop()
   elif op==b'cm':cm=mul(list(map(float,v)),cm)
   elif op==b'BT':first=True
   elif op==b'Tm':tm=list(map(float,v))
   elif op==b'Tf':font=str(v[0])
   elif op==b'Tr':mode=int(v[0])
   elif op in[b'TJ',b'Tj']:
    assert mode==3;logical=True
    for token in(v[0]if op==b'TJ'else[v[0]]):
     if isinstance(token,(int,float)):continue
     raw=bytes(token)if isinstance(token,bytes)else token.original_bytes;out.append(''.join(maps[font][b]for b in raw));glyphs+=len(raw)
    if first:
     px=tm[4]*cm[0]+tm[5]*cm[2]+cm[4];py=tm[4]*cm[1]+tm[5]*cm[3]+cm[5];x,y,w,h=want['box'];origins.append([x+px*25.4/72,y+h-py*25.4/72]);first=False
   elif op==b'Do':assert not logical,'visible objects interleaved into logical queue'
  visited=set()
  def forms(resources):
   for v in resources.get('/XObject',{}).values():
    if hasattr(v,'idnum'):
     if v.idnum in visited:continue
     visited.add(v.idnum)
    o=v.get_object()
    if o.get('/Subtype')=='/Form':
     assert not any(op in[b'BT',b'ET',b'Tj',b'TJ']for _,op in ContentStream(o,r).operations),'visible Form contains duplicate logical text'
     assert b'/ActualText'not in o.get_data()
     if '/Resources'in o:forms(o['/Resources'])
  forms(page['/Resources']);actual=''.join(out);assert actual==want['text'],(name,actual,want['text']);assert len(origins)==len(want['origins']),(name,origins,want['origins']);error=max((abs(a-b)for p,q in zip(origins,want['origins'])for a,b in zip(p,q)),default=0);assert error<1e-10,(name,error)
  pages.append(dict(exactLogicalTextIncludingSpaces=actual,hiddenGlyphCodes=glyphs,firstObjectOrigins=origins,maxOriginErrorMm=error,visibleFormsContainNoText=True))
 records.append(dict(case=name,pages=pages))
report={'passed':True,'noWhitespaceNormalization':True,'eachHiddenGlyphDecodedViaActualToUnicode':True,'noDuplicateVisibleFormText':True,'sourceXmlObjectOrderAndWorldOrigins':True,'notGuiSelectionOrPdfUaAcceptance':True,'cases':records};(D/'pdf-text-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':True,'cases':len(records),'pages':sum(len(x['pages'])for x in records),'hiddenCodes':sum(p['hiddenGlyphCodes']for x in records for p in x['pages']),'maxOriginError':max(p['maxOriginErrorMm']for x in records for p in x['pages'])}))
