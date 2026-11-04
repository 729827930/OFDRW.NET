"""Owned fixture-only raw OFD + FontTools filled-text clip reference.

No product SVG/pixels are input; no Java/system fonts/browser or external href.
Only this fixture's plain paths/text/PNG and transparent Composite model is read.
"""
from pathlib import Path
import base64,io,math,posixpath,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';xl='{http://www.w3.org/1999/xlink}'
E.register_namespace('',s[1:-1]);E.register_namespace('xlink',xl[1:-1])
def n(v):
 v=float(v);assert math.isfinite(v)and abs(v)<=1e9;return format(v,'.17g')
def matrix(value='1 0 0 1 0 0'):
 a=value.split();assert len(a)==6;return'matrix('+' '.join(n(F(v))for v in a)+')'
def pathdata(value):
 a=value.split();out=[];i=0
 while i<len(a):
  op=a[i];i+=1;assert op in['M','L','C']
  if op=='C':out.append('Z')
  else:out.extend([op,n(F(a[i])),n(F(a[i+1]))]);i+=2
 return' '.join(out)
def part(base,value):
 assert '\\'not in value and ':'not in value
 v=posixpath.normpath(posixpath.join(posixpath.dirname(base),value)if not value.startswith('/')else value[1:]);assert v!='..'and not v.startswith('../')and not v.startswith('/');return v
def deltas(value,count):
 if value is None:return[F(0)]*max(0,count-1)
 words=value.split();out=[];i=0
 while i<len(words):
  if words[i]=='g':repeat=int(words[i+1]);assert 0<repeat<=16384;out.extend([F(words[i+2])]*repeat);i+=3
  else:out.append(F(words[i]));i+=1
 assert len(out)<=count-1
 if out:out.extend([out[-1]]*(count-1-len(out)))
 else:out=[F(0)]*max(0,count-1)
 return out
def independent(source,page,target):
 fonts={};stats=dict(textClipAreas=0,clipGlyphInstances=0,nonemptyClipGlyphs=0,paintedObjects=0,sourceText='',fontToolsOutlines=True,sourceIsRawOfd=True,productSvgUsed=False)
 try:
  with zipfile.ZipFile(source)as z:
   docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');pagepath=part(docpath,doc.find(q+'Pages')[page-1].attrib['BaseLoc']);pg=E.fromstring(z.read(pagepath));physical=pg.find(q+'Area/'+q+'PhysicalBox');physical=physical if physical is not None else common.find(q+'PageArea/'+q+'PhysicalBox');box=list(map(F,physical.text.split()));units={};images={};params={}
   for kind in['PublicRes','DocumentRes']:
    for ref in common.findall(q+kind):
     path=part(docpath,ref.text);res=E.fromstring(z.read(path));rb=part(path,res.attrib.get('BaseLoc','.')+'/placeholder')
     for f in res.findall(q+'Fonts/'+q+'Font'):fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read(part(rb,f.find(q+'FontFile').text))))
     for c in res.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit'):units[c.attrib['ID']]=c
     for m in res.findall(q+'MultiMedias/'+q+'MultiMedia'):assert m.attrib['Type']=='Image'and m.attrib['Format']=='PNG';images[m.attrib['ID']]=z.read(part(rb,m.find(q+'MediaFile').text))
     for d in res.findall(q+'DrawParams/'+q+'DrawParam'):params[d.attrib['ID']]=d
   svg=E.Element(s+'svg',dict(width=n(box[2]*2),height=n(box[3]*2),viewBox='0 0 '+n(box[2]*2)+' '+n(box[3]*2),version='1.1',**{'color-interpolation':'sRGB'}));defs=E.SubElement(svg,s+'defs');E.SubElement(svg,s+'rect',dict(x='0',y='0',width=n(box[2]*2),height=n(box[3]*2),fill='white'));world=E.SubElement(svg,s+'g',dict(transform=f'matrix(2 0 0 2 {n(-box[0]*2)} {n(-box[1]*2)})'));sequence=0
   def ident():
    nonlocal sequence;sequence+=1;return'rawcontrol'+str(sequence)
   def rectangle(parent,b):
    name=ident();clip=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));E.SubElement(clip,s+'rect',dict(zip(['x','y','width','height'],map(n,b))));return E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
   def glyphs(text):
    assert not text.findall(q+'CGTransform'),'This reference fixture has no explicit clusters'
    font=fonts[text.attrib['Font']];gs=font.getGlyphSet();cmap=font.getBestCmap();size=F(text.attrib['Size']);scale=float(size)/font['head'].unitsPerEm;hs=float(F(text.attrib.get('HScale','1')));direction=int(text.attrib.get('CharDirection','0'));assert direction in[0,90,180,270];assert int(text.attrib.get('ReadDirection','0'))in[0,90,180,270];originx=originy=F(0)
    for code in text.findall(q+'TextCode'):
     value=code.text or'';originx=F(code.attrib.get('X',originx));originy=F(code.attrib.get('Y',originy));x=originx;y=originy;dx=deltas(code.attrib.get('DeltaX'),len(value));dy=deltas(code.attrib.get('DeltaY'),len(value))
     for i,ch in enumerate(value):
      if i:x+=dx[i-1];y+=dy[i-1]
      assert ord(ch)in cmap;pen=SVGPathPen(gs);gs[cmap[ord(ch)]].draw(pen);p=pen.getCommands();a=scale*hs
      gm={0:[a,0,0,-scale,x,y],90:[0,a,scale,0,x,y],180:[-a,0,0,scale,x,y],270:[0,-a,-scale,0,x,y]}[direction]
      yield p,'matrix('+' '.join(map(n,gm))+')'
   def clips(parent,root):
    if root is None:return parent
    for group in root:
     assert group.tag==q+'Clip';name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'))
     for area in group:
      assert area.tag==q+'Area'and len(area)==1
      if'DrawParam'in area.attrib:assert area.attrib['DrawParam']in params
      item=area[0];combined=matrix(area.attrib.get('CTM','1 0 0 1 0 0'))+' '+matrix(item.attrib.get('CTM','1 0 0 1 0 0'))
      if item.tag==q+'Text':
       assert item.attrib.get('Fill','true')=='true'and item.attrib.get('Stroke','false')=='false';stats['textClipAreas']+=1
       for p,gm in glyphs(item):
        stats['clipGlyphInstances']+=1
        if p:E.SubElement(cp,s+'path',dict(d=p,transform=combined+' '+gm,**{'clip-rule':'nonzero'}));stats['nonemptyClipGlyphs']+=1
      else:
       assert item.tag==q+'Path'and item.attrib.get('Fill','false')=='true'and item.attrib.get('Stroke','true')=='false';assert item.attrib.get('Rule','NonZero')in['NonZero','Even-Odd'];E.SubElement(cp,s+'path',dict(d=pathdata(item.find(q+'AbbreviatedData').text),transform=combined,**{'clip-rule':'evenodd'if item.attrib.get('Rule')=='Even-Odd'else'nonzero'}))
     parent=E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
    return parent
   def color(ob):
    c=ob.find(q+'FillColor');assert c is None or len(c)==0
    if c is None:return'black',F(int(ob.attrib.get('Alpha','255')),255)
    assert'ColorSpace'not in c.attrib;values=list(map(int,c.attrib['Value'].split()));assert len(values)==3 and all(0<=v<=255 for v in values);return'rgb('+','.join(map(str,values))+')',F(int(c.attrib.get('Alpha','255'))*int(ob.attrib.get('Alpha','255')),65025)
   def objects(parent,content,depth=0):
    assert depth<9
    for ob in content:
     tag=ob.tag[len(q):]
     if tag in['Layer','PageBlock']:objects(parent,ob,depth);continue
     assert tag in['PathObject','TextObject','ImageObject','CompositeObject'];assert ob.attrib.get('Visible','true')=='true';b=list(map(F,ob.attrib['Boundary'].split()));out=rectangle(parent,b);origin=E.SubElement(out,s+'g',dict(transform=f'matrix(1 0 0 1 {n(b[0])} {n(b[1])})'));clip=ob.find(q+'Clips');follows=clip is not None and clip.attrib.get('TransFlag','false')=='true'
     if clip is not None and not follows:origin=clips(origin,clip)
     placed=E.SubElement(origin,s+'g',dict(transform=matrix(ob.attrib.get('CTM','1 0 0 1 0 0'))))
     if follows:placed=clips(placed,clip)
     if tag=='CompositeObject':
      assert ob.attrib.get('Alpha','255')=='255';unit=units[ob.attrib['ResourceID']];objects(rectangle(placed,[0,0,F(unit.attrib['Width']),F(unit.attrib['Height'])]),unit.find(q+'Content'),depth+1);continue
     stats['paintedObjects']+=1
     if tag=='ImageObject':
      data=images[ob.attrib['ResourceID']];assert data[:8]==b'\x89PNG\r\n\x1a\n';E.SubElement(placed,s+'image',dict(x='0',y='0',width='1',height='1',preserveAspectRatio='none',opacity=n(F(int(ob.attrib.get('Alpha','255')),255)),**{xl+'href':'data:image/png;base64,'+base64.b64encode(data).decode()}));continue
     ink,alpha=color(ob)
     if tag=='TextObject':
      assert ob.attrib.get('Fill','true')=='true'and ob.attrib.get('Stroke','false')=='false';stats['sourceText']+=''.join(c.text or''for c in ob.findall(q+'TextCode'))
      for p,gm in glyphs(ob):
       if p:E.SubElement(placed,s+'path',dict(d=p,transform=gm,fill=ink,**{'fill-opacity':n(alpha)}))
     else:
      assert ob.attrib.get('Fill','false')=='true'and ob.attrib.get('Stroke','true')=='false';E.SubElement(placed,s+'path',dict(d=pathdata(ob.find(q+'AbbreviatedData').text),fill=ink,**{'fill-opacity':n(alpha)}))
   world=rectangle(world,box);templates={t.attrib['ID']:t for t in common.findall(q+'TemplatePage')}
   for ref in pg.findall(q+'Template'):
    t=templates[ref.attrib['TemplateID']];assert t.attrib['ZOrder']=='Background';tp=E.fromstring(z.read(part(docpath,t.attrib['BaseLoc'])));objects(world,tp.find(q+'Content'))
   objects(world,pg.find(q+'Content'));E.SubElement(svg,s+'metadata',dict(id='reference-font-license')).text=(Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt').read_text();target.write_bytes(E.tostring(svg,encoding='utf-8',xml_declaration=True));return stats
 finally:
  for font in fonts.values():font.close()
