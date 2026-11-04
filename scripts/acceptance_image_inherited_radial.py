#!/usr/bin/env python3
"""Owned radial image/inherited-fill fixture audit and actual CLI equivalence; not a general OFD validator."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','control','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}'
r=dict(functionalPassed=False,styleEquivalencePassed=False,calls=[],pairs=[],independentStyle=[],fullLibraryVisualAcceptancePassed=False,oldVisualFailuresInherited=True,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
def part(base,relative):
 assert '\\'not in relative and ':'not in relative
 v=posixpath.normpath(posixpath.join(posixpath.dirname(base),relative)if not relative.startswith('/')else relative[1:]);assert v!='..'and not v.startswith('../')and not v.startswith('/');return v

def audit(path,inherited):
 with zipfile.ZipFile(path)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');resources={};fonts={};params={};units={};spaces={};gradient_definitions=0;image_payloads=0;image_ignored=0
  for tag in['PublicRes','DocumentRes']:
   for ref in common.findall(q+tag):
    name=part(docpath,ref.text);res=E.fromstring(z.read(name));rb=part(name,res.attrib.get('BaseLoc','.')+'/placeholder')
    for group in res:
     for value in group:
      key=value.attrib['ID'];assert key not in resources;resources[key]=value
      if value.tag==q+'Font':
       font=TTFont(io.BytesIO(z.read(part(rb,value.find(q+'FontFile').text))))
       try:assert all(ord(c)in font.getBestCmap()for c in'中文测试表单ImageAlpha')
       finally:font.close()
      elif value.tag==q+'DrawParam':
       params[key]=value;gradient_definitions+=len(value.findall(q+'FillColor/'+q+'RadialShd'))
      elif value.tag==q+'CompositeGraphicUnit':units[key]=value
      elif value.tag==q+'ColorSpace':spaces[key]=value
      elif value.tag==q+'MultiMedia':
       assert value.attrib['Type']=='Image'and value.attrib['Format']=='PNG'
       with Image.open(io.BytesIO(z.read(part(rb,value.find(q+'MediaFile').text))))as im:
        assert im.size==(4,1)and im.convert('RGBA').tobytes()==bytes([240,50,80,255,40,100,230,128,60,170,90,0,190,80,30,201]);image_payloads+=1
  assert gradient_definitions==1 and image_payloads==1
  def rgb(color):
   assert color.attrib.get('Alpha','255')=='255'
   if'ColorSpace'in color.attrib:
    cs=spaces[color.attrib['ColorSpace']];assert cs.attrib['Type']=='RGB'and cs.attrib.get('BitsPerComponent','8')=='8'and'Profile'not in cs.attrib and cs.find(q+'Palette')is None
   values=list(map(int,color.attrib['Value'].split()));assert len(values)==3 and all(0<=v<=255 for v in values);return values
  def color(c):
   if c is None:return None
   axis=c.find(q+'RadialShd')
   if axis is None:
    basic=E.fromstring(E.tostring(c));alpha=int(basic.attrib.pop('Alpha','255'));return dict(kind='solid',rgb=rgb(basic),alpha=alpha)
   assert axis.attrib.get('MapType','Direct')=='Direct'and axis.attrib.get('Extend','0')=='3'
   center=list(map(float,axis.attrib['StartPoint'].split()));assert center==list(map(float,axis.attrib['EndPoint'].split()))==[10,5]
   assert float(axis.attrib.get('Eccentricity','0'))==0 and float(axis.attrib.get('Angle','0'))==0
   assert float(axis.attrib.get('StartRadius','0'))==2 and float(axis.attrib['EndRadius'])==12
   stops=[dict(position=float(v.attrib['Position']),rgb=rgb(v.find(q+'Color')))for v in axis];assert [v['position']for v in stops]==[0,.4,1]
   return dict(kind='radial',center=center,startRadius=2,endRadius=12,extend=3,alpha=int(c.attrib.get('Alpha','255')),stops=stops)
  def parameter(key,active=()):
   assert key not in active and len(active)<128;xml=params[key];result=parameter(xml.attrib['Relative'],active+(key,))if'Relative'in xml.attrib else{}
   result=dict(result);result.update({k:v for k,v in xml.attrib.items()if k not in['ID','Relative']})
   for n in['FillColor','StrokeColor']:
    if xml.find(q+n)is not None:result[n]=color(xml.find(q+n))
   return result
  summaries=[]
  def objects(root,layer=None,parent=None,depth=0):
   nonlocal image_ignored
   assert depth<9;layer=layer or{};parent=parent or{}
   for ob in root:
    kind=ob.tag[len(q):]
    if kind=='Layer':objects(ob,parameter(ob.attrib['DrawParam'])if'DrawParam'in ob.attrib else{},parent,depth);continue
    if kind=='PageBlock':objects(ob,layer,parent,depth);continue
    own=parameter(ob.attrib['DrawParam'])if'DrawParam'in ob.attrib else{}
    fields=dict(layer);fields.update(parent);fields.update(own)
    for field in['FillColor','StrokeColor']:
     if ob.find(q+field)is not None:fields[field]=color(ob.find(q+field))
    for field in['LineWidth','Cap','Join','DashOffset','DashPattern','MiterLimit']:
     if field in ob.attrib:fields[field]=ob.attrib[field]
    if kind=='CompositeObject':
     assert ob.attrib.get('Alpha','255')=='255';wrapper=dict(parent);wrapper.update(own)
     for field in['LineWidth','Cap','Join','DashOffset','DashPattern','MiterLimit']:
      if field in ob.attrib:wrapper[field]=ob.attrib[field]
     objects(units[ob.attrib['ResourceID']].find(q+'Content'),layer,wrapper,depth+1);continue
    assert kind in['PathObject','TextObject','ImageObject']
    if kind=='TextObject':assert fields['FillColor']['kind']=='solid'
    if kind=='ImageObject':
     fill=fields.pop('FillColor')
     if inherited:assert fill['kind']=='radial'and fill['alpha']==173
     else:assert fill=={'kind':'solid','rgb':[0,0,0],'alpha':0}
     image_ignored+=1

    summaries.append(dict(kind=kind,id=ob.attrib['ID'],boundary=ob.attrib['Boundary'],matrix=ob.attrib.get('CTM','1 0 0 1 0 0'),alpha=int(ob.attrib.get('Alpha','255')),style=fields,text=''.join(v.text for v in ob.findall(q+'TextCode'))))
  templates={t.attrib['ID']:t for t in common.findall(q+'TemplatePage')}
  for page in doc.find(q+'Pages'):
   pg=E.fromstring(z.read(part(docpath,page.attrib['BaseLoc'])));assert not pg.findall(q+'PageRes')
   for ref in pg.findall(q+'Template'):
    t=templates[ref.attrib['TemplateID']];assert t.attrib['ZOrder']=='Background';objects(E.fromstring(z.read(part(docpath,t.attrib['BaseLoc']))).find(q+'Content'))
   objects(pg.find(q+'Content'))
  assert len(summaries)==12 and image_ignored==6
  return dict(sha256=hashlib.sha256(path.read_bytes()).hexdigest(),gradientParameterDefinitions=gradient_definitions,resources=len(resources),paintedObjects=len(summaries),imagesWithUnusedFill=image_ignored,embeddedRgbaPayloads=image_payloads,summaries=summaries)

def pixels(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size;aa=x.convert('RGB').tobytes();bb=y.convert('RGB').tobytes();ds=[abs(v-u)for v,u in zip(aa,bb)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=aa==bb);r['pairs'].append(row);assert row['passed'],row
try:
 r['independentStyle']=[audit(a.source.resolve(),True),audit(a.control.resolve(),False)];assert r['independentStyle'][0]['summaries']==r['independentStyle'][1]['summaries']
 for label,source in [('source',a.source.resolve()),('control',a.control.resolve())]:
  run(['convert-pdf',source,w/(label+'.pdf')]);pdf=PdfReader(w/(label+'.pdf'),strict=True);assert len(pdf.pages)==2
  for i,page in enumerate(pdf.pages):assert''.join(page.extract_text().split())==['中文测试Image','中文表单Alpha'][i]
  for page in[1,2]:run(['render',source,page,200,160,w/f'{label}-{page}.png'])
  for page in[1,2]:run(['export-svg',source,page,2,w/f'{label}-{page}.svg'])
 for page in[1,2]:pixels(w/f'source-{page}.png',w/f'control-{page}.png',f'Native-source-control-page{page}')
 with Image.open(w/'source-1.png')as im:assert im.size==(200,160)and im.convert('RGB').getpixel((18,14))==(243,93,117)
 r['svgByteEqual']=[(w/f'source-{i}.svg').read_bytes()==(w/f'control-{i}.svg').read_bytes()for i in[1,2]];assert all(r['svgByteEqual'])
 r['pdfByteEqual']=(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes();assert r['pdfByteEqual']
 pdf=PdfReader(w/'source.pdf',strict=True);images=[];seen=set()
 def inspect(resources):
  if resources is None:return
  resources=resources.get_object();xs=resources.get('/XObject')
  if xs is None:return
  for value in xs.get_object().values():
   key=(value.idnum,value.generation)
   if key in seen:continue
   seen.add(key);obj=value.get_object()
   if obj.get('/Subtype')=='/Image':
    assert obj['/ColorSpace']=='/DeviceRGB'and obj['/Width']==4 and obj['/Height']==1
    assert obj.get_data()==bytes([240,50,80,40,100,230,60,170,90,190,80,30])
    assert obj['/SMask'].get_object().get_data()==bytes([255,128,0,201]);images.append(key)
   else:inspect(obj.get('/Resources'))
 for pg in pdf.pages:inspect(pg['/Resources'])
 assert len(images)==1
 r['independentPdf']={'uniqueRgbImageObjects':len(images),'width':4,'height':1,'exactRgbAndSoftMaskBytesChecked':True}
 for label in['source','control']:
  for page in[1,2]:
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 for page in[1,2]:pixels(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo-source-control-page{page}')
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',a.source.resolve()]);run(['merge-ofd',w/'merged.ofd',a.source.resolve(),w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf',strict=True);assert len(merged.pages)==5
 for i,page in enumerate(merged.pages):assert''.join(page.extract_text().split())==['中文测试Image','中文表单Alpha','中文测试Image','中文表单Alpha','中文测试Image'][i]
 run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg'])
 with zipfile.ZipFile(a.source)as z,zipfile.ZipFile(w/'invalid.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name=='Doc_0/PublicRes.xml':
    root=E.fromstring(raw)
    for dp in root.iter(q+'DrawParam'):
     fill=dp.find(q+'FillColor')
     if fill is not None and fill.find(q+'RadialShd')is not None:fill.set('Alpha','0')
    raw=E.tostring(root,encoding='utf-8')
   if name.endswith('.png'):raw=bytes([137,80,78,71,13,10,26,10])
   out.writestr(name,raw)
 run(['convert-pdf',w/'invalid.ofd',w/'refused.pdf'],1);assert not(w/'refused.pdf').exists();assert 'Non-solid paint'not in r['calls'][-1]['stderr']
 assert 'PNG lacks IEND' in r['calls'][-1]['stderr']
 with zipfile.ZipFile(a.source)as z,zipfile.ZipFile(w/'bad-map.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name=='Doc_0/PublicRes.xml':
    root=E.fromstring(raw)
    for axis in root.iter(q+'RadialShd'):axis.set('MapType','Repeat')
    raw=E.tostring(root,encoding='utf-8')
   out.writestr(name,raw)
 run(['convert-pdf',w/'bad-map.ofd',w/'bad-map.pdf'],1);assert not(w/'bad-map.pdf').exists()and 'Only Direct radial' in r['calls'][-1]['stderr']
 r['functionalPassed']=True;r['styleEquivalencePassed']=True;r['pdfRendererCalls']=4;r['browserCalls']=0
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
