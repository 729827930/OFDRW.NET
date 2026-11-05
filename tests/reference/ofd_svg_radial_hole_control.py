"""Test-only raw OFD/FontTools radial-inner-hole fixture reader.

Not product code or a general OFD reader. Unknown fixture constructs refuse.
"""
import io,math,posixpath,zipfile,xml.etree.ElementTree as E
from fractions import Fraction
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}'
E.register_namespace('',s[1:-1])

def pathdata(raw):
 # Deliberately a fixture reader, not a second general OFD path implementation.
 tokens=raw.split();out=[];i=0;opened=False
 while i<len(tokens):
  op=tokens[i];i+=1;assert op in ['M','L','C'],('Unsupported control path',op)
  if op=='C':assert opened;out.append('Z');opened=False;continue
  assert op=='M'or opened;assert i+2<=len(tokens);xy=tokens[i:i+2];assert all(math.isfinite(float(v))and abs(float(v))<=1e9 for v in xy);out.extend([op,*xy]);i+=2;opened=True
 return ' '.join(out)

def independent(source,page,target):
 """Fixture-specific reader; rejects other constructs rather than approximating."""
 with zipfile.ZipFile(source)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));base=posixpath.dirname(docpath);common=doc.find(q+'CommonData');nom=list(map(float,common.find(q+'PageArea/'+q+'PhysicalBox').text.split()));pages=doc.find(q+'Pages');pg=E.fromstring(z.read(posixpath.join(base,pages[page-1].attrib['BaseLoc']).lstrip('/')));area=pg.find(q+'Area/'+q+'PhysicalBox');box=list(map(float,area.text.split()))if area is not None else nom
  fonts={};composites={};parameters={}
  for kind in ['PublicRes','DocumentRes']:
   for ref in common.findall(q+kind):
    part=posixpath.normpath(posixpath.join(base,ref.text));res=E.fromstring(z.read(part.lstrip('/')));rb=posixpath.normpath(posixpath.join(posixpath.dirname(part),res.attrib.get('BaseLoc','')))
    for f in res.findall(q+'Fonts/'+q+'Font'):fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read(posixpath.join(rb,f.find(q+'FontFile').text).lstrip('/'))))
    for c in res.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit'):composites[c.attrib['ID']]=c
    for param in res.findall(q+'DrawParams/'+q+'DrawParam'):parameters[param.attrib['ID']]=param
  svg=E.Element(s+'svg',dict(width=str(round(box[2]*2)),height=str(round(box[3]*2)),viewBox=f'0 0 {box[2]*2} {box[3]*2}',version='1.1',**{'color-interpolation':'sRGB'}));defs=E.SubElement(svg,s+'defs');E.SubElement(svg,s+'rect',dict(width='100%',height='100%',fill='white'));world=E.SubElement(svg,s+'g',dict(transform=f'matrix(2 0 0 2 {-2*box[0]} {-2*box[1]})'));count=0;text=''
  def ident():
   nonlocal count;count+=1;return 'control'+str(count)
  def rectclip(parent,b):
   name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));E.SubElement(cp,s+'rect',dict(zip(['x','y','width','height'],map(str,b))));return E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
  def color(c,default):
   if c is None:return default
   assert c.find(q+'AxialShd')is None and c.find(q+'RadialShd')is None and 'ColorSpace'not in c.attrib
   return 'rgb('+','.join(c.attrib['Value'].split())+')'
  def objects(parent,content,depth=0):
   nonlocal text
   assert depth<12
   for ob in content:
    tag=ob.tag[len(q):]
    if tag in ['Layer','PageBlock']:objects(parent,ob,depth);continue
    assert tag in ['PathObject','CompositeObject','TextObject'],tag
    if 'DrawParam'in ob.attrib:
     param=parameters[ob.attrib['DrawParam']];assert 'Relative'not in param.attrib
     ob=E.fromstring(E.tostring(ob))
     for k,v in param.attrib.items():
      if k!='ID'and k not in ob.attrib:ob.set(k,v)
     for child in param:
      if ob.find(child.tag)is None:ob.append(E.fromstring(E.tostring(child)))
    b=list(map(float,ob.attrib['Boundary'].split()));out=rectclip(parent,b);origin=E.SubElement(out,s+'g',dict(transform=f'translate({b[0]} {b[1]})'))
    clips=ob.find(q+'Clips')
    def clipgroup(container):
     if clips is None:return container
     for clip in clips:
      name=ident();mask=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'))
      for area in clip:
       path=area.find(q+'Path');assert path.attrib.get('Stroke')=='false'and path.attrib.get('Fill')=='true';E.SubElement(mask,s+'path',dict(d=pathdata(path.find(q+'AbbreviatedData').text),transform='matrix('+area.attrib.get('CTM','1 0 0 1 0 0')+') matrix('+path.attrib.get('CTM','1 0 0 1 0 0')+')',**{'clip-rule':'nonzero'}))
      container=E.SubElement(container,s+'g',{'clip-path':'url(#'+name+')'})
     return container
    follows=clips is not None and clips.attrib.get('TransFlag','false')=='true'
    if clips is not None and not follows:origin=clipgroup(origin)
    placed=E.SubElement(origin,s+'g',dict(transform='matrix('+ob.attrib.get('CTM','1 0 0 1 0 0')+')'))
    if follows:placed=clipgroup(placed)
    if tag=='CompositeObject':
     comp=composites[ob.attrib['ResourceID']];objects(rectclip(placed,[0,0,float(comp.attrib['Width']),float(comp.attrib['Height'])]),comp.find(q+'Content'),depth+1);continue
    if tag=='TextObject':
     f=fonts[ob.attrib['Font']];gs=f.getGlyphSet();cmap=f.getBestCmap();scale=float(ob.attrib['Size'])/f['head'].unitsPerEm
     for code in ob.findall(q+'TextCode'):
      x=float(code.attrib['X']);y=float(code.attrib['Y']);dx=list(map(float,code.attrib.get('DeltaX','').split()));dy=list(map(float,code.attrib.get('DeltaY','').split()));text+=code.text
      for i,ch in enumerate(code.text):
       if i:x+=dx[min(i-1,len(dx)-1)]if dx else 0;y+=dy[min(i-1,len(dy)-1)]if dy else 0
       pen=SVGPathPen(gs);gs[cmap[ord(ch)]].draw(pen);data=pen.getCommands()
       if data:E.SubElement(placed,s+'path',dict(d=data,transform=f'matrix({scale} 0 0 {-scale} {x} {y})',fill=color(ob.find(q+'FillColor'),'black')))
     continue
    fill=ob.find(q+'FillColor');axis=fill.find(q+'AxialShd')if fill is not None else None;radial=fill.find(q+'RadialShd')if fill is not None else None;assert axis is None or radial is None;paint=color(fill,'none')if axis is None and radial is None else None
    shading=axis if axis is not None else radial
    if shading is not None:
     assert shading.attrib.get('MapType','Direct')=='Direct';extent=int(shading.attrib.get('Extend','0'));assert extent in [0,1,2,3];name=ident();start=shading.attrib['StartPoint'].split();end=shading.attrib['EndPoint'].split()
     if axis is not None:grad=E.SubElement(defs,s+'linearGradient',dict(id=name,gradientUnits='userSpaceOnUse',spreadMethod='pad',x1=start[0],y1=start[1],x2=end[0],y2=end[1],**{'color-interpolation':'sRGB'}))
     else:
      assert start==end and Fraction(radial.attrib.get('Eccentricity','0'))==0 and Fraction(radial.attrib.get('Angle','0'))==0
      inner=Fraction(radial.attrib.get('StartRadius','0'));outer=Fraction(radial.attrib['EndRadius']);assert 0<=inner<outer
      grad=E.SubElement(defs,s+'radialGradient',dict(id=name,gradientUnits='userSpaceOnUse',spreadMethod='pad',cx=start[0],cy=start[1],fx=start[0],fy=start[1],r=radial.attrib['EndRadius'],**{'color-interpolation':'sRGB'}))
     for seg in shading:
      c=seg.find(q+'Color');assert c.attrib.get('Alpha','255')=='255';offset=seg.attrib['Position']if axis is not None else str(float((inner+(outer-inner)*Fraction(seg.attrib['Position']))/outer));E.SubElement(grad,s+'stop',dict(offset=offset,**{'stop-color':color(c,None),'stop-opacity':'1'}))
     paint='url(#'+name+')'
    attrs=dict(d=pathdata(ob.find(q+'AbbreviatedData').text),fill=paint if ob.attrib.get('Fill','false')=='true'else'none',**{'fill-opacity':str(int(ob.attrib.get('Alpha','255'))*int(fill.attrib.get('Alpha','255')if fill is not None else'0')/65025),'fill-rule':'nonzero','stroke':'none'})
    if ob.attrib.get('Stroke','true')=='true':
     c=ob.find(q+'StrokeColor');attrs.update(stroke=color(c,'black'),**{'stroke-width':ob.attrib.get('LineWidth','0.353'),'stroke-opacity':str(int(ob.attrib.get('Alpha','255'))*int(c.attrib.get('Alpha','255')if c is not None else'255')/65025),'stroke-linejoin':'miter','stroke-miterlimit':'3.528','stroke-linecap':'butt'})
    if radial is not None and(not extent&2 or inner>0 and not extent&1)and attrs['fill']!='none':
     # This new reference reads raw OFD, not product SVG. SVG1.1 userSpaceOnUse
     # circle bounds the fill at the exact declared outer radius; stroke remains full.
     name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'))
     if inner>0 and not extent&1:
      # Independently use a fixed far enclosure; never read the product hull/SVG.
      assert all(abs(float(v))<500 for v in ob.find(q+'AbbreviatedData').text.split()if v not in ['M','L','C'])
      def circle(radius):
       radius=str(float(radius));minus=str(-float(radius));return f'M {radius} 0 A {radius} {radius} 0 1 0 {minus} 0 A {radius} {radius} 0 1 0 {radius} 0 Z'
      if not extent&2:d=circle(outer)
      else:
       cx,cy=map(Fraction,start);corners=[(-1000-cx,-1000-cy),(1000-cx,-1000-cy),(1000-cx,1000-cy),(-1000-cx,1000-cy)];d='M '+' L '.join(str(float(x))+' '+str(float(y))for x,y in corners)+' Z'
      E.SubElement(cp,s+'path',dict(d=d+' '+circle(inner),transform=f'translate({start[0]} {start[1]})',**{'clip-rule':'evenodd'}))
     else:E.SubElement(cp,s+'circle',dict(cx=start[0],cy=start[1],r=radial.attrib['EndRadius']))
     E.SubElement(E.SubElement(placed,s+'g',{'clip-path':'url(#'+name+')'}),s+'path',dict(attrs,stroke='none'))
     if attrs['stroke']!='none':E.SubElement(placed,s+'path',dict(attrs,fill='none'))
    elif axis is not None and extent!=3 and attrs['fill']!='none':
     # A fixture-only large enclosure, independent of the product control hull.
     # All fixture path coordinates lie strictly inside+-500; these finite
     # bounds cannot crop ink except at the declared extension planes.
     assert all(abs(float(v))<500 for v in ob.find(q+'AbbreviatedData').text.split()if v not in ['M','L','C'])
     start=list(map(Fraction,axis.attrib['StartPoint'].split()));end=list(map(Fraction,axis.attrib['EndPoint'].split()));lo=[Fraction(-1000),Fraction(-1000)];hi=[Fraction(1000),Fraction(1000)];dimension=0 if start[1]==end[1]else 1;assert start[1-dimension]==end[1-dimension]
     if end[dimension]>start[dimension]:
      if not extent&1:lo[dimension]=start[dimension]
      if not extent&2:hi[dimension]=end[dimension]
     else:
      if not extent&1:hi[dimension]=start[dimension]
      if not extent&2:lo[dimension]=end[dimension]
     name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));corners=[(lo[0],lo[1]),(hi[0],lo[1]),(hi[0],hi[1]),(lo[0],hi[1])];E.SubElement(cp,s+'path',dict(d='M '+' L '.join(str(float(x))+' '+str(float(y))for x,y in corners)+' Z'))
     fillattrs=dict(attrs,stroke='none');E.SubElement(E.SubElement(placed,s+'g',{'clip-path':'url(#'+name+')'}),s+'path',fillattrs)
     if attrs['stroke']!='none':E.SubElement(placed,s+'path',dict(attrs,fill='none'))
    else:E.SubElement(placed,s+'path',attrs)
  try:
   world=rectclip(world,box);templates={x.attrib['ID']:x for x in common.findall(q+'TemplatePage')}
   for ref in pg.findall(q+'Template'):
    t=templates[ref.attrib['TemplateID']];assert t.attrib['ZOrder']=='Background';tp=E.fromstring(z.read(posixpath.join(base,t.attrib['BaseLoc']).lstrip('/')));objects(world,tp.find(q+'Content'))
   objects(world,pg.find(q+'Content'));target.write_bytes(E.tostring(svg,encoding='utf-8',xml_declaration=True));return text
  finally:
   for font in fonts.values():font.close()
