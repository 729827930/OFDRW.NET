#!/usr/bin/env python3
"""Direct two-stop axial paint: real CLI, Fraction geometry and independent PDF shading controls."""
import argparse,hashlib,json,os,pathlib,shutil,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'pixels':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)

def plan(name,value):f=work/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def inspect(file,pages):
 r=PdfReader(file,strict=True);assert len(r.pages)==pages
 objects=[]
 def walk(res):
  for ref in res.get('/Shading',{}).values():
   sh=ref.get_object();assert sh['/ShadingType']==2 and sh['/ColorSpace']=='/DeviceRGB'and list(sh['/Domain'])==[0,1]
   fn=sh['/Function'].get_object();assert fn['/FunctionType']==2 and fn['/N']==1 and len(fn['/C0'])==len(fn['/C1'])==3;objects.append({'axis':list(map(float,sh['/Coords'])),'extend':[v.value for v in sh['/Extend']],'first':list(map(float,fn['/C0'])),'last':list(map(float,fn['/C1']))})
  for ref in res.get('/XObject',{}).values():
   obj=ref.get_object()
   if obj.get('/Subtype')=='/Form':walk(obj['/Resources'])
 for page in r.pages:walk(page['/Resources'])
 assert len(objects)>0
 assert any('/Sh' in str(page.get_contents().get_data())for page in r.pages)
 return{'pages':len(r.pages),'orderedText':[p.extract_text()for p in r.pages],'shadings':objects}
def fraction_rgb(local_x,extend):
 t=(local_x-5)/10
 if t<0 and not extend&1 or t>1 and not extend&2:return(F(255),)*3
 t=min(F(1),max(F(0),t));return tuple(F(a)+(b-a)*t for a,b in zip((20,160,80),(220,40,200)))
def rounded(values):return tuple((2*v.numerator+v.denominator)//(2*v.denominator)for v in values)
try:
 run(['create-axial-sample'],1);run(['inspect-paints'],1)
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 for name,args in [('simple',[]),('source',[font])]:
  run(['create-axial-sample',work/(name+'.ofd'),*args]);run(['create-axial-sample',work/(name+'.ofd'),*args],1);pdf(work/(name+'.ofd'),work/(name+'.pdf'));inspect(work/(name+'.pdf'),2)
 run(['create-axial-sample',work/'no-font.ofd',work/'absent.otf'],1);assert not(work/'no-font.ofd').exists()
 source=work/'source.ofd';view=json.loads(run(['inspect-paints',source]).stdout);assert sum(v['Fill']['Kind']=='Axial'for v in view)==8
 defaults=parts(source);page=E.fromstring(defaults['Doc_0/Pages/Page_0/Content.xml']);axis=page.find('.//'+q+'AxialShd')
 for attribute in ['MapType','Extend']:axis.attrib.pop(attribute,None)
 for segment in axis:segment.attrib.pop('Position',None)
 defaults['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page);save(defaults,work/'defaults.ofd');pdf(work/'defaults.ofd',work/'defaults.pdf');assert(work/'defaults.pdf').read_bytes()==(work/'source.pdf').read_bytes();run(['render',work/'defaults.ofd',1,400,320,work/'defaults-native.png']);report['optionalFieldDefaultsPdfExact']=True

 run(['inspect-styles',source],1);report['source']=inspect(work/'source.pdf',2);assert report['source']['orderedText']==['中文测试','']
 baseline=[]
 def visitor(text,cm,tm,font,size):
  if text.strip()=='中文测试':baseline.append(((tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,80-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72))
 PdfReader(work/'source.pdf').pages[0].extract_text(visitor_text=visitor);assert len(baseline)==1 and max(abs(v-t)for v,t in zip(baseline[0],(41,46)))<1e-10;report['independentTextBaselineMm']=baseline
 # Existing object edits keep axis local while moving bounds and changing opacity.
 first_id=int(E.fromstring(parts(source)['Doc_0/Pages/Page_0/Content.xml']).find('.//'+q+'PathObject').attrib['ID'])
 object_plan=plan('object-plan',{'modificationDate':'2026-10-29','operations':[{'action':'transform-object','page':1,'object':first_id,'matrix':[1,0,0,1,5,25]},{'action':'set-appearance','page':1,'object':first_id,'alpha':128}]})
 run(['edit-ofd',object_plan,work/'object-edited.ofd',source]);pdf(work/'object-edited.ofd',work/'object-edited.pdf');run(['render',work/'object-edited.ofd',1,400,320,work/'object-edited-native.png'])
 moved=Image.open(work/'object-edited-native.png').convert('RGB');continuous=[]
 for sx in range(8):continuous.append(fraction_rgb(F(2*((12*4)*8+sx)+1,64),0))
 target=rounded(tuple(sum(v[c]*F(128,255)+255*F(127,255)for v in continuous)/8 for c in range(3)))
 assert moved.getpixel((22*4,32*4))==target and moved.getpixel((17*4,10*4))==(255,255,255)
 report['objectTranslationAndOpacityFraction']={'paintedRGB':target,'oldLocationWhite':True,'nativePassed':True}
 edit=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,65,65]}]})
 for name in ['edited','repeat-edited']:run(['edit-ofd',edit,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=inspect(work/'edited.pdf',3)
 run(['merge-ofd',work/'merged.ofd',source,source]);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=inspect(work/'merged.pdf',4)
 run(['merge-ofd',work/'mixed.ofd',source,a.test_assets.resolve()/'precision-source.ofd']);pdf(work/'mixed.ofd',work/'mixed.pdf');report['mixed']=inspect(work/'mixed.pdf',6)
 mixed=PdfReader(work/'mixed.pdf',strict=True);payloads=[v for key in mixed.attachments for v in mixed.attachments[key]];assert sorted(payloads)==sorted([b'',b'Precision owned payload']);assert mixed.named_destinations and mixed.get_destination_page_number(mixed.named_destinations['Precision End'])==5
 detached=work/'mixed-attachments';detached.mkdir();run(['pdfdetach','-saveall','-o',detached,work/'mixed.pdf'],external=True);assert sorted(f.read_bytes()for f in detached.iterdir())==sorted(payloads)
 run(['render',work/'mixed.ofd',1,400,320,work/'mixed-1-native.png']);run(['render',work/'mixed.ofd',3,480,450,work/'mixed-3-native.png']);run(['render',a.test_assets.resolve()/'precision-source.ofd',1,480,450,work/'precision-source-native.png']);assert Image.open(work/'mixed-3-native.png').tobytes()==Image.open(work/'precision-source-native.png').tobytes();report['mixedAttachmentsRoundTripped']=True

 # Selected whole-file source/edited/merged render, independent PDF backends retained.
 for name,sizes in [('source',[(400,320)]*2),('edited',[(400,320),(320,400),(260,260)]),('merged',[(400,320)]*4)]:
  for page,(width,height)in enumerate(sizes,1):
   run(['render',work/(name+'.ofd'),page,width,height,work/f'{name}-{page}-native.png'])
   if name=='source':
    for backend in ['pdftocairo','pdftoppm']:run([backend,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',width,'-scale-to-y',height,work/(name+'.pdf'),work/f'{name}-{page}-{backend}'],external=True)
    for backend in ['native','pdftocairo','pdftoppm']:assert Image.open(work/f'{name}-{page}-{backend}.png').size==(width,height)
 # Exact whole-buffer composition controls retain the original sample lattice.
 original1=Image.open(work/'source-1-native.png').convert('RGB');original2=Image.open(work/'source-2-native.png').convert('RGB')
 assert original1.tobytes()==Image.open(work/'edited-1-native.png').tobytes()
 assert original1.tobytes()==Image.open(work/'defaults-native.png').tobytes()
 assert original1.tobytes()==Image.open(work/'mixed-1-native.png').tobytes()
 assert original1.transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(work/'edited-2-native.png').tobytes()
 assert original2.crop((20,20,280,280)).tobytes()==Image.open(work/'edited-3-native.png').tobytes()
 for page in range(1,5):assert Image.open(work/f'merged-{page}-native.png').tobytes()==(original1 if page%2 else original2).tobytes()
 report['exactCompositionBuffers']={'sourceRepeat':True,'quarterTurn':True,'crop':True,'mergedFourPages':True}
 # Independent sample lattice + rational interpolation. First4rectangles are un-stroked.
 rows=[]
 for extend in range(4):
  for localpixel in [8,30,48,72]:
   pixelx=(5+extend*23)*4+localpixel;pixely=10*4
   values=[]
   for sx in range(8):values.append(fraction_rgb(F(2*(localpixel*8+sx)+1,64),extend))
   wanted=rounded(tuple(sum(v[c]for v in values)/8 for c in range(3)))
   for backend in ['native','pdftocairo','pdftoppm']:
    actual=Image.open(work/f'source-1-{backend}.png').convert('RGB').getpixel((pixelx,pixely));error=max(abs(v-t)for v,t in zip(actual,wanted));rows.append({'extend':extend,'pixel':[pixelx,pixely],'backend':backend,'expectedRGB':wanted,'actualRGB':actual,'tolerance':0,'maxChannelError':error,'passed':error==0})
    if backend=='native':assert error==0,rows[-1]
 report['fractionCentreRows']=rows;report['strictCentrePassed']=all(r['passed']for r in rows)
 # Finite opacity/hole control in the second page (one operation over opaque white).
 clipped=Image.open(work/'source-2-native.png').convert('RGB');opacity=F(127*187,65025)
 target=rounded(tuple(F(c)*opacity+255*(1-opacity)for c in (20,160,80)))
 assert clipped.getpixel((64*4,49*4))==target and clipped.getpixel((70*4,55*4))==(255,255,255)
 report['clipOpacityFraction']={'paintedRGB':target,'holeRGB':[255,255,255],'nativePassed':True}
 # The nonuniform/sheared case is independently integrated in original local coordinates.
 native=Image.open(work/'source-2-native.png').convert('RGB');coords=(100,100);channel=[]
 for sy in range(8):
  for sx in range(8):
   wx=F(2*(coords[0]*8+sx)+1,64)-10;wy=F(2*(coords[1]*8+sy)+1,64)-10;lx=(wx-F(1,2)*wy)/F(3,4);channel.append(fraction_rgb(lx,3))
 expected=rounded(tuple(sum(v[c]for v in channel)/64 for c in range(3)));assert native.getpixel(coords)==expected;report['shearInverseFractionPixel']={'pixel':coords,'expectedRGB':expected,'actualRGB':native.getpixel(coords),'passed':True}
 # Real malformed owned inputs: no partial PDF/PNG on CLI errors.
 original=parts(source);part='Doc_0/Pages/Page_0/Content.xml'
 for kind in ['repeat','mapunit','third-stop','varying-alpha','missing-color','bad-position','coincident','foreign','rgb16','wrong-kind','huge-xml']:
  bad=dict(original);page=E.fromstring(bad[part]);axis=page.find('.//'+q+'AxialShd');stop=axis.find(q+'Segment');color=stop.find(q+'Color')
  if kind=='repeat':axis.set('MapType','Repeat')
  if kind=='mapunit':axis.set('MapUnit','10')
  if kind=='third-stop':axis.append(E.fromstring(E.tostring(stop)))
  if kind=='varying-alpha':color.set('Alpha','128')
  if kind=='missing-color':stop.remove(color)
  if kind=='bad-position':stop.set('Position','.5')
  if kind=='coincident':axis.set('EndPoint',axis.attrib['StartPoint'])
  if kind=='foreign':axis.set('{urn:foreign}Extend','3')
  if kind=='wrong-kind':color.set('ColorSpace',next(E.fromstring(b).find('.//'+q+'Font').attrib['ID']for n,b in original.items()if n.endswith('.xml')and E.fromstring(b).find('.//'+q+'Font')is not None))
  if kind=='rgb16':
   color.set('ColorSpace','900000');doc=E.fromstring(bad['Doc_0/Document.xml']);doc.find(q+'CommonData/'+q+'MaxUnitID').text='900000';E.SubElement(doc.find(q+'CommonData'),q+'DocumentRes').text='Bad.xml';bad['Doc_0/Document.xml']=E.tostring(doc);res=E.Element(q+'Res');group=E.SubElement(res,q+'ColorSpaces');E.SubElement(group,q+'ColorSpace',{'ID':'900000','Type':'RGB','BitsPerComponent':'16'});bad['Doc_0/Bad.xml']=E.tostring(res)
  if kind=='huge-xml':axis.set('MapType','x'*8193)
  bad[part]=E.tostring(page);file=work/(kind+'.ofd');save(bad,file)
  for command in [['convert-pdf',file,work/(kind+'.pdf')],['render',file,1,400,320,work/(kind+'.png')],['inspect-paints',file]]:run(command,1)
  assert not(work/(kind+'.pdf')).exists()and not(work/(kind+'.png')).exists()
  if kind in ['rgb16','wrong-kind']:run(['merge-ofd',work/(kind+'-merged.ofd'),file],1);assert not(work/(kind+'-merged.ofd')).exists()
 # Source CJK is retained through real font data and Unicode, not an all-page bitmap.
 reader=PdfReader(work/'source.pdf');assert reader.pages[0].get('/Resources').get('/Font')and reader.pages[0].extract_text()=='中文测试'
 report.update(finiteFunctionalAcceptancePassed=True,passed=report['strictCentrePassed'],fullLibraryVisualAcceptancePassed=False)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Axial functional:',report.get('finiteFunctionalAcceptancePassed'),'strict centres:',report.get('strictCentrePassed'),len(report['checks']),'calls')
raise SystemExit(0 if report['passed']else 1)
