#!/usr/bin/env python3
"""Owned padded axial fixture: independent raw OFD/FontTools -> SVG controls.

Uses the already allowed, static SVG-only librsvg renderer. No browser, HTML,
network, SDK, product scene traversal, or tolerance adjustment is used here.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,math,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();root=Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';E.register_namespace('',s[1:-1]);env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,strictIndependentSvgPairsPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],inheritedVisualFailuresUnchanged=True,WindowsTested=False,macOSTested=False,GUI=False,browserCalls=0)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exitCode=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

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
  fonts={};composites={}
  for kind in ['PublicRes','DocumentRes']:
   for ref in common.findall(q+kind):
    part=posixpath.normpath(posixpath.join(base,ref.text));res=E.fromstring(z.read(part.lstrip('/')));rb=posixpath.normpath(posixpath.join(posixpath.dirname(part),res.attrib.get('BaseLoc','')))
    for f in res.findall(q+'Fonts/'+q+'Font'):fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read(posixpath.join(rb,f.find(q+'FontFile').text).lstrip('/'))))
    for c in res.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit'):composites[c.attrib['ID']]=c
  svg=E.Element(s+'svg',dict(width=str(round(box[2]*2)),height=str(round(box[3]*2)),viewBox=f'0 0 {box[2]*2} {box[3]*2}',version='1.1',**{'color-interpolation':'sRGB'}));defs=E.SubElement(svg,s+'defs');E.SubElement(svg,s+'rect',dict(width='100%',height='100%',fill='white'));world=E.SubElement(svg,s+'g',dict(transform=f'matrix(2 0 0 2 {-2*box[0]} {-2*box[1]})'));count=0;text=''
  def ident():
   nonlocal count;count+=1;return 'control'+str(count)
  def rectclip(parent,b):
   name=ident();cp=E.SubElement(defs,s+'clipPath',dict(id=name,clipPathUnits='userSpaceOnUse'));E.SubElement(cp,s+'rect',dict(zip(['x','y','width','height'],map(str,b))));return E.SubElement(parent,s+'g',{'clip-path':'url(#'+name+')'})
  def color(c,default):
   if c is None:return default
   assert c.find(q+'AxialShd')is None and 'ColorSpace'not in c.attrib
   return 'rgb('+','.join(c.attrib['Value'].split())+')'
  def objects(parent,content,depth=0):
   nonlocal text
   assert depth<12
   for ob in content:
    tag=ob.tag[len(q):]
    if tag in ['Layer','PageBlock']:objects(parent,ob,depth);continue
    assert tag in ['PathObject','CompositeObject','TextObject'],tag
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
    fill=ob.find(q+'FillColor');axis=fill.find(q+'AxialShd')if fill is not None else None;paint=color(fill,'none')if axis is None else None
    if axis is not None:
     assert axis.attrib['MapType']=='Direct'and axis.attrib['Extend']=='3';name=ident();start=axis.attrib['StartPoint'].split();end=axis.attrib['EndPoint'].split();grad=E.SubElement(defs,s+'linearGradient',dict(id=name,gradientUnits='userSpaceOnUse',spreadMethod='pad',x1=start[0],y1=start[1],x2=end[0],y2=end[1],**{'color-interpolation':'sRGB'}))
     for seg in axis:
      c=seg.find(q+'Color');assert c.attrib.get('Alpha','255')=='255';E.SubElement(grad,s+'stop',dict(offset=seg.attrib['Position'],**{'stop-color':color(c,None),'stop-opacity':'1'}))
     paint='url(#'+name+')'
    attrs=dict(d=pathdata(ob.find(q+'AbbreviatedData').text),fill=paint if ob.attrib.get('Fill','false')=='true'else'none',**{'fill-opacity':str(int(ob.attrib.get('Alpha','255'))*int(fill.attrib.get('Alpha','255')if fill is not None else'0')/65025),'fill-rule':'nonzero','stroke':'none'})
    if ob.attrib.get('Stroke','true')=='true':
     c=ob.find(q+'StrokeColor');attrs.update(stroke=color(c,'black'),**{'stroke-width':ob.attrib.get('LineWidth','0.353'),'stroke-opacity':str(int(ob.attrib.get('Alpha','255'))*int(c.attrib.get('Alpha','255')if c is not None else'255')/65025),'stroke-linejoin':'miter','stroke-miterlimit':'3.528','stroke-linecap':'butt'})
    E.SubElement(placed,s+'path',attrs)
  try:
   world=rectclip(world,box);templates={x.attrib['ID']:x for x in common.findall(q+'TemplatePage')}
   for ref in pg.findall(q+'Template'):
    t=templates[ref.attrib['TemplateID']];assert t.attrib['ZOrder']=='Background';tp=E.fromstring(z.read(posixpath.join(base,t.attrib['BaseLoc']).lstrip('/')));objects(world,tp.find(q+'Content'))
   objects(world,pg.find(q+'Content'));target.write_bytes(E.tostring(svg,encoding='utf-8',xml_declaration=True));return text
  finally:
   for font in fonts.values():font.close()

def pair(actual,control,label):
 ap=w/(label+'-actual.png');cp=w/(label+'-control.png');render(actual,ap);render(control,cp)
 with Image.open(ap)as x,Image.open(cp)as y:
  assert x.size==y.size;aa=x.convert('RGBA').tobytes();bb=y.convert('RGBA').tobytes();d=[abs(a-b)for a,b in zip(aa,bb)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0,passed=aa==bb);r['pairs'].append(row)
 return row
try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 source=a.source.resolve();r['sourceSha256']=hashlib.sha256(source.read_bytes()).hexdigest();run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf',strict=True);assert len(pdf.pages)==2
 for page in [1,2]:
  run(['export-svg',source,page,2,w/f'page-{page}.svg']);run(['render',source,page,200,160,w/f'native-{page}.png']);text=independent(source,page,w/f'control-{page}.svg');actual=E.parse(w/f'page-{page}.svg').getroot();assert''.join(x.attrib.get('data-ofd-source-text','')for x in actual.iter())==text;assert''.join(pdf.pages[page-1].extract_text().split())==''.join(text.split());pair(w/f'page-{page}.svg',w/f'control-{page}.svg',f'source-{page}')
 # Constant terminal colors outside the axis remain real padded ink, not transparent.
 with Image.open(w/'source-1-actual.png')as im:
  assert im.convert('RGB').getpixel((15,20))==(220,40,80);assert im.convert('RGB').getpixel((185,20))==(40,60,220)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])));run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);m=PdfReader(w/'merged.pdf',strict=True);assert len(m.pages)==5
 run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg']);text=independent(w/'merged.ofd',5,w/'merged-control.svg');assert''.join(m.pages[4].extract_text().split())==''.join(text.split());pair(w/'merged.svg',w/'merged-control.svg','merged-rotated')
 # Unsupported extensions must still fail atomically, including at the CLI path.
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'unsupported.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for n in z.namelist():
   raw=z.read(n)
   if n.endswith('.xml'):
    x=E.fromstring(raw)
    for axis in x.iter(q+'AxialShd'):axis.set('Extend','0')
    raw=E.tostring(x,encoding='utf-8')
   out.writestr(n,raw)
 run(['export-svg',w/'unsupported.ofd',1,2,w/'refused.svg'],1);assert not(w/'refused.svg').exists()
 r['functionalPassed']=True;r['strictIndependentSvgPairsPassed']=all(x['passed']for x in r['pairs'])
finally:
 (w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2));sys.exit(0 if r['functionalPassed']and r['strictIndependentSvgPairsPassed']else 1)
