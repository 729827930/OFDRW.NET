#!/usr/bin/env python3
"""Packaged style inheritance; independent per-host materialization, color math and PDF geometry."""
import argparse,copy,json,os,pathlib,shutil,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1])
report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'materializations':{},'pixels':[]}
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
     for e in list(unit.iter()):
      if e.tag in[q+'PathObject',q+'TextObject',q+'ImageObject']:apply(e,inherited)
     roots[part].find(q+'CompositeGraphicUnits').append(unit);graphic.set('ResourceID',unit.attrib['ID']);changed.add(part);clones+=1
    elif graphic.tag in[q+'PathObject',q+'TextObject',q+'ImageObject']:apply(graphic,inherited)
  changed.add(name)
 common.find(q+'MaxUnitID').text=str(highest);changed.add('Doc_0/Document.xml')
 for name in changed:data[name]=E.tostring(roots[name])
 save(data,target);return{'independentPerHostVectorClones':clones,'explicitPrimitiveStyles':len(snapshots),'lineAndColorFieldsComputedFromRawXML':True,'keepsLayerReferencesForUnusedImagePdfOperators':True,'notAnIndependentFullRenderer':True}
def verify(pdf_file,ofd_file):
 r=PdfReader(pdf_file,strict=True);data=parts(ofd_file);doc=E.fromstring(data['Doc_0/Document.xml']);assert len(r.pages)==len(doc.find(q+'Pages'));attached=[b for n in r.attachments for b in r.attachments[n]]
 if doc.find(q+'Attachments')is not None:
  assert len(attached)in[2,4]and sorted(attached)==sorted([b'',b'Style owned payload']*(len(attached)//2));folder=work/(pdf_file.stem+'-attached');folder.mkdir();run(['pdfdetach','-saveall','-o',folder,pdf_file],external=True);assert sorted(f.read_bytes()for f in folder.iterdir())==sorted(attached)
 for page in r.pages:
  for ref in page.get('/Annots',[]):v=ref.get_object();assert v['/Subtype']=='/Link'and'/A'not in v and v['/Dest'][0].idnum in{p.indirect_reference.idnum for p in r.pages}
 return{'pages':len(r.pages),'text':[p.extract_text()for p in r.pages],'attachments':len(attached)}
try:
 assert'inspect-styles'in run([],2).stderr;run(['inspect-styles'],1);run(['create-style-sample'],1)
 for name,font in [('simple',None),('cjk',root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf')]:
  args=['create-style-sample',work/(name+'.ofd')]+([font]if font else[]);run(args);run(args,1);view=json.loads(run(['inspect-styles',work/(name+'.ofd')]).stdout);assert len(view['Objects'])in[12,15];pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 run(['create-style-sample',work/'missing.ofd',work/'missing-font'],1);assert not(work/'missing.ofd').exists()
 source=work/'source.ofd';shutil.copyfile(a.test_assets.resolve()/'style-source.ofd',source);pdf(source,work/'source.pdf');assert(work/'source.pdf').read_bytes()==(a.test_assets.resolve()/'style-source.pdf').read_bytes();report['source']=verify(work/'source.pdf',source);view=json.loads(run(['inspect-styles',source]).stdout)
 body=[v for v in view['Objects']if v['Page']==1 and not v['IsTemplate']and not v['IsAnnotation']];assert len(body)==6
 assert[body[i]['style']['LineWidth']for i in range(4)]==[1.5,1.5,.7,.4];assert body[1]['style']['Fill']=={'Red':0,'Green':0,'Blue':255,'Alpha':128};assert body[2]['style']['DashPattern']==[];assert body[0]['style']['Cap']=='Round'and body[2]['style']['Cap']=='Square';assert body[0]['style']['Fill']=={'Red':85,'Green':85,'Blue':85,'Alpha':255}
 # Actual independent PDF text origins, ordered body/template text remains searchable.
 wanted=[[(F(41),F(78)),(F(41),F(33))],[(F(32),F(41))]];positions=[]
 for i,page in enumerate(PdfReader(work/'source.pdf').pages):
  observed=[]
  def visitor(text,cm,tm,font,size):
   if text.strip()=='中文测试':observed.append(((tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,130-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72))
  page.extract_text(visitor_text=visitor);assert len(observed)==len(wanted[i])
  for actual,expected in zip(observed,wanted[i]):assert max(abs(x-float(y))for x,y in zip(actual,expected))<1e-10,(actual,expected)
  positions.append(observed)
 report['independentPdfBaselineMm']=positions
 editplan=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[20,5,65,115]}]})
 for name in['edited','repeat-edited']:run(['edit-ofd',editplan,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=verify(work/'edited.pdf',work/'edited.ofd');assert report['edited']['pages']==3
 run(['merge-ofd',work/'collision.ofd',source,source],1);assert not(work/'collision.ofd').exists();data=parts(source);second=dict(data)
 for n,b in second.items():
  if not n.endswith('.xml'):continue
  xml=E.fromstring(b)
  for e in xml.iter():
   if e.tag==q+'Attachment':e.set('ID',e.attrib['ID']+'-second')
   if e.tag==q+'Bookmark'and'Name'in e.attrib:e.set('Name',e.attrib['Name']+'-second')
   if e.tag==q+'Bookmark'and'Name'not in e.attrib and e.text:e.text+='-second'
  second[n]=E.tostring(xml)
 save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=verify(work/'merged.pdf',work/'merged.ofd');assert report['merged']['pages']==4
 for name,sizes in [('source',[(420,390)]*2),('edited',[(420,390),(390,420),(195,345)]),('merged',[(420,390)]*4)]:
  report['materializations'][name]=materialize(work/(name+'.ofd'),work/(name+'-explicit.ofd'));pdf(work/(name+'-explicit.ofd'),work/(name+'-explicit.pdf'));assert(work/(name+'.pdf')).read_bytes()==(work/(name+'-explicit.pdf')).read_bytes(),name
  for page,(width,height)in enumerate(sizes,1):
   for stem in[name,name+'-explicit']:run(['render',work/(stem+'.ofd'),page,width,height,work/f'{stem}-{page}-native.png'])
   assert Image.open(work/f'{name}-{page}-native.png').tobytes()==Image.open(work/f'{name}-explicit-{page}-native.png').tobytes()
   for tool in['pdftocairo','pdftoppm']:run([tool,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',width,'-scale-to-y',height,work/(name+'.pdf'),work/f'{name}-{page}-{tool}'],external=True)
   report['pixels'].append({'document':name,'page':page,'nativeBytesEqualIndependentExplicitStyles':True,'pdfBytesEqualIndependentExplicitStyles':True,'fullVisualPassed':False})
 # Integer white-background alpha compositing, independent of product styles.
 def over(rgb,alpha):return tuple((v*alpha+255*(255-alpha)+127)//255 for v in rgb)
 green=over((20,160,80),(200*128+127)//255);blue=over((0,0,255),128)
 centres={1:[(17,15,(85,85,85)),(42,15,blue),(67,15,(85,85,85)),(92,15,green),(17,60,(200,90,30)),(42,60,blue),(67,60,(200,90,30)),(92,60,green),(12,32,(230,30,40)),(27,32,(30,100,220)),(120,102,(150,30,170))],2:[(50,17,(200,90,30)),(50,42,blue),(50,67,(200,90,30)),(50,92,green),(33,12,(230,30,40)),(33,27,(30,100,220))]}
 colour_rows=[]
 for page,expected in centres.items():
  for backend in['native','pdftocairo','pdftoppm']:
   image=Image.open(work/f'source-{page}-{backend}.png').convert('RGB')
   for x,y,rgb in expected:
    actual=image.getpixel((x*3,y*3));error=max(abs(a-b)for a,b in zip(actual,rgb));colour_rows.append({'page':page,'backend':backend,'pointMm':[x,y],'expectedRGB':rgb,'actualRGB':actual,'maxChannelError':error,'tolerance':0,'passed':error==0})
    # Keep the original byte-projected reference/tolerance even after a numeric
    # policy repair. Record every failed row and continue malformed-input checks.
 report['independentExactColourCentreRows']=colour_rows;report['independentExactColourGatePassed']=all(row['passed']for row in colour_rows)
 report['independentOpaqueAndAlphaCentreChecks']=len(colour_rows)
 # Bad source definitions are retained as real files; no output or external action.
 doc=E.fromstring(data['Doc_0/Document.xml']);body_part='Doc_0/Pages/Page_0/Content.xml';layer=E.fromstring(data[body_part]).find(q+'Content/'+q+'Layer');dp=layer.attrib['DrawParam'];resource_part=next(n for n,b in data.items()if n.endswith('.xml')and any(e.attrib.get('ID')==dp for e in E.fromstring(b).iter(q+'DrawParam')))
 for label in['cycle','missing','wrong-kind','unknown-alpha','foreign','excess-dash','bad-palette']:
  bad=dict(data);xml=E.fromstring(bad[resource_part]);pen=next(e for e in xml.iter(q+'DrawParam')if e.attrib['ID']==dp)
  if label=='cycle':pen.set('Relative',dp)
  if label=='missing':pen.set('Relative','900001')
  if label=='wrong-kind':pen.set('Relative',next(xml.iter(q+'ColorSpace')).attrib['ID'])
  if label=='unknown-alpha':pen.set('Alpha','128')
  if label=='foreign':pen.set('{urn:unknown}LineWidth','1')
  if label=='excess-dash':pen.set('DashPattern',' '.join(['1']*257))
  if label=='bad-palette':
   for color in pen.findall(q+'StrokeColor'):color.set('Index','9999')
  bad[resource_part]=E.tostring(xml);target=work/(label+'.ofd');save(bad,target)
  for command in[['inspect-styles',target],['convert-pdf',target,work/(label+'.pdf'),'--flatten-annotations','--embed-attachments'],['render',target,1,140,130,work/(label+'.png')]]:run(command,1)
  assert not(work/(label+'.pdf')).exists()and not(work/(label+'.png')).exists()
 signed=dict(data);xml=E.fromstring(signed['OFD.xml']);E.SubElement(xml.find(q+'DocBody'),q+'Signatures').text='Signs/Signatures.xml';signed['OFD.xml']=E.tostring(xml);save(signed,work/'signed.ofd');run(['edit-ofd',editplan,work/'signed-edit.ofd',work/'signed.ofd'],1);run(['merge-ofd',work/'signed-merge.ofd',source,work/'signed.ofd'],1)
 run(['convert-pdf',source,work/'no-consent.pdf'],1);assert not(work/'no-consent.pdf').exists();protected=work/'protected.pdf';protected.write_bytes(b'owned output');run(['convert-pdf',source,protected,'--flatten-annotations','--embed-attachments'],1);assert protected.read_bytes()==b'owned output'
 report.update(passed=report['independentExactColourGatePassed'],finiteFunctionalAcceptancePassed=True,fieldPresenceAndWholeColorPreserved=True,oldVisualFailuresNotReclassified=True)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Style functional acceptance:',report.get('finiteFunctionalAcceptancePassed'),len(report['checks']),'calls; original exact-colour gate:',report.get('independentExactColourGatePassed'),'full visual acceptance remains false')
raise SystemExit(0 if report['passed'] else 1)
