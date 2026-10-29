#!/usr/bin/env python3
"""Packaged high precision source-over and instance wrapper style acceptance."""
import argparse,copy,json,os,pathlib,shutil,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1])
report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'materializations':{},'pixels':[],'originalLegacyReferencesUnmodified':True}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def plan(name,value):f=work/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
line_names=['LineWidth','Cap','Join','DashPattern','DashOffset','MiterLimit'];defaults={'LineWidth':'0.353','Cap':'Butt','Join':'Miter','DashPattern':'','DashOffset':'0','MiterLimit':'3.528'}
def materialize(source,target):
 data=parts(source);roots={n:E.fromstring(b)for n,b in data.items()if n.endswith('.xml')};doc=roots['Doc_0/Document.xml'];common=doc.find(q+'CommonData');default_cs=common.find(q+'DefaultCS');default_cs=None if default_cs is None else int(default_cs.text)
 resources={int(e.attrib['ID']):e for x in roots.values()if x.tag==q+'Res'for g in x for e in g};units={k:v for k,v in resources.items()if v.tag==q+'CompositeGraphicUnit'};resource_roots=[(n,x)for n,x in roots.items()if x.tag==q+'Res'];owner={id(e):n for n,x in resource_roots for g in x for e in g}
 highest=max(int(e.attrib['ID'])for x in roots.values()for e in x.iter()if'ID'in e.attrib and e.attrib['ID'].isdigit());clones=0;changed=set();snapshots=[]
 def next_id():
  nonlocal highest;highest+=1;return str(highest)
 rgb_id=next_id();name,rr=resource_roots[0];group=rr.find(q+'ColorSpaces')
 if group is None:group=E.SubElement(rr,q+'ColorSpaces')
 E.SubElement(group,q+'ColorSpace',{'ID':rgb_id,'Type':'RGB','BitsPerComponent':'8'});changed.add(name)
 def fields(item):return{**{n:item.attrib[n]for n in line_names if n in item.attrib},**{e.tag[len(q):]:e for e in item if e.tag in[q+'FillColor',q+'StrokeColor']}}
 def chain(number):
  result={};seen=set()
  while number is not None:
   assert number not in seen and len(seen)<128;seen.add(number);item=resources[number];assert item.tag==q+'DrawParam'
   for k,v in fields(item).items():result.setdefault(k,v)
   number=int(item.attrib['Relative'])if'Relative'in item.attrib else None
  return result
 def color(item,text,stroke):
  if item is None:return[0,0,0,255 if(text and not stroke)or(not text and stroke)else 0]
  sid=int(item.attrib['ColorSpace'])if'ColorSpace'in item.attrib else default_cs;space=resources[sid]if sid is not None else E.Element(q+'ColorSpace',{'Type':'RGB','BitsPerComponent':'8'});assert space.attrib.get('Profile')is None;kind=space.attrib['Type'];count={'GRAY':1,'RGB':3}[kind];bits=int(space.attrib.get('BitsPerComponent','8'));maximum=(1<<bits)-1
  if'Value'in item.attrib:values=[int(t[1:],16)if t.startswith('#')else int(t)for t in item.attrib['Value'].split()]
  elif'Index'in item.attrib:values=list(map(int,list(space.find(q+'Palette'))[int(item.attrib['Index'])].text.split()))
  else:values=[0]*count
  assert len(values)==count and all(0<=v<=maximum for v in values)
  values=[(2*v*255+maximum)//(2*maximum)for v in values]
  if kind=='GRAY':values*=3
  return values+[int(item.attrib.get('Alpha','255'))]
 def apply(item,layer):
  kind=item.tag[len(q):]
  if kind=='ImageObject':return # Pens do not tint images; retain harmless unused PDF color operators.
  own=chain(int(item.attrib['DrawParam']))if'DrawParam'in item.attrib else{};resolved={**layer,**own,**fields(item)};item.attrib.pop('DrawParam',None)
  for n in(line_names if kind=='PathObject'else['LineWidth']):item.set(n,resolved.get(n,defaults[n]))
  for n in['FillColor','StrokeColor']:
   rgba=color(resolved.get(n),kind=='TextObject',n=='StrokeColor')
   for old in list(item.findall(q+n)):item.remove(old)
   E.SubElement(item,q+n,{'Value':' '.join(map(str,rgba[:3])),'ColorSpace':rgb_id,'Alpha':str(rgba[3])})
  snapshots.append({'kind':kind,'sourceLayerFields':list(layer),'explicitLineWidth':item.attrib['LineWidth']})
 for name,page in roots.items():
  if page.tag!=q+'Page':continue
  content=page.find(q+'Content')
  if content is None:continue
  for layer in content:
   inherited=chain(int(layer.attrib['DrawParam']))if'DrawParam'in layer.attrib else{}
   for graphic in list(layer.iter()):
    if graphic.tag==q+'CompositeObject':
     original=units[int(graphic.attrib['ResourceID'])];unit=copy.deepcopy(original);part=owner[id(original)]
     for e in unit.iter():
      if'ID'in e.attrib:e.set('ID',next_id())
     wrapper={**inherited,**(chain(int(graphic.attrib['DrawParam']))if'DrawParam'in graphic.attrib else{}),**fields(graphic)}
     for e in list(unit.iter()):
      if e.tag in[q+'PathObject',q+'TextObject',q+'ImageObject']:apply(e,wrapper)
     roots[part].find(q+'CompositeGraphicUnits').append(unit);graphic.set('ResourceID',unit.attrib['ID']);changed.add(part);clones+=1
    elif graphic.tag in[q+'PathObject',q+'TextObject',q+'ImageObject']:apply(graphic,inherited)
  changed.add(name)
 common.find(q+'MaxUnitID').text=str(highest);changed.add('Doc_0/Document.xml')
 for name in changed:data[name]=E.tostring(roots[name])
 save(data,target);return{'independentPerHostVectorClones':clones,'explicitPrimitiveStyles':len(snapshots),'lineAndColorFieldsComputedFromRawXML':True,'keepsLayerReferencesForUnusedImagePdfOperators':True,'notAnIndependentFullRenderer':True}

def exact(rgb,layers):
 out=list(map(F,[255,255,255]))
 for ca,oa in layers:
  alpha=F(ca*oa,65025);out=[F(v)*alpha+dst*(1-alpha)for v,dst in zip(rgb,out)]
 return tuple((2*v.numerator+v.denominator)//(2*v.denominator)for v in out)
def verify(file,ofd):
 reader=PdfReader(file,strict=True);data=parts(ofd);doc=E.fromstring(data['Doc_0/Document.xml']);assert len(reader.pages)==len(doc.find(q+'Pages'));payloads=[p for n in reader.attachments for p in reader.attachments[n]]
 assert sorted(payloads)==sorted([b'',b'Precision owned payload']*(2 if len(reader.pages)==8 else 1))
 dest=work/(file.stem+'-attachments');dest.mkdir();run(['pdfdetach','-saveall','-o',dest,file],external=True);assert sorted(p.read_bytes()for p in dest.iterdir())==sorted(payloads)
 text=[p.extract_text()for p in reader.pages];assert text[0].count('中文测试')==3
 dests=reader.named_destinations;assert dests
 return{'pages':len(reader.pages),'orderedText':text,'attachmentPayloadsVerified':len(payloads),'namedDestinations':list(dests)}
try:
 run(['create-precision-sample'],1)
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 for name,args in [('simple',[]),('source',[font])]:
  run(['create-precision-sample',work/(name+'.ofd'),*args]);run(['create-precision-sample',work/(name+'.ofd'),*args],1);pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 run(['create-precision-sample',work/'no-font.ofd',work/'absent.otf'],1);assert not(work/'no-font.ofd').exists()
 view=json.loads(run(['inspect-styles',work/'source.ofd']).stdout);body=[v for v in view['Objects']if v['Page']==1 and not v['IsTemplate']and not v['IsAnnotation']];assert len(body)==12
 assert [v['style']['LineWidth']for v in body[:4]]==[1.1,1.1,.7,.3]
 assert body[0]['style']['Fill']=={'Red':20,'Green':160,'Blue':80,'Alpha':200}and body[1]['style']['Fill']=={'Red':0,'Green':0,'Blue':255,'Alpha':128}
 assert body[0]['style']['Cap']=='Square'and body[0]['style']['DashPattern']==[]and body[6]['style']['LineWidth']==.9
 report['source']=verify(work/'source.pdf',work/'source.ofd')
 positions=[]
 for page,wanted in zip(PdfReader(work/'source.pdf',strict=True).pages,[[(39,120),(39,30),(109,75)],[(35,39)],[],[]]):
  observed=[]
  def visitor(text,cm,tm,font,size):
   if text.strip()=='中文测试':observed.append(((tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,150-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72))
  page.extract_text(visitor_text=visitor);assert len(observed)==len(wanted),(observed,wanted)
  for actual,expected in zip(observed,wanted):assert max(abs(v-w)for v,w in zip(actual,expected))<1e-10,(actual,expected)
  positions.append(observed)
 report['independentPdfBaselineMm']=positions

 editplan=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[20,5,65,115]}]})
 for name in ['edited','repeat-edited']:run(['edit-ofd',editplan,work/(name+'.ofd'),work/'source.ofd'])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=verify(work/'edited.pdf',work/'edited.ofd');assert report['edited']['pages']==5
 data=parts(work/'source.ofd');second=dict(data)
 for n,b in second.items():
  if not n.endswith('.xml'):continue
  x=E.fromstring(b)
  for e in x.iter():
   if e.tag==q+'Attachment':e.set('ID',e.attrib['ID']+'-second')
   if e.tag==q+'Bookmark'and'Name'in e.attrib:e.set('Name',e.attrib['Name']+'-second')
   if e.tag==q+'Bookmark'and'Name'not in e.attrib and e.text:e.text+='-second'
  second[n]=E.tostring(x)
 save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',work/'source.ofd',work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=verify(work/'merged.pdf',work/'merged.ofd');assert report['merged']['pages']==8
 # Raw XML field resolver writes explicit styles per wrapper host. Not a second renderer.
 for name,sizes in [('source',[(480,450)]*4),('edited',[(480,450),(450,480),(195,345),(480,450),(480,450)]),('merged',[(480,450)]*8)]:
  report['materializations'][name]=materialize(work/(name+'.ofd'),work/(name+'-explicit.ofd'));pdf(work/(name+'-explicit.ofd'),work/(name+'-explicit.pdf'));assert(work/(name+'.pdf')).read_bytes()==(work/(name+'-explicit.pdf')).read_bytes()
  for page,(width,height)in enumerate(sizes,1):
   run(['render',work/(name+'.ofd'),page,width,height,work/f'{name}-{page}-native.png']);run(['render',work/(name+'-explicit.ofd'),page,width,height,work/f'{name}-explicit-{page}-native.png'])
   assert Image.open(work/f'{name}-{page}-native.png').tobytes()==Image.open(work/f'{name}-explicit-{page}-native.png').tobytes()
   if name=='source':
    for tool in ['pdftocairo','pdftoppm']:run([tool,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',width,'-scale-to-y',height,work/(name+'.pdf'),work/f'{name}-{page}-{tool}'],external=True)
   report['pixels'].append({'document':name,'page':page,'explicitStylesNativeExact':True,'explicitStylesPdfExact':True,'notIndependentGeometryOracle':True})
 # Exact independent Fraction centre targets in the declared RGB source-over model.
 targets={1:[(14,14,exact((20,160,80),[(200,128)])),(29,14,exact((0,0,255),[(128,255)])),(44,14,exact((20,160,80),[(200,255)])),(84,59,exact((80,40,200),[(255,128)])),(18,29,exact((20,160,80),[(200,128)])),(14,104,exact((20,160,80),[(200,128)]))],3:[(14,14,exact((0,0,0),[(255,1)]*65))],4:[(14,14,exact((20,160,80),[(255,128)]*2))]}
 rows=[]
 for page,points in targets.items():
  for backend in ['native','pdftocairo','pdftoppm']:
   image=Image.open(work/f'source-{page}-{backend}.png').convert('RGB')
   for x,y,wanted in points:
    actual=image.getpixel((x*3,y*3));error=max(abs(v-w)for v,w in zip(actual,wanted));row={'page':page,'backend':backend,'pointMm':[x,y],'expectedRGB':wanted,'actualRGB':actual,'maxChannelError':error,'tolerance':0,'passed':error==0};rows.append(row)
    if backend=='native':assert error==0,row
 report['exactFractionCentreRows']=rows;report['exactCentreGatePassed']=all(v['passed']for v in rows)
 # Exact separate PDF alpha factors; image intrinsic alpha is only in its soft mask.
 states=[];images=[]
 def walk(resources):
  for ref in resources.get('/ExtGState',{}).values():
   gs=ref.get_object();states.append((float(gs.get('/ca',1)),float(gs.get('/CA',1))))
  for ref in resources.get('/XObject',{}).values():
   obj=ref.get_object()
   if obj.get('/Subtype')=='/Form':walk(obj['/Resources'])
   if obj.get('/Subtype')=='/Image'and'/SMask'in obj:images.append(obj['/SMask'].get_data())
 for page in PdfReader(work/'source.pdf',strict=True).pages:walk(page['/Resources'])
 for value in [F(25600,65025),F(128,255),F(1,255)]:assert any(abs(fill-float(value))<1e-15 for fill,stroke in states),value
 assert any(bytes([200,255])==v for v in images);report['pdfAlphaProductOperands']=states;report['imageIntrinsicMaskOnlyOnce']=True
 # Hidden second instance cannot reuse a previously admitted wrapper closure.
 pagepart='Doc_0/Pages/Page_0/Content.xml';raw=data[pagepart]
 for kind in ['group-alpha','direct-paint','missing-pen','bad-dash','foreign-line','hidden-missing','cycle','wrong-kind']:
  bad=dict(data);x=E.fromstring(raw);wrapper=list(x.iter(q+'CompositeObject'))[1]
  if kind=='group-alpha':wrapper.set('Alpha','128')
  elif kind=='direct-paint':E.SubElement(wrapper,q+'FillColor',{'Value':'1 2 3'})
  elif kind=='bad-dash':wrapper.set('DashPattern',' '.join(['1']*257))
  elif kind=='foreign-line':wrapper.set('{urn:foreign}LineWidth','1')
  elif kind in ['cycle','wrong-kind']:
   penid=wrapper.attrib['DrawParam'];respart=next(n for n,b in bad.items()if n.endswith('.xml')and any(e.attrib.get('ID')==penid for e in E.fromstring(b).iter(q+'DrawParam')));res=E.fromstring(bad[respart]);pen=next(e for e in res.iter(q+'DrawParam')if e.attrib['ID']==penid);pen.set('Relative',penid if kind=='cycle'else next(e.attrib['ID']for n,b in bad.items()if n.endswith('.xml')for e in E.fromstring(b).iter()if e.tag in [q+'MultiMedia',q+'Font']));bad[respart]=E.tostring(res)
  else:
   wrapper.set('DrawParam','999999')
   if kind=='hidden-missing':wrapper.set('Visible','false')
  bad[pagepart]=E.tostring(x);file=work/(kind+'.ofd');save(bad,file)
  for command in [['convert-pdf',file,work/(kind+'.pdf'),'--flatten-annotations','--embed-attachments'],['render',file,1,480,450,work/(kind+'.png')],['inspect-styles',file]]:run(command,1)
  assert not(work/(kind+'.pdf')).exists()and not(work/(kind+'.png')).exists()
 run(['render',work/'source.ofd',1,1025,1024,work/'over-budget.png'],1);assert not(work/'over-budget.png').exists()
 run(['convert-pdf',work/'source.ofd',work/'no-consent.pdf'],1);assert not(work/'no-consent.pdf').exists()
 report.update(finiteFunctionalAcceptancePassed=True,passed=report['exactCentreGatePassed'],fullLibraryVisualAcceptancePassed=False)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Precision functional:',report.get('finiteFunctionalAcceptancePassed'),'strict centre gate:',report.get('exactCentreGatePassed'),len(report['checks']),'calls; full library visual:false')
raise SystemExit(0 if report['passed'] else 1)
