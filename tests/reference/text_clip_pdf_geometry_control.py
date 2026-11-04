"""Causal control: replace top-level PDF soft-clip uses with raw-OFD/FontTools geometry.

Only the owned clipped-text175 role is supported. Visible Type3 programs, color,
page transform and source PDF ordering are preserved. Not a PDF repair product.
"""
from pathlib import Path
from fractions import Fraction as F
from decimal import Decimal,localcontext
import hashlib,io,re,zipfile,xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import RecordingPen
from pypdf import PdfReader,PdfWriter
from pypdf.generic import DecodedStreamObject,NameObject
from ofd_svg_text_clip_control import part,deltas,q
def number(v):
 with localcontext()as c:c.prec=60;out=format(Decimal(v.numerator)/Decimal(v.denominator),'f')
 return out.rstrip('0').rstrip('.')if'.'in out else out
def m(value='1 0 0 1 0 0'):return list(map(F,value.split()))
def point(p,mat):
 x,y=p;a,b,c,d,e,f=mat;return a*x+c*y+e,b*x+d*y+f
def control(source,role_pdf,target):
 fonts={};sha=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest();before=sha(role_pdf);report=dict(sourceSha256=sha(source),originalPdfSha256=before,frames=[],scope='Ownedclipped-textrole only, replace alltop-levelClipgsuses withindependentrawglyph/Pathgeometry; retainvisibleType3programsandallotherpageinstructions. No product/ref/input overwrite.')
 try:
  with zipfile.ZipFile(source)as z:
   docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData')
   for tag in['PublicRes','DocumentRes']:
    for ref in common.findall(q+tag):
     path=part(docpath,ref.text);res=E.fromstring(z.read(path));rb=part(path,res.attrib.get('BaseLoc','.')+'/placeholder')
     for f in res.findall(q+'Fonts/'+q+'Font'):fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read(part(rb,f.find(q+'FontFile').text))))
   streams=[]
   for pgref in doc.find(q+'Pages'):
    page=E.fromstring(z.read(part(docpath,pgref.attrib['BaseLoc'])));texts=[x for x in page.iter(q+'TextObject')if x.find(q+'Clips')is not None];assert len(texts)==1;owner=texts[0];b=list(map(F,owner.attrib['Boundary'].split()));clips=owner.find(q+'Clips');follow=clips.attrib.get('TransFlag','false')=='true';body=[];pieces=0
    for group in clips:
     current=[]
     for area in group:
      assert len(area)==1;shape=area[0]
      def world(p):
       p=point(p,m(shape.attrib.get('CTM','1 0 0 1 0 0')));p=point(p,m(area.attrib.get('CTM','1 0 0 1 0 0')))
       if follow:p=point(p,m(owner.attrib.get('CTM','1 0 0 1 0 0')))
       return p[0]+b[0],p[1]+b[1]
      def emit(op,pts):current.append(' '.join(number(v)for p in pts for v in world(p))+(' 'if pts else'')+op)
      if shape.tag==q+'Path':
       assert shape.attrib.get('Stroke','true')=='false'and shape.attrib.get('Fill','false')=='true'and shape.attrib.get('Rule','NonZero')=='NonZero';tokens=shape.find(q+'AbbreviatedData').text.split();i=0
       while i<len(tokens):
        op=tokens[i];i+=1;assert op in['M','L','C']
        if op=='C':emit('h',[])
        else:emit('m'if op=='M'else'l',[(F(tokens[i]),F(tokens[i+1]))]);i+=2
      else:
       assert shape.tag==q+'Text'and shape.attrib.get('Stroke','false')=='false'and shape.attrib.get('Fill','true')=='true'and not shape.findall(q+'CGTransform')
       f=fonts[shape.attrib['Font']];assert'CFF 'in f;gs=f.getGlyphSet();cmap=f.getBestCmap();scale=F(shape.attrib['Size'])/f['head'].unitsPerEm;hs=F(shape.attrib.get('HScale','1'));assert shape.attrib.get('CharDirection','0')=='0'
       ox=oy=F(0)
       for code in shape.findall(q+'TextCode'):
        text=code.text or'';ox=F(code.attrib.get('X',ox));oy=F(code.attrib.get('Y',oy));x=ox;y=oy;dx=deltas(code.attrib.get('DeltaX'),len(text));dy=deltas(code.attrib.get('DeltaY'),len(text))
        for i,ch in enumerate(text):
         if i:x+=dx[i-1];y+=dy[i-1]
         pen=RecordingPen();gs[cmap[ord(ch)]].draw(pen)
         if pen.value:pieces+=1
         for op,coords in pen.value:
          assert op in['moveTo','lineTo','curveTo','closePath'];points=[(F(str(p[0]))*scale*hs+x,-F(str(p[1]))*scale+y)for p in coords];emit({'moveTo':'m','lineTo':'l','curveTo':'c','closePath':'h'}[op],points)
     assert current;body.extend(['n',*current,'W n'])
    stream=('\n'.join(body)+'\n').encode('ascii');streams.append(stream);report['frames'].append(dict(ownerId=owner.attrib['ID'],nonemptyClipGlyphs=pieces,geometricClipOperations=len(list(clips)),clipBytes=len(stream),clipSha256=hashlib.sha256(stream).hexdigest()))
  reader=PdfReader(role_pdf,strict=True);writer=PdfWriter(clone_from=reader);assert len(writer.pages)==len(streams)==2
  for i,page in enumerate(writer.pages):
   resources=page['/Resources'].get_object();states=resources['/ExtGState'].get_object();names={str(n)for n,v in states.items()if str(n).startswith('/Clip')and'/SMask'in v.get_object()};assert names
   raw=page.get_contents().get_data();pattern=rb'/(?:'+b'|'.join(re.escape(v[1:].encode('ascii'))for v in names)+rb')\s+gs\b';new,count=re.subn(pattern,lambda _:streams[i],raw);assert count>=1;obj=DecodedStreamObject();obj.set_data(new);page[NameObject('/Contents')]=writer._add_object(obj);report['frames'][i].update(replacedSoftClipUses=count,originalContentSha256=hashlib.sha256(raw).hexdigest(),controlledContentSha256=hashlib.sha256(new).hexdigest())
  assert not Path(target).exists()
  with open(target,'xb')as out:writer.write(out)
  assert sha(role_pdf)==before;report['controlPdfSha256']=sha(target);return report
 finally:
  for font in fonts.values():font.close()
