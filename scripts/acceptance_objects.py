#!/usr/bin/env python3
"""Actual host-object affine editing with an independent PDF operator oracle.
Owned CJK/vector/image fixtures only; published apphost runs with empty PATH.
"""
import argparse,base64,copy,hashlib,json,os,pathlib,platform,re,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageChops,ImageFilter,ImageStat
from pypdf import PdfReader,PdfWriter
from pypdf.generic import ContentStream,NameObject,FloatObject,ArrayObject
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);assets=pathlib.Path(a.test_assets).resolve();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';empty=work/'empty-path';empty.mkdir();env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};ns={'o':'http://www.ofdspec.org/2016'}
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiSelectionTested':False,'checks':[],'scope':'bounded nonsingular world affine edit of original direct host Text/Path/Image; exact hard Boundary quadrilateral, clips/resources/Unicode; mixed/template selection requires materialization; not arbitrary object/content/signature parity'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def save(path,data):
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def page_xml(path):return ET.fromstring(parts(path)['Doc_0/Pages/Page_0/Content.xml'])
def plan(ops,name,inputs=('source.ofd',),expected=0):
 value={'modificationDate':'2026-10-28','metadata':{'title':'World affine object edit'},'operations':ops};(work/(name+'.json')).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',*inputs],expected)
def logical(pdf):
 alltext=[]
 for page in pdf.pages:
  maps={}
  for name,font in page['/Resources']['/Font'].items():
   mapping={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',font.get_object()['/ToUnicode'].get_object().get_data(),re.S):
    for code,value in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):mapping[int(code,16)]=bytes.fromhex(value.decode()).decode('utf-16-be')
   maps[name]=mapping
  text=[];font=None;mode=0
  for v,op in page.get_contents().operations:
   if op==b'Tf':font=v[0]
   elif op==b'Tr':mode=int(v[0])
   elif op==b'TJ':
    assert mode==3;text.append(''.join(maps[font][c]for item in v[0]if not isinstance(item,(int,float))for c in(bytes(item)if isinstance(item,bytes)else item.original_bytes)))
  alltext.append(''.join(text))
 return alltext
def pixels(name,key):
 tool='pdftocairo'if key=='cairo'else'pdftoppm';run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,name+'.pdf',name+'-'+key],native=False);return Image.open(work/(name+'-'+key+'.png')).convert('RGB')
def metric(a,b):
 assert a.size==b.size;x=a.convert('L').point(lambda v:255 if v<128 else 0);y=b.convert('L').point(lambda v:255 if v<128 else 0);u=sum(v>0 for v in ImageChops.lighter(x,y).get_flattened_data());inter=sum(v>0 for v in ImageChops.darker(x,y).get_flattened_data());outside=sum(v>0 for v in ImageChops.subtract(x,y.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(y,x.filter(ImageFilter.MaxFilter(3))).get_flattened_data());delta=ImageChops.difference(a,b);mean=sum(ImageStat.Stat(delta).mean)/3;r={'threshold':128,'iou':inter/u,'outsideOnePixelFraction':outside/u,'rgbMeanAbsoluteError':mean,'maxChannel':max(max(v)for v in delta.get_flattened_data())};assert r['iou']>=.95 and r['outsideOnePixelFraction']<.005 and mean<=.5,r;return r
try:
 import importlib.metadata
 report['tools']={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']};assert report['tools']=={'Pillow':'12.3.0','pypdf':'6.10.0'}
 (work/'source.ofd').write_bytes((assets/'object-edit-source.ofd').read_bytes());sourcehash=hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest();inspection=json.loads(run(['inspect-objects','source.ofd',1]).stdout);assert inspection['Scope']=='original direct host objects; templates excluded'and len(inspection['Objects'])==3
 ids={v['Kind']:v['Id']for v in inspection['Objects']};matrices={'PathObject':[1,.2,.35,1,3,-1],'ImageObject':[-1,0,0,1,150,0],'TextObject':[1.2,0,.1,.9,5,-2]};ops=[{'action':'transform-object','page':1,'object':ids[kind],'matrix':matrix}for kind,matrix in matrices.items()];plan(ops,'edited');run(['inspect','edited.ofd']);newinspection=json.loads(run(['inspect-objects','edited.ofd',1]).stdout);assert len(newinspection['Objects'])==4 # template header is now direct
 source=page_xml(work/'source.ofd');edited=page_xml(work/'edited.ofd');text=''.join(t.text or''for t in edited.findall('.//o:TextObject/o:TextCode',ns));assert text=='OFDRW.NET中文测试';assert edited.find('o:Area/o:PhysicalBox',ns).text=='10 20 100 80';assert not edited.findall('o:Template',ns)
 data=parts(work/'edited.ofd');allids=[int(e.attrib['ID'])for n,b in data.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(allids)==len(set(allids));assert max(allids)==int(ET.fromstring(data['Doc_0/Document.xml']).find('o:CommonData/o:MaxUnitID',ns).text)
 assert{hashlib.sha256(b).hexdigest()for n,b in parts(work/'source.ofd').items()if not n.endswith('.xml')}=={hashlib.sha256(b).hexdigest()for n,b in data.items()if n.startswith('Doc_0/Res/')}
 run(['convert-pdf','source.ofd','source.pdf']);run(['convert-pdf','edited.ofd','edited.pdf']);product=PdfReader(work/'edited.pdf',strict=True);assert logical(product)==['OFDRW.NET中文测试'];assert'中文测试'in product.pages[0].extract_text()
 # Transform whole original PDF object blocks, including their hard rectangle
 # clips and logical text, within the existing page-world mm graphics state.
 original=PdfReader(work/'source.pdf',strict=True);page=copy.deepcopy(original.pages[0]);operations=page.get_contents().operations;mapping={tuple(map(float,node.attrib['Boundary'].split())):matrices[node.tag.split('}')[-1]]for node in source.findall('o:Content/o:Layer/*',ns)};out=[];depth=0;start=None;blocks=0
 for values,op in operations:
  if op==b'q':
   if depth==1:start=[]
   depth+=1
  if start is not None:start.append((values,op))
  else:out.append((values,op))
  if op==b'Q':
   depth-=1
   if start is not None and depth==1:
    boundary=next((tuple(map(float,v))for v,o in start if o==b're'),None);matrix=mapping.get(boundary)
    if matrix is not None:out.extend([([],b'q'),([FloatObject(v)for v in matrix],b'cm'),*start,([],b'Q')]);blocks+=1
    else:out.extend(start)
    start=None
 assert depth==0 and blocks==4 # 3 visible objects + the edited host logical text
 stream=ContentStream(None,original);stream.operations=out;page[NameObject('/Contents')]=stream;writer=PdfWriter();writer.add_page(page);notices={str(k):str(v)for k,v in original.metadata.items()};notices['/Title']='Independent object-world reference; not product output';writer.add_metadata(notices);writer.write(work/'independent.pdf')
 report['pdfReference']={'wholeObjectBlocksTransformed':blocks,'originalBoundaryClipPreserved':True,'fontNoticesRetained':True};report['pixels']={key:metric(pixels('edited',key),pixels('independent',key))for key in ['cairo','splash']}
 run(['render','edited.ofd',1,800,640,'edited-native.png']);native=Image.open(work/'edited-native.png').convert('RGB');checked=0
 for y in range(180,410,3):
  for x in range(140,540,3):
   wx=10+(x+.5)/8;wy=20+(y+.5)/8;ox=(wx-3-.35*(wy+1))/.93;oy=(wy+1-.2*(wx-3))/.93
   if min(abs(ox-20),abs(ox-45),abs(oy-40),abs(oy-60))<.5 or wy>=70 or wy<=39:continue
   expected=(10,80,200)if 20<ox<45 and 40<oy<60 else(255,255,255);assert native.getpixel((x,y))==expected;checked+=1
 assert checked>1000 and native.getpixel((480,440))==(0,255,0)and native.getpixel((560,440))==(255,0,0);report['nativeAnalyticInterior']={'pixels':checked,'exact':True,'reflectedImageColorsExact':True}
 # A current mixed page has explicit ambiguity; a materialized/reopened output
 # has fresh inspectable IDs and can be edited without template aliasing.
 plan([{'action':'overlay','page':1,'source':1,'sourcePage':1,'dx':1}],'mixed');fresh=json.loads(run(['inspect-objects','mixed.ofd',1]).stdout);target=next(v['Id']for v in fresh['Objects']if v['Kind']=='ImageObject');plan([{'action':'transform-object','page':1,'object':target,'matrix':[1,0,0,1,-2,0]}],'materialized',('mixed.ofd',));run(['convert-pdf','materialized.ofd','materialized.pdf'])
 plan([{'action':'rotate','page':1,'degrees':90},ops[0]],'rotate-then-edit');run(['convert-pdf','rotate-then-edit.ofd','rotate-then-edit.pdf'])
 # Opaque image + constant alpha + the non-axis hard-Boundary soft mask
 # must remain translucent in both independent backends, including Cairo.
 data=parts(work/'source.ofd');page=ET.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);page.find('.//o:ImageObject',ns).set('Alpha','128');data['Doc_0/Pages/Page_0/Content.xml']=ET.tostring(page,encoding='utf-8',xml_declaration=True);save(work/'alpha-source.ofd',data)
 am=[-1,.15,.2,1,145,-3];plan([{'action':'transform-object','page':1,'object':ids['ImageObject'],'matrix':am}],'alpha',('alpha-source.ofd',));run(['convert-pdf','alpha.ofd','alpha.pdf']);run(['render','alpha.ofd',1,800,640,'alpha-native.png']);alpha_images={'native':Image.open(work/'alpha-native.png').convert('RGB'),**{key:pixels('alpha',key)for key in ['cairo','splash']}};checked=0;maximum={key:0 for key in alpha_images};det=am[0]*am[3]-am[1]*am[2]
 for y in range(640):
  for x in range(800):
   wx=10+(x+.5)/8-am[4];wy=20+(y+.5)/8-am[5];ox=(am[3]*wx-am[2]*wy)/det;oy=(-am[1]*wx+am[0]*wy)/det
   if not(65.5<ox<84.5 and 70.5<oy<79.5)or abs(ox-75)<.5:continue
   expected=(255,127,127)if ox<75 else(127,255,127)
   for key,image in alpha_images.items():maximum[key]=max(maximum[key],max(abs(v-e)for v,e in zip(image.getpixel((x,y)),expected)))
   checked+=1
 assert checked>1000 and maximum['native']==0 and max(maximum.values())<=1,(checked,maximum)
 report['opaqueImageAlphaSoftClip']={'pixels':checked,'maxChannelFromAnalytic':maximum,'negativeDeterminant':True,'passed':True}
 # A later resource descriptor sharing an already cached PNG path must still
 # validate its declared codec, independent of first-use cache order.
 for declared in ['GIF','JPEG']:
  data=parts(work/'source.ofd');doc=ET.fromstring(data['Doc_0/Document.xml']);maximum_id=doc.find('o:CommonData/o:MaxUnitID',ns);number=int(maximum_id.text);res=ET.fromstring(data['Doc_0/DocumentRes.xml']);media=copy.deepcopy(res.find('.//o:MultiMedia',ns));media.set('ID',str(number+1));media.set('Format',declared);res.find('o:MultiMedias',ns).append(media);page=ET.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);image=copy.deepcopy(page.find('.//o:ImageObject',ns));image.set('ID',str(number+2));image.set('ResourceID',str(number+1));page.find('o:Content/o:Layer',ns).append(image);maximum_id.text=str(number+2)
  for path,node in [('Doc_0/Document.xml',doc),('Doc_0/DocumentRes.xml',res),('Doc_0/Pages/Page_0/Content.xml',page)]:data[path]=ET.tostring(node,encoding='utf-8',xml_declaration=True)
  name='cached-'+declared.lower();save(work/(name+'.ofd'),data);run(['convert-pdf',name+'.ofd',name+'.pdf'],1);assert not(work/(name+'.pdf')).exists()
 report['cachedImageDescriptorFormatValidated']=True
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'edited.ofd',work/'materialized.ofd',work/'rotate-then-edit.ofd'],native=False);entries=[l.split('\t')for l in r.stdout.splitlines()if l.startswith('OK\t')];assert[int(e[2])for e in entries]==[1,1,1]and base64.b64decode(entries[0][3]).decode().replace('|','')=='OFDRW.NET中文测试';report['javaReference']={'stdout':r.stdout,'scope':'Pinned original reader literal text/page/font/ImageIO; not complete Java rendering.'}
 bad=[{'action':'transform-object','page':1,'object':0,'matrix':[1,0,0,1,0,0]},{'action':'transform-object','page':1,'object':4294967295,'matrix':[1,0,0,1,0,0]},{'action':'transform-object','page':1,'object':ids['PathObject'],'matrix':[0,0,0,0,0,0]},{'action':'transform-object','page':1,'object':ids['PathObject'],'matrix':[1001,0,0,1,0,0]},{'action':'transform-object','page':1,'object':ids['PathObject'],'matrix':[1,0,0,1,1000001,0]},{'action':'transform-object','page':1,'object':ids['PathObject'],'matrix':[1,0,0,1,0]},{'action':'transform-object','page':1,'object':ids['PathObject'],'matrix':[1,0,0,1,0,0],'fit':True}]
 for operation in bad:plan([operation],'bad',expected=1);assert not(work/'bad.ofd').exists()
 plan([{'action':'overlay','page':1,'source':1,'sourcePage':1},ops[0]],'bad',expected=1);assert not(work/'bad.ofd').exists()
 run(['inspect-objects','source.ofd',0],1);run(['inspect-objects','source.ofd',1,0],1);(work/'protected.ofd').write_bytes(b'protected');plan(ops,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'protected';assert sourcehash==hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest();report['sourceSHA256Unchanged']=sourcehash;report['passed']=True
 data=parts(work/'source.ofd');page=ET.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);layer=page.find('o:Content/o:Layer',ns)
 for child in list(layer):layer.remove(child)
 uri='urn:owned:'+('x'*32768)
 for i in range(64):ET.SubElement(layer,'{'+uri+'}TextObject',ID=str(100+i))
 data['Doc_0/Pages/Page_0/Content.xml']=ET.tostring(page,encoding='utf-8',xml_declaration=True);save(work/'foreign.ofd',data);r=run(['inspect-objects','foreign.ofd',1],1);assert not r.stdout and len(r.stderr)<1024
 plan([{'action':'transform-object','page':1,'object':100,'matrix':[1,0,0,1,0,0]}],'foreign-edit',('foreign.ofd',),1);assert not(work/'foreign-edit.ofd').exists();report['foreignNamespaceOutputBounded']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
