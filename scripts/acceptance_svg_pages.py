#!/usr/bin/env python3
"""Real static SVG export: independent FontTools/RSVG controls, not full SVG parity."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,base64,copy,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();a.published=a.published.resolve();a.test_assets=a.test_assets.resolve();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';xl='{http://www.w3.org/1999/xlink}';E.register_namespace('',s[1:-1]);E.register_namespace('xlink',xl[1:-1]);checks=[];r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,checks=checks,WindowsTested=False,macOSTested=False,GUIClickTested=False,selectableSVGTextSupported=False,originalVisualThresholdsUnchanged=True)
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);checks.append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v

def rewrite(target,change):
 with zipfile.ZipFile(a.test_assets/'svg-page.ofd')as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):x=E.fromstring(raw);change(name,x);raw=E.tostring(x,encoding='utf-8')
   out.writestr(name,raw)
 return target

def parsed(path):
 raw=path.read_bytes();assert b'<!'not in raw and b'<?xml-stylesheet'not in raw;v=E.fromstring(raw);assert v.tag==s+'svg';assert not list(v.iter(s+'text'));return v

def rgba(path):
 with Image.open(path)as im:return im.size,im.convert('RGBA').tobytes()

def render_pair(product,control,label):
 ps=w/(label+'-actual.png');cs=w/(label+'-control.png');render(product,ps);render(control,cs);aa,bb=rgba(ps),rgba(cs);assert aa[0]==bb[0];diff=[abs(x-y)for x,y in zip(aa[1],bb[1])];record=dict(canvas=aa[0],pixels=aa[0][0]*aa[0][1],maxChannelError=max(diff),differentChannels=sum(x!=0 for x in diff),tolerance=0);r[label]=record;assert record['differentChannels']==0,record

def output_control(file,pg,z,include_images=True):
 svg=E.Element(s+'svg',dict(width='200',height='120',viewBox='0 0 200 120'));E.SubElement(svg,s+'rect',dict(x='0',y='0',width='200',height='120',fill='white'));g=E.SubElement(svg,s+'g',dict(transform='scale(2)'))
 fonts={}
 for name in z.namelist():
  if name.endswith('.xml'):
   for f in E.fromstring(z.read(name)).iter(q+'Font'):
    loc=f.find(q+'FontFile')
    if loc is not None:fonts[f.attrib['ID']]=TTFont(io.BytesIO(z.read('Doc_0/Res/'+loc.text)))
 try:
  for obj in pg.findall(q+'Content/'+q+'Layer/*'):
   b=list(map(float,obj.attrib['Boundary'].split()));group=E.SubElement(g,s+'g',dict(transform=f'translate({b[0]} {b[1]})'))
   if obj.tag==q+'PathObject':
    assert obj.attrib.get('Stroke')=='false'and obj.attrib.get('Fill')=='true';color=','.join(obj.find(q+'FillColor').attrib['Value'].split());d=obj.find(q+'AbbreviatedData').text.replace(' C',' Z');E.SubElement(group,s+'path',dict(d=d,fill='rgb('+color+')'))
   elif obj.tag==q+'TextObject':
    f=fonts[obj.attrib['Font']];gs=f.getGlyphSet();cm=f.getBestCmap();scale=float(obj.attrib['Size'])/f['head'].unitsPerEm;code=obj.find(q+'TextCode');x=float(code.attrib['X']);y=float(code.attrib['Y']);dx=list(map(float,code.attrib.get('DeltaX','').split()));dy=list(map(float,code.attrib.get('DeltaY','').split()));color=','.join(obj.find(q+'FillColor').attrib['Value'].split())
    for i,ch in enumerate(code.text):
     if i:x+=dx[min(i-1,len(dx)-1)]if dx else 0;y+=dy[min(i-1,len(dy)-1)]if dy else 0
     pen=SVGPathPen(gs);gs[cm[ord(ch)]].draw(pen);data=pen.getCommands()
     if data:E.SubElement(group,s+'path',dict(d=data,transform=f'matrix({scale} 0 0 {-scale} {x} {y})',fill='rgb('+color+')'))
   elif obj.tag==q+'ImageObject'and include_images:
    media=E.fromstring(z.read('Doc_0/DocumentRes.xml')).find('.//'+q+'MultiMedia');raw=z.read('Doc_0/Res/'+media.find(q+'MediaFile').text);attrs=dict(width='1',height='1',preserveAspectRatio='none',transform='matrix('+obj.attrib['CTM']+')');attrs[xl+'href']='data:image/png;base64,'+base64.b64encode(raw).decode();E.SubElement(group,s+'image',attrs)
   else:raise AssertionError(obj.tag)
  file.write_bytes(E.tostring(svg,encoding='utf-8',xml_declaration=True))
 finally:
  for f in fonts.values():f.close()

try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 source=a.test_assets/'svg-page.ofd';run(['export-svg',source,1,2,w/'source.svg']);run(['export-svg',source,1,2,w/'repeat.svg']);assert(w/'source.svg').read_bytes()==(w/'repeat.svg').read_bytes();svg=parsed(w/'source.svg')
 with zipfile.ZipFile(source)as z:
  pg=E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml'));expected=''.join(n.text or''for n in pg.iter(q+'TextCode'));assert''.join(n.attrib.get('data-ofd-source-text','')for n in svg.iter())==expected=='中文测试';output_control(w/'fonttools-control.svg',pg,z)
  embedded=next(svg.iter(s+'image')).attrib[xl+'href'];raw=base64.b64decode(embedded.split(',',1)[1],validate=True)
  with Image.open(io.BytesIO(raw))as im:assert im.size==(2,2)and list(im.convert('RGBA').get_flattened_data())==[(255,0,0,255),(0,255,0,128),(0,0,255,255),(255,255,0,0)]
 render_pair(w/'source.svg',w/'fonttools-control.svg','fonttoolsIndependentWholeCanvasStrictZero')
 # Source PNG/native/PDF are independent user routes; inspect content and selected interiors, never relabel their edge sampling as SVG parity.
 run(['convert-pdf',source,w/'source.pdf']);run(['render',source,1,200,120,w/'source-native.png']);pdf=PdfReader(w/'source.pdf',strict=True);assert len(pdf.pages)==1 and''.join(pdf.pages[0].extract_text().split())=='中文测试'
 for name in ['fonttoolsIndependentWholeCanvasStrictZero-actual.png','source-native.png']:
  with Image.open(w/name)as im:assert im.convert('RGB').getpixel((20,20))==(235,245,255)and im.convert('RGB').getpixel((150,90))==(255,255,255)
 # Genuine multipage layout documents retain source order, not fixed coordinates authored for SVG.
 multipage=root/'samples/documents/paragraph-boxes/source.ofd';run(['inspect',multipage]);run(['convert-pdf',multipage,w/'multipage.pdf']);pdf=PdfReader(w/'multipage.pdf',strict=True);assert len(pdf.pages)==3
 with zipfile.ZipFile(multipage)as z:
  for i in range(1,4):
   out=w/f'page-{i}.svg';run(['export-svg',multipage,i,2,out]);v=parsed(out);render(out,w/f'page-{i}.png');pg=E.fromstring(z.read(f'Doc_0/Pages/Page_{i-1}/Content.xml'));text=''.join(n.text or''for n in pg.iter(q+'TextCode'));assert''.join(n.attrib.get('data-ofd-source-text','')for n in v.iter())==text;assert''.join(pdf.pages[i-1].extract_text().split())==''.join(text.split())
 # Canonical filled clipping: two clip entries intersect; Areas within each clip union.
 def clipped(name,x):
  if not name.endswith('Content.xml'):return
  layer=x.find(q+'Content/'+q+'Layer');shape=copy.deepcopy(layer[0]);layer.clear();layer.set('ID','3');layer.append(shape);shape.set('Boundary','5 5 25 12');clips=E.SubElement(shape,q+'Clips',dict(TransFlag='true'))
  for intervals in [[(0,8),(12,20)],[(3,16)]]:
   c=E.SubElement(clips,q+'Clip')
   for lo,hi in intervals:
    area=E.SubElement(c,q+'Area');path=E.SubElement(area,q+'Path',dict(Stroke='false',Fill='true'));E.SubElement(path,q+'AbbreviatedData').text=f'M {lo} 0 L {hi} 0 L {hi} 12 L {lo} 12 C'
 cp=rewrite(w/'clipped.ofd',clipped);run(['export-svg',cp,1,2,w/'clipped.svg']);v=parsed(w/'clipped.svg');assert len(list(v.iter(s+'mask')))==2;render(w/'clipped.svg',w/'clipped.png')
 with Image.open(w/'clipped.png')as im:
  for x in range(0,100):
   px=im.convert('RGB').getpixel((x,20));inside=16<=x<26 or 34<=x<42;assert px==((235,245,255)if inside else(255,255,255)),(x,px)
 # Structural nesting uses original leaf coordinates. This independent fixture removes no information.
 def nested(name,x):
  if not name.endswith('Content.xml'):return
  layer=x.find(q+'Content/'+q+'Layer');children=list(layer)
  for ch in children:layer.remove(ch)
  b=E.SubElement(layer,q+'PageBlock',dict(ID='100'));bb=E.SubElement(b,q+'PageBlock',dict(ID='101'));bb.extend(children)
 ns=rewrite(w/'nested.ofd',nested);run(['export-svg',ns,1,2,w/'nested.svg']);render(w/'nested.svg',w/'nested.png');assert rgba(w/'nested.png')==rgba(w/'fonttoolsIndependentWholeCanvasStrictZero-actual.png')
 # Real page composition and resource rebinding retain a quarter-turn source frame.
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-10-31',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)])));run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['export-svg',w/'merged.ofd',3,2,w/'rotated.svg']);rv=parsed(w/'rotated.svg');assert[rv.attrib[k]for k in['width','height']]==['120','200'];render(w/'rotated.svg',w/'rotated.png')
 with Image.open(w/'fonttoolsIndependentWholeCanvasStrictZero-actual.png')as im,Image.open(w/'rotated.png')as turned:
  left=im.convert('RGBA').transpose(Image.Transpose.ROTATE_270).tobytes();right=turned.convert('RGBA').tobytes();diff=[abs(x-y)for x,y in zip(left,right)];r['originalRSVGQuarterTurnPixelGate']=dict(passed=left==right,tolerance=0,differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),scope='Pixel rotation of independently rendered original versus new RSVG render; source/output retained')
 # Separately rotated independent FontTools geometry isolates product transforms
 # without rewriting the failed pixel-rotation reference or changing its gate.
 old=E.parse(w/'fonttools-control.svg').getroot();control=E.Element(s+'svg',dict(width='120',height='200',viewBox='0 0 120 200'));cg=E.SubElement(control,s+'g',dict(transform='matrix(0 1 -1 0 120 0)'));cg.extend(list(old));(w/'rotated-fonttools-control.svg').write_bytes(E.tostring(control));render_pair(w/'rotated.svg',w/'rotated-fonttools-control.svg','rotatedFontToolsGeometryStrictZero')
 # Explicit conversion failures never create or replace target; options rejected before missing source open.
 bad=[]
 for i,(key,value)in enumerate([('Stroke','true'),('Shadow','element')]):
  def change(name,x,key=key,value=value):
   if name.endswith('Content.xml'):
    e=x.find('.//'+q+'TextObject')
    if value=='element':E.SubElement(e,q+key)
    else:e.set(key,value)
  bad.append(rewrite(w/f'unsupported-{i}.ofd',change))
 bad.append(rewrite(w/'signature.ofd',lambda name,x:E.SubElement(x.find(q+'DocBody'),q+'Signatures').__setattr__('text','Signatures.xml')if name=='OFD.xml'else None))
 for i,file in enumerate(bad):
  out=w/f'bad-{i}.svg'
  if i==0:
   # Increment95 supplies this formerly unsupported capability. Retain the
   # original input and explicitly false historical refusal observation.
   run(['export-svg',file,1,2,out]);painted=parsed(out);text_groups=[e for e in painted.iter(s+'g')if e.get('data-ofd-source-text')==expected];assert len(text_groups)==1
   ink=[e for e in text_groups[0].iter(s+'path')if e.get('stroke-width')is not None];assert len(ink)==len(expected)and all(float(e.get('stroke-width'))>0 and e.get('stroke')=='rgb(0,0,0)'for e in ink)
   r['originalStrokeUnsupportedObservation']=dict(passed=False,originalExpectedExitCode=1,actualExitCode=0,classification='superseded by bounded text stroke capability; not an old refusal pass')
   prior=out.read_bytes();run(['export-svg',file,1,2,out],1);assert out.read_bytes()==prior
  else:
   run(['export-svg',file,1,2,out],1);assert not out.exists();out.write_bytes(b'preserved');run(['export-svg',file,1,2,out],1);assert out.read_bytes()==b'preserved'
 for i,args in enumerate([['0','2'],['1','NaN'],['1','0'],['1','2','--document','0'],['1','2','--unknown'],['1','2','--flatten-annotations','--flatten-annotations']]):
  out=w/f'bad-options-{i}.svg';run(['export-svg',w/'missing.ofd',*args[:2],out,*args[2:]],1);assert not out.exists()
 run(['export-svg',source,1,2,w/'source.svg'],1);run(['export-svg',source,2,2,w/'page-out-of-range.svg'],1);assert not(w/'page-out-of-range.svg').exists()
 r.update(functionalPassed=True,independentFontToolsOutlinesAndCmap=True,embeddedImageRGBAExact=True,sourceUnicodeMetadataOrderExact=True,pdfOrderedUnicodeExact=True,realAutomaticLayoutPages=3,filledClipUnionIntersectionExactCenters=True,nestedSourceOriginalCoordinatesExact=True,editedQuarterTurnIndependentGeometryExact=True,allNewVisualGatesPassed=r['originalRSVGQuarterTurnPixelGate']['passed'],selfContainedStaticOnly=True,notAllRendererVisualAcceptance=True,expectedRefusals=sum(x['expectedExitCode']==1 for x in checks),hashes={f.name:hashlib.sha256(f.read_bytes()).hexdigest()for f in w.iterdir()if f.is_file()and f.suffix in['.svg','.ofd','.pdf','.png']})
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')

raise SystemExit(0 if r['allNewVisualGatesPassed'] else 1)
