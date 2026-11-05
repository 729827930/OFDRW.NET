"""Independent raw-OFD/FontTools nominal geometry for the owned pattern fixtures.
No product SVG is read. Only explicit polygon cells and tested fixture constructs
are accepted; this is not a general OFD implementation.
"""
import io,math,posixpath,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';E.register_namespace('',s[1:-1])
def pathdata(raw):
 t=raw.split();out=[];i=0
 while i<len(t):
  op=t[i];i+=1;assert op in ['M','L','C']
  if op=='C':out.append('Z');continue
  assert i+2<=len(t);out.extend([op,t[i],t[i+1]]);i+=2
 return' '.join(out)
def vertices(raw):
 t=raw.split();out=[];i=0
 while i<len(t):
  op=t[i];i+=1
  if op=='C':continue
  assert op in ['M','L'];out.append((F(t[i]),F(t[i+1])));i+=2
 assert out;return out

def independent(source,page,target):
 with zipfile.ZipFile(source)as z:
  def resolve(base,path):return posixpath.normpath(path.lstrip('/')if path.startswith('/')else posixpath.join(posixpath.dirname(base),path))
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');pages=doc.find(q+'Pages');pg=E.fromstring(z.read(resolve(docpath,pages[page-1].attrib['BaseLoc'])));area=pg.find(q+'Area/'+q+'PhysicalBox');box=list(map(float,(area if area is not None else common.find(q+'PageArea/'+q+'PhysicalBox')).text.split()));fonts={};composites={}
  for tag in ['PublicRes','DocumentRes']:
   for ptr in common.findall(q+tag):
    part=resolve(docpath,ptr.text);res=E.fromstring(z.read(part));base=posixpath.join(posixpath.dirname(part),res.attrib.get('BaseLoc','.'))
    for f in res.findall(q+'Fonts/'+q+'Font'):fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read(posixpath.normpath(posixpath.join(base,f.find(q+'FontFile').text)).lstrip('/'))))
    for c in res.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit'):composites[c.attrib['ID']]=c
  svg=E.Element(s+'svg',dict(width=str(round(box[2]*2)),height=str(round(box[3]*2)),viewBox=f'0 0 {box[2]*2} {box[3]*2}',version='1.1',**{'color-interpolation':'sRGB'}));defs=E.SubElement(svg,s+'defs');E.SubElement(svg,s+'rect',dict(width=str(box[2]*2),height=str(box[3]*2),fill='white'));world=E.SubElement(svg,s+'g',dict(transform=f'matrix(2 0 0 2 {-2*box[0]} {-2*box[1]})'));counter=0;text='';tiles=0
  def ident():
   nonlocal counter;counter+=1;return'control'+str(counter)
  def clipped(parent,b):
   name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));E.SubElement(cp,s+'rect',dict(zip(['x','y','width','height'],map(str,b))));return E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
  def color(node,default):
   if node is None:return default
   assert'Value'in node.attrib and'ColorSpace'not in node.attrib;return'rgb('+','.join(node.attrib['Value'].split())+')'
  def objects(parent,items,depth=0):
   nonlocal text,tiles
   assert depth<12
   for ob in items:
    kind=ob.tag[len(q):]
    if kind in ['Layer','PageBlock']:objects(parent,ob,depth);continue
    assert kind in ['PathObject','TextObject','CompositeObject'];b=list(map(float,ob.attrib['Boundary'].split()));out=clipped(parent,b);origin=E.SubElement(out,s+'g',dict(transform=f'translate({b[0]} {b[1]})'));clips=ob.find(q+'Clips')
    def clipgroup(parent):
     if clips is None:return parent
     for clip in clips:
      name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'))
      for area in clip:
       path=area.find(q+'Path');assert path.attrib.get('Stroke')=='false';E.SubElement(cp,s+'path',dict(d=pathdata(path.find(q+'AbbreviatedData').text),transform='matrix('+area.attrib.get('CTM','1 0 0 1 0 0')+') matrix('+path.attrib.get('CTM','1 0 0 1 0 0')+')',**{'clip-rule':'evenodd'if path.attrib.get('Rule')=='Even-Odd'else'nonzero'}))
      parent=E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
     return parent
    follows=clips is not None and clips.attrib.get('TransFlag','false')=='true'
    if not follows:origin=clipgroup(origin)
    placed=E.SubElement(origin,s+'g',dict(transform='matrix('+ob.attrib.get('CTM','1 0 0 1 0 0')+')'))
    if follows:placed=clipgroup(placed)
    if kind=='CompositeObject':
     c=composites[ob.attrib['ResourceID']];objects(clipped(placed,[0,0,float(c.attrib['Width']),float(c.attrib['Height'])]),c.find(q+'Content'),depth+1);continue
    if kind=='TextObject':
     font=fonts[ob.attrib['Font']];glyphset=font.getGlyphSet();cmap=font.getBestCmap();scale=float(ob.attrib['Size'])/font['head'].unitsPerEm
     for code in ob.findall(q+'TextCode'):
      x=float(code.attrib['X']);y=float(code.attrib['Y']);dx=list(map(float,code.attrib.get('DeltaX','').split()));dy=list(map(float,code.attrib.get('DeltaY','').split()));text+=code.text
      for i,ch in enumerate(code.text):
       if i:x+=dx[min(i-1,len(dx)-1)]if dx else 0;y+=dy[min(i-1,len(dy)-1)]if dy else 0
       pen=SVGPathPen(glyphset);glyphset[cmap[ord(ch)]].draw(pen)
       if pen.getCommands():E.SubElement(placed,s+'path',dict(d=pen.getCommands(),transform=f'matrix({scale} 0 0 {-scale} {x} {y})',fill=color(ob.find(q+'FillColor'),'black')))
     continue
    owner=ob.find(q+'AbbreviatedData').text;fill=ob.find(q+'FillColor');pattern=fill.find(q+'Pattern')if fill is not None else None;rule='evenodd'if ob.attrib.get('Rule')=='Even-Odd'else'nonzero'
    if ob.attrib.get('Fill','false')=='true':
     if pattern is None:E.SubElement(placed,s+'path',dict(d=pathdata(owner),fill=color(fill,'none'),**{'fill-opacity':str(int(ob.attrib.get('Alpha','255'))*int(fill.attrib.get('Alpha','255'))/65025),'fill-rule':rule}))
     else:
      assert pattern.attrib.get('RelativeTo','Object')=='Object'and pattern.attrib.get('ReflectMethod','Normal')=='Normal';a,bm,c,d,e,f=map(F,pattern.attrib.get('CTM','1 0 0 1 0 0').split());det=a*d-bm*c;assert det
      # Independent enclosure uses the raw owner polygon, not the product's
      # clipped Boundary rectangle or binary64 inverse arithmetic.
      points=[((d*(x-e)-c*(y-f))/det,(-bm*(x-e)+a*(y-f))/det)for x,y in vertices(owner)];xs=max(F(pattern.attrib.get('XStep',pattern.attrib['Width'])),F(pattern.attrib['Width']));ys=max(F(pattern.attrib.get('YStep',pattern.attrib['Height'])),F(pattern.attrib['Height']));ix0=math.floor(min(x for x,y in points)/xs)-2;ix1=math.ceil(max(x for x,y in points)/xs)+2;iy0=math.floor(min(y for x,y in points)/ys)-2;iy1=math.ceil(max(y for x,y in points)/ys)+2;assert(ix1-ix0+1)*(iy1-iy0+1)<100000
      cell=pattern.find(q+'CellContent/'+q+'PathObject');poly=vertices(cell.find(q+'AbbreviatedData').text);data=[]
      for iy in range(iy0,iy1+1):
       for ix in range(ix0,ix1+1):
        data.append('M '+' L '.join(str(float(x+ix*xs))+' '+str(float(y+iy*ys))for x,y in poly)+' Z');tiles+=1
      name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));E.SubElement(cp,s+'path',dict(d=pathdata(owner),**{'clip-rule':rule}));g=E.SubElement(placed,s+'g',{'clip-path':'url(#'+name+')'});E.SubElement(g,s+'path',dict(d=' '.join(data),transform='matrix('+pattern.attrib.get('CTM','1 0 0 1 0 0')+')',fill=color(cell.find(q+'FillColor'),None),**{'fill-rule':'evenodd'if cell.attrib.get('Rule')=='Even-Odd'else'nonzero','fill-opacity':str(int(ob.attrib.get('Alpha','255'))*int(fill.attrib.get('Alpha','255'))/65025),'stroke':'none'}))
    if ob.attrib.get('Stroke','true')=='true':
     stroke=ob.find(q+'StrokeColor');E.SubElement(placed,s+'path',dict(d=pathdata(owner),fill='none',stroke=color(stroke,'black'),**{'stroke-width':ob.attrib.get('LineWidth','0.353'),'stroke-opacity':str(int(ob.attrib.get('Alpha','255'))*int(stroke.attrib.get('Alpha','255')if stroke is not None else'255')/65025),'stroke-linejoin':'miter','stroke-miterlimit':'3.528','stroke-linecap':'butt'}))
  try:
   world=clipped(world,box);templates={v.attrib['ID']:v for v in common.findall(q+'TemplatePage')}
   for ptr in pg.findall(q+'Template'):
    template=templates[ptr.attrib['TemplateID']];assert template.attrib['ZOrder']=='Background';tp=E.fromstring(z.read(resolve(docpath,template.attrib['BaseLoc'])));objects(world,tp.find(q+'Content'))
   objects(world,pg.find(q+'Content'));target.write_bytes(E.tostring(svg,encoding='utf-8',xml_declaration=True));return dict(sourceUnicode=text,expandedNominalCells=tiles,productSVGRead=False)
  finally:
   for font in fonts.values():font.close()
