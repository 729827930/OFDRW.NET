#!/usr/bin/env python3
"""Concentric Direct radial paint: offline CLI, Decimal64-subpixel oracle and actual PDF Type3.
PDF backends are measured against the declared same64-lattice reference, with failed gates retained.
"""
import argparse,copy,hashlib,json,os,pathlib,subprocess,zipfile,xml.etree.ElementTree as E
from decimal import Decimal as D,localcontext,ROUND_HALF_UP
from fractions import Fraction as F
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
report={'passed':False,'finiteFunctionalAcceptancePassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v
def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 # Own test inputs have stable ZIP metadata; this does not alter source or pixel references.
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():info=zipfile.ZipInfo(n,(1980,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;z.writestr(info,b)
def plan(name,body):file=work/(name+'.json');file.write_text(json.dumps(body,ensure_ascii=False,indent=2)+'\n');return file
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def inspect(file,pages):
 doc=PdfReader(file,strict=True);assert len(doc.pages)==pages;shades=[]
 for page in doc.pages:
  for ref in page['/Resources'].get('/Shading',{}).values():
   sh=ref.get_object();fn=sh['/Function'].get_object();assert sh['/ShadingType']in[2,3]and sh['/ColorSpace']=='/DeviceRGB'and list(sh['/Domain'])==[0,1]and fn['/FunctionType']==2 and fn['/N']==1
   coords=list(map(float,sh['/Coords']))
   if sh['/ShadingType']==3:assert len(coords)==6 and coords[:2]==coords[3:5]and 0<=coords[2]<coords[5]
   shades.append({'type':int(sh['/ShadingType']),'coords':coords,'extend':[v.value for v in sh['/Extend']],'first':list(map(float,fn['/C0'])),'last':list(map(float,fn['/C1']))})
 assert any(v['type']==3 for v in shades);return{'pages':pages,'text':[page.extract_text()for page in doc.pages],'shadings':shades}
def colour(x,y,mode=0,start=D(4)):
 radius=((x-10)**2+(y-10)**2).sqrt();t=(radius-start)/(8-start)
 if t<0 and not mode&1 or t>1 and not mode&2:return(D(255),)*3
 t=max(D(0),min(D(1),t));return tuple(D(a)+(b-a)*t for a,b in zip((20,160,80),(220,40,200)))
def lattice(px,py,local,mode=0,start=D(4),alpha=D(1)):
 with localcontext()as ctx:
  ctx.prec=60;sums=[D(0)]*3
  for sy in range(8):
   for sx in range(8):
    wx=(D(px)+(D(sx)+D('.5'))/8)/4;wy=(D(py)+(D(sy)+D('.5'))/8)/4;x,y=local(wx,wy);value=colour(x,y,mode,start)
    for c in range(3):sums[c]+=value[c]*alpha+255*(1-alpha)
  return tuple(int((v/64).quantize(D(1),rounding=ROUND_HALF_UP))for v in sums)
try:
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 run(['create-radial-sample'],1);run(['create-radial-sample',work/'missing.ofd',work/'missing.otf'],1);assert not(work/'missing.ofd').exists()
 for name,extra in [('source',[font]),('simple',[])]:run(['create-radial-sample',work/(name+'.ofd'),*extra]);run(['create-radial-sample',work/(name+'.ofd'),*extra],1);pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 run(['create-radial-sample',work/'repeat.ofd',font]);assert(work/'source.ofd').read_bytes()==(work/'repeat.ofd').read_bytes()
 source=work/'source.ofd';view=json.loads(run(['inspect-paints',source]).stdout);assert sum(v['Fill']['Kind']=='Radial'for v in view)==8;run(['inspect-styles',source],1);report['source']=inspect(work/'source.pdf',2);assert report['source']['text']==['中文测试','']
 baselines=[]
 def visitor(text,cm,tm,font,size):
  if text.strip()=='中文测试':baselines.append([(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,80-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72])
 PdfReader(work/'source.pdf').pages[0].extract_text(visitor_text=visitor);assert len(baselines)==1 and max(abs(v-t)for v,t in zip(baselines[0],[36,50]))<1e-10;report['independentTextBaselineMm']=baselines
 # Optional fields are checked on a separate r0=0 control; never remove r0=4 and claim equivalent.
 default=parts(source);name='Doc_0/Pages/Page_1/Content.xml';page=E.fromstring(default[name]);radial=page.find('.//'+q+'RadialShd')
 for attr in ['StartRadius','Eccentricity','Angle','MapType']:radial.attrib.pop(attr,None)
 for stop in radial:stop.attrib.pop('Position',None)
 default[name]=E.tostring(page);save(default,work/'defaults.ofd');pdf(work/'defaults.ofd',work/'defaults.pdf');assert(work/'defaults.pdf').read_bytes()==(work/'source.pdf').read_bytes()
 edit=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,85,65]}]})
 for name in ['edited','repeat-edited']:run(['edit-ofd',edit,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=inspect(work/'edited.pdf',3)
 firstid=int(E.fromstring(parts(source)['Doc_0/Pages/Page_0/Content.xml']).find('.//'+q+'PathObject').attrib['ID']);obj=plan('object-plan',{'modificationDate':'2026-10-29','operations':[{'action':'transform-object','page':1,'object':firstid,'matrix':[1,0,0,1,5,25]},{'action':'set-appearance','page':1,'object':firstid,'alpha':128}]})
 run(['edit-ofd',obj,work/'object-edited.ofd',source]);pdf(work/'object-edited.ofd',work/'object-edited.pdf');report['objectEdited']=inspect(work/'object-edited.pdf',2)
 run(['merge-ofd',work/'merged.ofd',source,source]);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=inspect(work/'merged.pdf',4)
 run(['merge-ofd',work/'mixed.ofd',source,a.test_assets.resolve()/'precision-source.ofd',a.test_assets.resolve()/'axial-source.ofd']);pdf(work/'mixed.ofd',work/'mixed.pdf');report['mixed']=inspect(work/'mixed.pdf',8);assert {v['type']for v in report['mixed']['shadings']}=={2,3}
 mixed=PdfReader(work/'mixed.pdf',strict=True);assert mixed.get_destination_page_number(mixed.named_destinations['Precision End'])==5;payloads=[v for key in mixed.attachments for v in mixed.attachments[key]];assert sorted(payloads)==[b'',b'Precision owned payload'];detached=work/'detached';detached.mkdir();run(['pdfdetach','-saveall','-o',detached,work/'mixed.pdf'],external=True);assert sorted(f.read_bytes()for f in detached.iterdir())==sorted(payloads);report['mixedAttachmentsAndNavigation']=True
 for name,sizes in [('source',[(400,320)]*2),('edited',[(400,320),(320,400),(340,260)]),('merged',[(400,320)]*4),('object-edited',[(400,320)])]:
  for page,(w,h)in enumerate(sizes,1):
   run(['render',work/(name+'.ofd'),page,w,h,work/f'{name}-{page}-native.png'])
   if name=='source':
    for backend in ['pdftocairo','pdftoppm']:run([backend,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',w,'-scale-to-y',h,work/(name+'.pdf'),work/f'{name}-{page}-{backend}'],external=True)
 one=Image.open(work/'source-1-native.png').convert('RGB');two=Image.open(work/'source-2-native.png').convert('RGB');assert one.tobytes()==Image.open(work/'edited-1-native.png').tobytes();assert one.transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(work/'edited-2-native.png').tobytes();assert two.crop((20,20,360,280)).tobytes()==Image.open(work/'edited-3-native.png').tobytes()
 for page in range(1,5):assert Image.open(work/f'merged-{page}-native.png').tobytes()==(one if page%2 else two).tobytes()
 # Actual mixed pages include historical PNG/Unicode and the other gradient kind.
 for file,page,width,height,label in [(work/'mixed.ofd',1,400,320,'mixed-radial'),(work/'mixed.ofd',3,480,450,'mixed-precision'),(a.test_assets.resolve()/'precision-source.ofd',1,480,450,'precision-control'),(work/'mixed.ofd',7,400,320,'mixed-axial'),(a.test_assets.resolve()/'axial-source.ofd',1,400,320,'axial-control')]:run(['render',file,page,width,height,work/(label+'.png')])
 assert Image.open(work/'mixed-radial.png').tobytes()==one.tobytes();assert Image.open(work/'mixed-precision.png').tobytes()==Image.open(work/'precision-control.png').tobytes();assert Image.open(work/'mixed-axial.png').tobytes()==Image.open(work/'axial-control.png').tobytes()
 assert any(list(page.images)for page in mixed.pages)
 for backend in ['pdftocairo','pdftoppm']:
  run([backend,'-png','-singlefile','-f',1,'-l',1,'-scale-to-x',400,'-scale-to-y',320,work/'mixed.pdf',work/('mixed-'+backend)],external=True);assert Image.open(work/('mixed-'+backend+'.png')).tobytes()==Image.open(work/('source-1-'+backend+'.png')).tobytes()
 report['wholeNativeCompositionExact']=True;report['mixedImageAxialRadialNativeAndPdfBuffersExact']=True;rows=[]
 for mode in range(4):
  for localpixel in [8,24,40,72]:
   px=(5+mode*23)*4+localpixel;py=15*4;wanted=lattice(px,py,lambda x,y:(x-D(5+mode*23),y-5),mode)
   for backend in ['native','pdftocairo','pdftoppm']:
    im=Image.open(work/f'source-1-{backend}.png').convert('RGB');assert im.size==(400,320);actual=im.getpixel((px,py));error=max(abs(x-y)for x,y in zip(actual,wanted));row={'mode':mode,'pixel':[px,py],'backend':backend,'oracle':'60-digit Decimal sqrt at all64subpixel centres then half-up','expectedRGB':wanted,'actualRGB':actual,'tolerance':0,'maxChannelError':error,'passed':error==0};rows.append(row)
    if backend=='native':assert row['passed'],row
 report['decimal64CentreRows']=rows
 # Full inverse shear about Boundary10,10; averaging nonlinear distances precedes RGB rounding.
 def inverse(x,y):x-=10;y-=10;return((x-D('.5')*y)/D('.75'),(y-D('.5')*x)/D('.75'))
 wanted=lattice(100,100,inverse,3,D(0));actual=two.getpixel((100,100));assert actual==wanted;report['shearDecimal64']={'expectedRGB':wanted,'actualRGB':actual,'passed':True}
 moved=Image.open(work/'object-edited-1-native.png').convert('RGB');wanted=lattice(12*4,40*4,lambda x,y:(x-10,y-30),0,alpha=D(128)/255);assert wanted!=(255,255,255)and moved.getpixel((12*4,40*4))==wanted and moved.getpixel((7*4,15*4))==(255,255,255);report['translatedObjectDecimal64']={'expectedRGB':wanted,'passed':True}
 alpha=F(127*187,65025);last=tuple((2*v.numerator+v.denominator)//(2*v.denominator)for v in[F(c)*alpha+255*(1-alpha)for c in[220,40,200]]);assert two.getpixel((66*4,46*4))==last and two.getpixel((75*4,55*4))==(255,255,255);report['clipOpacityRational']={'expectedRGB':last,'holeWhite':True,'passed':True}
 original=parts(source);part='Doc_0/Pages/Page_0/Content.xml'
 for kind in ['nonconcentric','eccentricity','angle','repeat','unit','negative','shrinking','tiny-gap','third-stop','varying-alpha','position','missing-end','foreign','huge','wrong-kind','rgb16']:
  files=copy.deepcopy(original);page=E.fromstring(files[part]);radial=page.find('.//'+q+'RadialShd');stop=radial.find(q+'Segment');color=stop.find(q+'Color')
  if kind=='nonconcentric':radial.set('EndPoint','10.000000001 10')
  if kind=='eccentricity':radial.set('Eccentricity','.5')
  if kind=='angle':radial.set('Angle','360')
  if kind=='repeat':radial.set('MapType','Reflect')
  if kind=='unit':radial.set('MapUnit','1')
  if kind=='negative':radial.set('StartRadius','-1')
  if kind=='shrinking':radial.set('StartRadius','10')
  if kind=='tiny-gap':radial.set('StartRadius','7.99999999')
  if kind=='third-stop':radial.append(copy.deepcopy(stop))
  if kind=='varying-alpha':color.set('Alpha','128')
  if kind=='position':stop.set('Position','.5')
  if kind=='missing-end':del radial.attrib['EndRadius']
  if kind=='foreign':radial.set('{urn:foreign}Extend','3')
  if kind=='huge':radial.set('MapType','x'*8193)
  if kind=='wrong-kind':color.set('ColorSpace',next(E.fromstring(b).find('.//'+q+'Font').attrib['ID']for n,b in files.items()if n.endswith('.xml')and E.fromstring(b).find('.//'+q+'Font')is not None))
  if kind=='rgb16':
   color.set('ColorSpace','900000');doc=E.fromstring(files['Doc_0/Document.xml']);E.SubElement(doc.find(q+'CommonData'),q+'DocumentRes').text='Bad.xml';files['Doc_0/Document.xml']=E.tostring(doc);res=E.Element(q+'Res');E.SubElement(E.SubElement(res,q+'ColorSpaces'),q+'ColorSpace',{'ID':'900000','Type':'RGB','BitsPerComponent':'16'});files['Doc_0/Bad.xml']=E.tostring(res)
  files[part]=E.tostring(page);file=work/(kind+'.ofd');save(files,file)
  for command in [['convert-pdf',file,work/(kind+'.pdf')],['render',file,1,100,80,work/(kind+'.png')],['inspect-paints',file]]:run(command,1)
  assert not(work/(kind+'.pdf')).exists()and not(work/(kind+'.png')).exists()
  if kind in ['wrong-kind','rgb16']:run(['merge-ofd',work/(kind+'-merged.ofd'),file],1);assert not(work/(kind+'-merged.ofd')).exists()
 run(['render',source,1,1024,1024,work/'over-budget.png'],1);assert not(work/'over-budget.png').exists();run(['convert-pdf',source,work/'source.pdf'],1)
 report.update(finiteFunctionalAcceptancePassed=True,passed=all(v['passed']for v in rows),native16Of16Decimal64Passed=True,oldReferencesAndThresholdsUnchanged=True)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Radial finite functions:',report['finiteFunctionalAcceptancePassed'],'strict centres:',report['passed'],'calls:',len(report['checks']))
raise SystemExit(0 if report['passed']else 1)
