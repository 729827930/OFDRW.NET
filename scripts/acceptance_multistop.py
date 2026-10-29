#!/usr/bin/env python3
"""Offline piecewise Direct paint acceptance. Fixed strict0 lattice reference; backend failures retained."""
import argparse,copy,hashlib,json,os,pathlib,subprocess,zipfile,xml.etree.ElementTree as E
from decimal import Decimal as D,localcontext,ROUND_HALF_UP
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
report={'passed':False,'finiteFunctionalAcceptancePassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=240);report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v
def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():info=zipfile.ZipInfo(n,(1980,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;z.writestr(info,b)
def plan(name,body):file=work/(name+'.json');file.write_text(json.dumps(body,ensure_ascii=False,indent=2)+'\n');return file
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def inspect(file,pages):
 doc=PdfReader(file,strict=True);assert len(doc.pages)==pages;shades=[]
 for page in doc.pages:
  for ref in page['/Resources'].get('/Shading',{}).values():
   sh=ref.get_object();fn=sh['/Function'].get_object();assert sh['/ShadingType']in[2,3]and sh['/ColorSpace']=='/DeviceRGB'and list(sh['/Domain'])==[0,1]
   fs=[fn]if fn['/FunctionType']==2 else[f.get_object()for f in fn['/Functions']];assert all(f['/FunctionType']==2 and f['/N']==1 for f in fs)
   if fn['/FunctionType']==3:assert len(fs)==3 and list(map(float,fn['/Bounds']))==[.25,.7]and list(fn['/Encode'])==[0,1]*3
   shades.append({'type':int(sh['/ShadingType']),'function':int(fn['/FunctionType']),'coords':list(map(float,sh['/Coords'])),'extend':[v.value for v in sh['/Extend']],'bounds':list(map(float,fn.get('/Bounds',[]))),'colors':[list(map(float,f['/C0']))for f in fs]+[list(map(float,fs[-1]['/C1']))]})
 assert any(v['function']==3 for v in shades);return{'pages':pages,'text':[p.extract_text()for p in doc.pages],'shadings':shades}
positions=list(map(D,['0','.25','.7','1']));colors=[(20,160,80),(240,190,30),(40,70,230),(220,40,200)]
def color(t,mode):
 if t<0 and not mode&1 or t>1 and not mode&2:return(D(255),)*3
 t=max(D(0),min(D(1),t));i=next((i for i in range(3)if t<=positions[i+1]),2);f=(t-positions[i])/(positions[i+1]-positions[i]);return tuple(D(x)+(y-x)*f for x,y in zip(colors[i],colors[i+1]))
def lattice(px,py,kind,mode):
 with localcontext()as ctx:
  ctx.prec=60;values=[D(0)]*3
  for sy in range(8):
   for sx in range(8):
    x=(D(px)+(D(sx)+D('.5'))/8)/4-(5+mode*23);y=(D(py)+(D(sy)+D('.5'))/8)/4-5
    t=(x-4)/12 if kind=='axial'else(((x-10)**2+(y-10)**2).sqrt()-4)/4
    for c,v in enumerate(color(t,mode)):values[c]+=v
  return tuple(int((v/64).quantize(D(1),rounding=ROUND_HALF_UP))for v in values)
try:
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 run(['create-multistop-sample'],1);run(['create-multistop-sample',work/'missing.ofd',work/'missing.otf'],1);assert not(work/'missing.ofd').exists()
 for name,extra in [('source',[font]),('simple',[])]:run(['create-multistop-sample',work/(name+'.ofd'),*extra]);run(['create-multistop-sample',work/(name+'.ofd'),*extra],1);pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 run(['create-multistop-sample',work/'repeat.ofd',font]);assert(work/'source.ofd').read_bytes()==(work/'repeat.ofd').read_bytes()
 source=work/'source.ofd';view=json.loads(run(['inspect-paints',source]).stdout);gradient=[v['Fill']for v in view if v['Fill']['Kind']in ['Axial','Radial']];assert len(gradient)==12 and all(len(v['Stops'])==4 for v in gradient);run(['inspect-styles',source],1)
 report['source']=inspect(work/'source.pdf',2);assert report['source']['text']==['中文测试',''];same=[v for v in report['source']['shadings']if v['type']==2 and v['coords']==[4.,10.,16.,10.]and v['extend']==[True,True]];assert len({tuple(tuple(c)for c in v['colors'])for v in same})==2;report['middleColorsHaveDistinctPDFResources']=True
 baseline=[]
 def visitor(text,cm,tm,font,size):
  if text.strip()=='中文测试':baseline.append([(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,80-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72])
 PdfReader(work/'source.pdf').pages[0].extract_text(visitor_text=visitor);assert len(baseline)==1 and max(abs(v-t)for v,t in zip(baseline[0],[36,50]))<1e-10;report['textBaselineMm']=baseline
 edit=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,85,65]}]})
 for name in ['edited','repeat-edited']:run(['edit-ofd',edit,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=inspect(work/'edited.pdf',3)
 firstid=int(E.fromstring(parts(source)['Doc_0/Pages/Page_0/Content.xml']).find('.//'+q+'PathObject').attrib['ID']);obj=plan('object-plan',{'modificationDate':'2026-10-29','operations':[{'action':'transform-object','page':1,'object':firstid,'matrix':[1,0,0,1,5,25]},{'action':'set-appearance','page':1,'object':firstid,'alpha':128}]});run(['edit-ofd',obj,work/'object-edited.ofd',source]);pdf(work/'object-edited.ofd',work/'object-edited.pdf');inspect(work/'object-edited.pdf',2)
 run(['merge-ofd',work/'merged.ofd',source,source]);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=inspect(work/'merged.pdf',4)
 assets=a.test_assets.resolve();run(['create-radial-sample',work/'radial-control.ofd',font]);run(['merge-ofd',work/'mixed.ofd',source,assets/'precision-source.ofd',work/'radial-control.ofd',assets/'axial-source.ofd']);pdf(work/'mixed.ofd',work/'mixed.pdf');report['mixed']=inspect(work/'mixed.pdf',10)
 doc=PdfReader(work/'mixed.pdf',strict=True);assert any(list(p.images)for p in doc.pages);assert sorted(v for key in doc.attachments for v in doc.attachments[key])==[b'',b'Precision owned payload'];assert doc.get_destination_page_number(doc.named_destinations['Precision End'])==5
 detached=work/'detached';detached.mkdir();run(['pdfdetach','-saveall','-o',detached,work/'mixed.pdf'],external=True);assert sorted(f.read_bytes()for f in detached.iterdir())==[b'',b'Precision owned payload'];report['attachmentNavigationImageCombination']=True
 for name,sizes in [('source',[(400,320)]*2),('edited',[(400,320),(320,400),(340,260)]),('merged',[(400,320)]*4),('object-edited',[(400,320)])]:
  for page,(w,h)in enumerate(sizes,1):
   run(['render',work/(name+'.ofd'),page,w,h,work/f'{name}-{page}-native.png'])
   if name=='source':
    for backend in ['pdftocairo','pdftoppm']:run([backend,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',w,'-scale-to-y',h,work/(name+'.pdf'),work/f'{name}-{page}-{backend}'],external=True)
 one=Image.open(work/'source-1-native.png').convert('RGB');two=Image.open(work/'source-2-native.png').convert('RGB');assert one.tobytes()==Image.open(work/'edited-1-native.png').tobytes();assert one.transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(work/'edited-2-native.png').tobytes();assert two.crop((20,20,360,280)).tobytes()==Image.open(work/'edited-3-native.png').tobytes()
 for page in range(1,5):assert Image.open(work/f'merged-{page}-native.png').tobytes()==(one if page%2 else two).tobytes()
 for file,page,width,height,label in [(work/'mixed.ofd',1,400,320,'mixed-multi'),(work/'mixed.ofd',3,480,450,'mixed-precision'),(assets/'precision-source.ofd',1,480,450,'precision-control'),(work/'mixed.ofd',7,400,320,'mixed-radial'),(work/'radial-control.ofd',1,400,320,'radial-control'),(work/'mixed.ofd',9,400,320,'mixed-axial'),(assets/'axial-source.ofd',1,400,320,'axial-control')]:run(['render',file,page,width,height,work/(label+'.png')])
 assert Image.open(work/'mixed-multi.png').tobytes()==one.tobytes()
 for kind in ['precision','radial','axial']:assert Image.open(work/('mixed-'+kind+'.png')).tobytes()==Image.open(work/(kind+'-control.png')).tobytes()
 for backend in ['pdftocairo','pdftoppm']:
  run([backend,'-png','-singlefile','-f',1,'-l',1,'-scale-to-x',400,'-scale-to-y',320,work/'mixed.pdf',work/('mixed-'+backend)],external=True);assert Image.open(work/('mixed-'+backend+'.png')).tobytes()==Image.open(work/('source-1-'+backend+'.png')).tobytes()
 report['wholeNativeCompositionAndMixedPagesExact']=True;rows=[]
 for kind,page in [('axial',1),('radial',2)]:
  for mode in range(4):
   for localpixel in [8,24,36,48,72]:
    px=(5+mode*23)*4+localpixel;py=15*4;wanted=lattice(px,py,kind,mode)
    for backend in ['native','pdftocairo','pdftoppm']:
     im=Image.open(work/f'source-{page}-{backend}.png').convert('RGB');actual=im.getpixel((px,py));error=max(abs(x-y)for x,y in zip(actual,wanted));row={'kind':kind,'mode':mode,'pixel':[px,py],'backend':backend,'expectedRGB':wanted,'actualRGB':actual,'tolerance':0,'maxChannelError':error,'passed':error==0};rows.append(row)
     if backend=='native':assert row['passed'],row
 report['decimal64CentreRows']=rows
 original=parts(source);part='Doc_0/Pages/Page_0/Content.xml'
 for kind in ['missing','duplicate','descending','outside','tiny','alpha','foreign','repeat','unit','count','huge','wrong-middle-kind','wrong-middle-gray']:
  files=copy.deepcopy(original);page=E.fromstring(files[part]);paint=page.find('.//'+q+'AxialShd');stops=list(paint);middle=stops[1];color0=middle.find(q+'Color')
  if kind=='missing':del middle.attrib['Position']
  if kind=='duplicate':middle.set('Position','0')
  if kind=='descending':stops[2].set('Position','.1')
  if kind=='outside':stops[-1].set('Position','1.1')
  if kind=='tiny':middle.set('Position','.000000001')
  if kind=='alpha':color0.set('Alpha','128')
  if kind=='foreign':middle.set('{urn:foreign}Position','.25')
  if kind=='repeat':paint.set('MapType','Repeat')
  if kind=='unit':paint.set('MapUnit','1')
  if kind=='count':
   for _ in range(13):paint.append(copy.deepcopy(middle))
  if kind=='huge':middle.set('Position','x'*16385)
  if kind=='wrong-middle-kind':color0.set('ColorSpace',next(str(e.attrib['ID'])for data in files.values()if data.startswith(b'<?xml')for e in E.fromstring(data).iter(q+'Font')))
  if kind=='wrong-middle-gray':
   color0.set('ColorSpace','900000');doc=E.fromstring(files['Doc_0/Document.xml']);E.SubElement(doc.find(q+'CommonData'),q+'DocumentRes').text='Wrong.xml';files['Doc_0/Document.xml']=E.tostring(doc);files['Doc_0/Wrong.xml']=E.tostring(E.Element(q+'Res'));res=E.fromstring(files['Doc_0/Wrong.xml']);group=E.SubElement(res,q+'ColorSpaces');E.SubElement(group,q+'ColorSpace',{'ID':'900000','Type':'GRAY','BitsPerComponent':'8'});files['Doc_0/Wrong.xml']=E.tostring(res)
  files[part]=E.tostring(page);bad=work/('bad-'+kind+'.ofd');save(files,bad)
  for action,suffix in [('convert-pdf','.pdf'),('render','.png'),('merge-ofd','-merge.ofd')]:
   out=work/('bad-'+kind+suffix);cmd=[action,bad,out]if action=='convert-pdf'else[action,bad,1,80,64,out]if action=='render'else[action,out,bad];run(cmd,1);assert not out.exists()
 run(['render',source,1,1024,1024,work/'too-big.png'],1);assert not(work/'too-big.png').exists()
 report['finiteFunctionalAcceptancePassed']=True;report['failedStrictRows']=sum(not row['passed']for row in rows);report['passed']=not report['failedStrictRows'];report['scope']='2..16 explicit opaqueRGB8 knots with per-pixel Decimal64; no groupopacity or implicit3+positions';report['commandsAtExpectedExit']=len(report['checks'])
except Exception as e:
 report['error']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'finiteFunctionalAcceptancePassed':report['finiteFunctionalAcceptancePassed'],'passed':report['passed'],'checks':len(report['checks']),'failedStrictRows':report.get('failedStrictRows')}));raise SystemExit(0 if report['passed']else 1)
