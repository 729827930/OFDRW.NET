#!/usr/bin/env python3
"""Published unsigned rotation/whole-scene overlay with independent PDF/Java checks.
Owned OFD inputs and renamed OFL derivative only. No download or runtime Java dependency.
"""
import argparse, base64, copy, hashlib, io, json, os, pathlib, platform, posixpath, re, subprocess, zipfile
import xml.etree.ElementTree as ET
from PIL import Image, ImageChops, ImageFilter, ImageStat
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from fontTools.pens.t2CharStringPen import T2CharStringPen
from fontTools.pens.transformPen import TransformPen

p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False)
assets=pathlib.Path(a.test_assets).resolve();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';empty=work/'empty-path';empty.mkdir()
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};uri='http://www.ofdspec.org/2016';ns={'o':uri};q=lambda n:'{'+uri+'}'+n
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiSelectionTested':False,'checks':[],'scope':'right-angle clockwise rotation, explicit whole-source scene overlay preserving host physical/application canvas and host print hints; source viewport clips, no auto-fit or complete Java addMix API parity'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120)
 report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def save(path,data):
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def read(path):
 data=parts(path);r=ET.fromstring(data['OFD.xml']);d=r.find('o:DocBody/o:DocRoot',ns).text.lstrip('/');doc=ET.fromstring(data[d]);directory=posixpath.dirname(d);pages=[]
 for e in doc.findall('o:Pages/o:Page',ns):pages.append(ET.fromstring(data[posixpath.normpath(posixpath.join(directory,e.attrib['BaseLoc']))]))
 ids=[int(e.attrib['ID'])for n,b in data.items()if n.startswith(('Doc_0/Pages/','Doc_0/Resources/'))and n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib]+[int(e.attrib['ID'])for e in doc.findall('o:Pages/o:Page',ns)]
 assert len(ids)==len(set(ids))and max(ids)==int(doc.find('o:CommonData/o:MaxUnitID',ns).text)
 return r,doc,pages,data
def plan(ops,name,inputs=('source-a.ofd','source-b.ofd'),metadata=None,expected=0):
 value={'modificationDate':'2026-10-28','operations':ops}
 if metadata is not None:value['metadata']=metadata
 (work/(name+'.json')).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',*inputs],expected)
def png(path):return Image.open(path).convert('RGB')
def logical_pdf(pdf):
 result=[]
 for page in pdf.pages:
  maps={}
  for name,font in page['/Resources']['/Font'].items():
   mapping={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',font.get_object()['/ToUnicode'].get_object().get_data(),re.S):
    for code,value in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):mapping[int(code,16)]=bytes.fromhex(value.decode()).decode('utf-16-be')
   maps[name]=mapping
  text=[];current=None;mode=0
  for values,op in page.get_contents().operations:
   if op==b'Tf':current=values[0]
   elif op==b'Tr':mode=int(values[0])
   elif op==b'TJ':
    assert mode==3;text.append(''.join(maps[current][code]for value in values[0]if not isinstance(value,(int,float))for code in(bytes(value)if isinstance(value,bytes)else value.original_bytes)))
  result.append(''.join(text))
 return result
def metric(actual,expected):
 assert actual.size==expected.size;delta=ImageChops.difference(actual,expected);x=actual.convert('L').point(lambda v:255 if v<128 else 0);y=expected.convert('L').point(lambda v:255 if v<128 else 0)
 union=sum(v>0 for v in ImageChops.lighter(x,y).get_flattened_data());inter=sum(v>0 for v in ImageChops.darker(x,y).get_flattened_data());outside=sum(v>0 for v in ImageChops.subtract(x,y.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(y,x.filter(ImageFilter.MaxFilter(3))).get_flattened_data());mean=sum(ImageStat.Stat(delta).mean)/3
 r={'threshold':128,'iou':inter/union,'outsideOnePixelFraction':outside/union,'rgbMeanAbsoluteError':mean,'maxChannelError':max(max(c)for c in delta.get_flattened_data())};assert r['iou']>=.95 and r['outsideOnePixelFraction']<.005 and mean<=.5,r;return r
def render_pdf(name,page,w,h,key):
 tool='pdftocairo'if key=='cairo'else'pdftoppm';prefix=f'{name}-{page}-{key}';run(['/usr/bin/'+tool,'-f',page,'-l',page,'-scale-to-x',w,'-scale-to-y',h,'-png',name+'.pdf',prefix],native=False);return png(work/f'{prefix}-{page}.png')
try:
 import importlib.metadata
 versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf','fonttools']};assert versions=={'Pillow':'12.3.0','pypdf':'6.10.0','fonttools':'4.61.1'};report['tools']=versions
 for key in ['a','b']:(work/f'source-{key}.ofd').write_bytes((assets/f'edit-source-{key}.ofd').read_bytes())
 # A real different CFF outline/metric set, derived from the already renamed OFL font.
 fontpath=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';font=TTFont(fontpath,recalcTimestamp=False);cff=font['CFF '].cff;top=cff.topDictIndex[0];glyphs=font.getGlyphSet()
 for n in top.charset:
  old=top.CharStrings[n];advance,bearing=font['hmtx'][n];pen=T2CharStringPen(round(advance*.8),glyphs);glyphs[n].draw(TransformPen(pen,(.8,0,0,1,0,0)));top.CharStrings[n]=pen.getCharString(private=old.private,globalSubrs=old.globalSubrs);font['hmtx'][n]=(round(advance*.8),round(bearing*.8))
 names={1:'Ofdrw Compose CJK',2:'Regular',3:'OfdrwComposeCJK-1.013',4:'Ofdrw Compose CJK Regular',6:'OfdrwComposeCJK-Regular',16:'Ofdrw Compose CJK',17:'Regular'}
 for n in font['name'].names:
  if n.nameID in names:n.string=names[n.nameID].encode(n.getEncoding())
 cff.fontNames=['OfdrwComposeCJK-Regular'];top.FullName=names[4];top.FamilyName=names[1]
 if hasattr(top,'FDArray'):
  for i,fd in enumerate(top.FDArray):fd.FontName='OfdrwComposeCJK-Regular-FD'+str(i)
 other=work/'OfdrwComposeCJK-Regular.otf';font.save(other);data=parts(work/'source-b.ofd');embedded=next(n for n in data if n.endswith('.otf'));data[embedded]=other.read_bytes()
 # Font changes must also change measured advances. Otherwise the original source
 # already has wide tracking and independent extractors legitimately infer spaces.
 cmap=font.getBestCmap();upm=font['head'].unitsPerEm
 for name,raw in list(data.items()):
  if name.startswith(('Doc_0/Pages/','Doc_0/Templates/'))and name.endswith('.xml'):
   xml=ET.fromstring(raw)
   for text in xml.findall('.//o:TextObject',ns):
    size=float(text.attrib['Size'])
    for code in text.findall('o:TextCode',ns):
     value=code.text or''
     if len(value)>1:code.set('DeltaX',' '.join(str(font['hmtx'][cmap[ord(ch)]][0]*size/upm)for ch in value[:-1]))
     else:code.attrib.pop('DeltaX',None)
   data[name]=ET.tostring(xml,encoding='utf-8',xml_declaration=True)
 save(work/'source-b.ofd',data)
 report['fontDerivative']={'sourceSHA256':hashlib.sha256(fontpath.read_bytes()).hexdigest(),'derivedSHA256':hashlib.sha256(other.read_bytes()).hexdigest(),'scaleX':.8,'license':'Retained Adobe copyright/SIL OFL1.1; original renamed LayoutFont notices apply, new family and CFF FD names.'}
 inputhash={n:hashlib.sha256((work/n).read_bytes()).hexdigest()for n in ['source-a.ofd','source-b.ofd']}
 run(['convert-pdf','source-a.ofd','source-a.pdf']);run(['render','source-a.ofd',1,960,640,'source-a.png']);original=png(work/'source-a.png');report['rotations']=[]
 for angle,transpose in [(90,Image.Transpose.ROTATE_270),(180,Image.Transpose.ROTATE_180),(270,Image.Transpose.ROTATE_90)]:
  name='rotate-'+str(angle);plan([{'action':'rotate','page':1,'degrees':angle}],name);r,doc,pages,data=read(work/(name+'.ofd'));box=list(map(float,pages[0].find('o:Area/o:PhysicalBox',ns).text.split()));assert box==[20,30,120 if angle==180 else 80,80 if angle==180 else 120]
  assert not doc.findall('o:CommonData/o:TemplatePage',ns);assert all(l.attrib['Type']=='Body'for page in pages for l in page.findall('o:Content/o:Layer',ns));w,h=map(lambda v:round(v*8),box[2:]);run(['render',name+'.ofd',1,w,h,name+'.png']);assert png(work/(name+'.png')).tobytes()==original.transpose(transpose).tobytes();run(['convert-pdf',name+'.ofd',name+'.pdf']);pdf=PdfReader(work/(name+'.pdf'),strict=True);assert len(pdf.pages)==4 and''.join(pdf.pages[0].extract_text().split())=='OFDRW.NETA中文A'
  assert[page.extract_text()for page in pdf.pages]==[page.extract_text()for page in PdfReader(work/'source-a.pdf',strict=True).pages]
  assert logical_pdf(pdf)==['OFDRW.NET A中文'+ch for ch in 'ABCD']
  pixels={}
  for key in ['cairo','splash']:pixels[key]=metric(render_pdf(name,1,w,h,key),render_pdf('source-a',1,960,640,key).transpose(transpose))
  report['rotations'].append({'degrees':angle,'physicalBox':box,'nativeExactSourceRotation':True,'pdfSourceRotation':pixels})
 operations=[{'action':'rotate','page':1,'degrees':90},{'action':'overlay','page':2,'source':2,'sourcePage':2,'dx':25,'dy':10},{'action':'overlay','page':3,'source':2,'sourcePage':1,'behind':True},{'action':'rotate','page':3,'degrees':180},{'action':'duplicate','page':2,'before':5},{'action':'insert','source':2,'pages':[1],'before':6}]
 assert json.loads(plan(operations,'composed',metadata={'title':'Rotated and overlaid CJK'}).stdout)['PageCount']==6
 r,doc,pages,data=read(work/'composed.ofd');wanted=['OFDRW.NET A中文A','OFDRW.NET A中文BOFDRW.NET B测试B','OFDRW.NET B测试AOFDRW.NET A中文C','OFDRW.NET A中文D','OFDRW.NET A中文BOFDRW.NET B测试B','OFDRW.NET B测试A']
 actual=[''.join(t.text or''for t in page.findall('.//o:TextObject/o:TextCode',ns))for page in pages];assert actual==wanted;assert r.find('o:DocBody/o:DocInfo/o:ModDate',ns).text=='2026-10-28';run(['inspect','composed.ofd']);run(['convert-pdf','composed.ofd','composed.pdf']);pdf=PdfReader(work/'composed.pdf',strict=True);assert len(pdf.pages)==6
 assert logical_pdf(pdf)==wanted
 for page,text in zip(pdf.pages,wanted):
  extracted=page.extract_text();assert''.join(extracted.split())==''.join(text.split())
  for token in ['OFDRW.NET A','OFDRW.NET B','测试A','测试B']:
   if token in text:assert token in extracted,(token,extracted)
 report['composed']={'pages':6,'sourceSceneTextOrder':actual,'metadataUpdated':True,'sourceResourceIdsRebound':True,'templateLayersFlattened':True}
 # An independent PDF composition oracle uses original PDF pages as isolated Forms,
 # with exact original world boxes; no product composer/reader is used for this reference.
 run(['convert-pdf','source-b.ofd','source-b.pdf']);from pypdf import PdfWriter,Transformation
 writer=PdfWriter();sourcepdf={'a':PdfReader(work/'source-a.pdf'),'b':PdfReader(work/'source-b.pdf')};points=72/25.4
 for number in [1,2,3,4,5,6]:
  if number==1:page=copy.deepcopy(sourcepdf['a'].pages[0]);page.add_transformation(Transformation().translate(-120*points/2,-80*points/2).rotate(-90).translate(80*points/2,120*points/2));page.mediabox.upper_right=(80*points,120*points)
  elif number in[2,5]:page=copy.deepcopy(sourcepdf['a'].pages[1]);page.merge_transformed_page(sourcepdf['b'].pages[1],Transformation().translate(25*points,-10*points),over=True)
  elif number==3:page=copy.deepcopy(sourcepdf['a'].pages[2]);page.merge_page(sourcepdf['b'].pages[0],over=False);page.add_transformation(Transformation().rotate(180).translate(120*points,80*points))
  elif number==4:page=copy.deepcopy(sourcepdf['a'].pages[3])
  else:page=copy.deepcopy(sourcepdf['b'].pages[0])
  writer.add_page(page)
 notices={'/Title':'Independent composition reference; not product output'}
 for label,source in sourcepdf.items():
  for name,value in source.metadata.items():
   if str(name).startswith('/OfdFontNotice'):notices['/Reference'+label+str(name)[1:]]=str(value)
 writer.add_metadata(notices);writer.write(work/'independent.pdf');report['composedPixels']=[]
 for i in range(1,7):
  w,h=(640,960)if i==1 else(960,640);run(['render','composed.ofd',i,w,h,f'composed-{i}.png'])
  for key in ['cairo','splash']:report['composedPixels'].append({'page':i,'renderer':key,**metric(render_pdf('composed',i,w,h,key),render_pdf('independent',i,w,h,key))})
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'composed.ofd',*[work/f'rotate-{n}.ofd'for n in[90,180,270]]],native=False);entries=[l.split('\t')for l in r.stdout.splitlines()if l.startswith('OK\t')];assert[int(e[2])for e in entries]==[6,4,4,4];assert base64.b64decode(entries[0][3]).decode().replace('|','')==''.join(wanted);report['javaReference']={'stdout':r.stdout,'scope':'Pinned Java reader literal text/pages/resources/ImageIO only, not full page rendering.'}
 negatives=[{'action':'rotate','page':1,'degrees':45},{'action':'rotate','page':1,'degrees':360},{'action':'rotate','page':0,'degrees':90},{'action':'overlay','page':1,'source':3,'sourcePage':1},{'action':'overlay','page':1,'source':2,'sourcePage':99},{'action':'overlay','page':1,'source':2,'sourcePage':1,'dx':1000001},{'action':'overlay','page':1,'source':2,'sourcePage':1,'behind':'true'},{'action':'overlay','page':1,'source':2,'sourcePage':1,'fit':True},{'action':'rotate','page':1,'degrees':90,'dx':1}]
 for op in negatives:plan([op],'bad',expected=1);assert not(work/'bad.ofd').exists()
 plan([{'action':'overlay','page':1,'source':2,'sourcePage':1}]*2000,'budget',expected=1);assert not(work/'budget.ofd').exists()
 (work/'protected.ofd').write_bytes(b'protected');plan(operations,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'protected'
 assert inputhash=={n:hashlib.sha256((work/n).read_bytes()).hexdigest()for n in inputhash};report['sourceHashesUnchanged']=inputhash;report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
