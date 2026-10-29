#!/usr/bin/env python3
"""Bounded vector/appearance groups: real packaged CLI and independent structure/geometry/PDF controls."""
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
def flatten(source,target):
 data=parts(source)
 for n in data:
  if not n.endswith('.xml'):continue
  xml=E.fromstring(data[n])
  if xml.find('.//'+q+'PageBlock')is None:continue
  def visit(parent):
   for child in list(parent):
    visit(child)
    if child.tag==q+'PageBlock':
     assert set(child.attrib)=={'ID'};i=list(parent).index(child);parent.remove(child)
     for item in list(child):parent.insert(i,item);i+=1
  visit(xml);data[n]=E.tostring(xml)
 save(data,target)
def plan(name,value):f=work/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def annotations(file):
 data=parts(file);return[(n,E.fromstring(b))for n,b in data.items()if n.endswith('.xml')and E.fromstring(b).tag==q+'PageAnnot']
def groups(file):
 data=parts(file);return sum(len(E.fromstring(b).findall('.//'+q+'PageBlock'))for n,b in data.items()if n.endswith('.xml'))
def verify(pdf_file,ofd_file):
 data=parts(ofd_file);r=PdfReader(pdf_file,strict=True);doc=E.fromstring(data['Doc_0/Document.xml']);assert len(r.pages)==len(doc.find(q+'Pages'));ids=[]
 for n,b in data.items():
  if n.endswith('.xml'):
   ids +=[int(e.attrib['ID'])for e in E.fromstring(b).iter()if'ID'in e.attrib and e.tag!=q+'Attachment']
 assert len(ids)==len(set(ids));assert int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)>=max(ids)
 pointer=doc.find(q+'Attachments');expected=[b'',b'Grouped content owned payload'];actual=[]
 if pointer is not None:
  actual=[v for key in r.attachments for v in r.attachments[key]];assert sorted(actual)==sorted(expected*(len(actual)//2));assert len(actual)in[2,4]
  folder=work/(pdf_file.stem+'-detached');folder.mkdir();run(['pdfdetach','-saveall','-o',folder,pdf_file],external=True);assert sorted(f.read_bytes()for f in folder.iterdir())==sorted(actual)
 for page in r.pages:
  for ref in page.get('/Annots',[]):
   v=ref.get_object();assert v['/Subtype']=='/Link'and'/A'not in v and'/AA'not in v and v['/Dest'][0].idnum in{p.indirect_reference.idnum for p in r.pages}
 return{'pages':len(r.pages),'groupBlocks':groups(ofd_file),'annotations':sum(len(x)for _,x in annotations(ofd_file)),'attachments':len(actual),'text':[page.extract_text()for page in r.pages]}
try:
 assert'create-grouped-sample'in run([],2).stderr
 for name,font in [('cli-simple',None),('cli-cjk',root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf')]:
  target=work/(name+'.ofd');args=['create-grouped-sample',target]+([font]if font else[]);run(args);run(args,1);run(['inspect-composites',target]);run(['inspect-annots',target]);pdf(target,work/(name+'.pdf'));assert groups(target)>=6
 run(['create-grouped-sample',work/'missing.ofd',work/'missing-font'],1);assert not(work/'missing.ofd').exists()
 source=work/'source.ofd';shutil.copyfile(a.test_assets.resolve()/'grouped-source.ofd',source);pdf(source,work/'source.pdf');assert(work/'source.pdf').read_bytes()==(a.test_assets.resolve()/'grouped-source.pdf').read_bytes();report['source']=verify(work/'source.pdf',source);assert report['source']['groupBlocks']==10
 inspected=json.loads(run(['inspect-annots',source]).stdout);assert[ann['GroupBlocks']for page in inspected[0]['Pages']for ann in page['Annotations']]==[3,2,2]
 # Independent point controls: group scopes are identity. Vector wrapper CTM acts
 # on local text origin; Appearance Boundary is translated exactly once.
 wanted=[[(F(36),F(20))],[(F(50),F(41)),(F(11),F(73))]];observed=[]
 for i,page in enumerate(PdfReader(work/'source.pdf',strict=True).pages):
  points=[]
  def visitor(text,cm,tm,font,size):
   if text.strip()=='中文测试':points.append(((tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,90-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72))
  page.extract_text(visitor_text=visitor);assert len(points)==len(wanted[i]),(i,points)
  for actual,expected in zip(points,wanted[i]):assert max(abs(a-float(b))for a,b in zip(actual,expected))<1e-10,(actual,expected)
  observed.append(points)
 report['independentTextBaselinesMm']=observed
 # Editor intentionally refuses attachment/navigation documents. Derive an
 # explicit notes-only scope; the original full document stays byte unchanged.
 data=parts(source);note_data=dict(data);doc=E.fromstring(note_data['Doc_0/Document.xml'])
 for child in list(doc):
  if child.tag in[q+'Attachments',q+'Bookmarks',q+'Outlines']:doc.remove(child)
 note_data['Doc_0/Document.xml']=E.tostring(doc);notes=work/'notes-only.ofd';save(note_data,notes)
 pages=inspected[0]['Pages'];rect=pages[0]['Annotations'][0]['ID'];image=pages[0]['Annotations'][1]['ID'];text=pages[1]['Annotations'][0]['ID'];font=pages[1]['Annotations'][0]['FontID']
 ops=[{'Action':'update','Page':1,'Id':rect,'Boundary':[65,10,20,10],'Color':[30,160,90,255],'Creator':'OFDRW.NET','LastModDate':'2026-10-29','ReadOnly':False},
      {'Action':'update-image','Page':1,'Id':image,'Boundary':[65,30,20,10],'Creator':'OFDRW.NET','LastModDate':'2026-10-29','ReadOnly':False},
      {'Action':'update-text','Page':2,'Id':text,'Boundary':[10,65,40,12],'Color':[20,40,80,255],'Creator':'OFDRW.NET','LastModDate':'2026-10-29','Text':'测试中文','Font':font,'Size':4,'X':1,'Y':8,'ReadOnly':False},
      {'Action':'move','Page':1,'Id':rect,'Destination':2},{'Action':'wrap-blocks','Page':2,'Id':text,'Depth':1}]
 leaf=plan('leaf-plan',{'ModificationDate':'2026-10-29','Operations':ops})
 for name in['leaf-edited','leaf-repeated']:run(['edit-annots',leaf,work/(name+'.ofd'),notes])
 assert(work/'leaf-edited.ofd').read_bytes()==(work/'leaf-repeated.ofd').read_bytes();pdf(work/'leaf-edited.ofd',work/'leaf-edited.pdf');updated=json.loads(run(['inspect-annots',work/'leaf-edited.ofd']).stdout)[0]['Pages'];assert[ann['GroupBlocks']for page in updated for ann in page['Annotations']]==[2,3,3]
 finish=plan('unwrap-remove',{'ModificationDate':'2026-10-29','Operations':[{'Action':'unwrap-blocks','Page':2,'Id':text},{'Action':'remove','Page':2,'Id':rect}]});run(['edit-annots',finish,work/'leaf-finished.ofd',work/'leaf-edited.ofd']);pdf(work/'leaf-finished.ofd',work/'leaf-finished.pdf');assert PdfReader(work/'leaf-finished.pdf').pages[1].extract_text().split()==['中文测试','测试中文'];assert PdfReader(work/'leaf-edited.pdf').pages[1].extract_text().split()==['中文测试','测试中文']
 pageplan=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,100,80]}]})
 for name in['edited','repeat-edited']:run(['edit-ofd',pageplan,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=verify(work/'edited.pdf',work/'edited.ofd');assert report['edited']['annotations']==5
 overlay=plan('overlay-plan',{'modificationDate':'2026-10-29','operations':[{'action':'clear-navigation'},{'action':'overlay','page':1,'source':2,'sourcePage':2,'dx':0,'dy':-15,'annotationLayers':True}]});run(['edit-ofd',overlay,work/'overlay.ofd',source,notes]);pdf(work/'overlay.ofd',work/'overlay.pdf');report['overlay']=verify(work/'overlay.pdf',work/'overlay.ofd');assert report['overlay']['annotations']==4
 run(['merge-ofd',work/'collision.ofd',source,source],1);assert not(work/'collision.ofd').exists();second=dict(data)
 for n,b in second.items():
  if not n.endswith('.xml'):continue
  xml=E.fromstring(b)
  for e in xml.iter():
   if e.tag==q+'Attachment':e.set('ID',e.attrib['ID']+'-second')
   if e.tag==q+'Bookmark'and'Name'in e.attrib:e.set('Name',e.attrib['Name']+'-second')
   if e.tag==q+'Bookmark'and'Name'not in e.attrib and e.text:e.text+='-second'
  second[n]=E.tostring(xml)
 save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=verify(work/'merged.pdf',work/'merged.ofd');assert report['merged']['annotations']==6
 # Structural splice is an independent identity-container control, not a
 # full visual oracle. Also actually parse and render using two PDF backends.
 for name,sizes in [('source',[(360,270),(360,270)]),('edited',[(360,270),(270,360),(300,240)]),('overlay',[(360,270),(360,270)]),('merged',[(360,270)]*4),('leaf-edited',[(360,270),(360,270)])]:
  flatten(work/(name+'.ofd'),work/(name+'-flat.ofd'));pdf(work/(name+'-flat.ofd'),work/(name+'-flat.pdf'));assert(work/(name+'.pdf')).read_bytes()==(work/(name+'-flat.pdf')).read_bytes()
  for number,(width,height)in enumerate(sizes,1):
   for stem in[name,name+'-flat']:run(['render',work/(stem+'.ofd'),number,width,height,work/f'{stem}-{number}-native.png'])
   assert Image.open(work/f'{name}-{number}-native.png').tobytes()==Image.open(work/f'{name}-flat-{number}-native.png').tobytes()
   for tool in['pdftocairo','pdftoppm']:run([tool,'-png','-singlefile','-f',number,'-l',number,'-scale-to-x',width,'-scale-to-y',height,work/(name+'.pdf'),work/f'{name}-{number}-{tool}'],external=True)
   report['pixels'].append({'document':name,'page':number,'nativeBytesEqualIndependentGroupSplice':True,'pdfBytesEqualIndependentGroupSplice':True,'twoIndependentPdfBackendsRendered':True,'fullVisualPassed':False})
 centres=[(17,17,(20,130,70)),(17,31,(230,30,40)),(27,31,(30,100,220)),(75,15,(170,30,90)),(70,35,(230,30,40)),(80,35,(30,100,220))]
 for backend in['native','pdftocairo','pdftoppm']:
  im=Image.open(work/f'source-1-{backend}.png').convert('RGB')
  for x,y,colour in centres:assert im.getpixel((x*3,y*3))==colour,(backend,x,y,im.getpixel((x*3,y*3)),colour)
 report['independentOpaqueCentreChecks']=len(centres)*3
 # Hidden malformed records, duplicate identity, excess depth and unsupported
 # general appearances must fail before any output is published.
 for kind in['vector-alpha','annotation-ctm','annotation-extra','annotation-collision','annotation-depth','annotation-hidden']:
  bad=dict(data)
  for n,b in list(bad.items()):
   if not n.endswith('.xml'):continue
   xml=E.fromstring(b);unit=xml.find('.//'+q+'CompositeGraphicUnit');ann=next(iter(xml),None)if xml.tag==q+'PageAnnot'else None
   if kind=='vector-alpha'and unit is not None:unit.find('.//'+q+'PageBlock').set('Alpha','128')
   if ann is not None:
    group=ann.find('.//'+q+'PageBlock')
    if kind=='annotation-ctm':group.set('CTM','1 0 0 1 1 0')
    if kind=='annotation-hidden':ann.set('Visible','false');group.set('Visible','false')
    if kind=='annotation-collision':group.set('ID',ann.attrib['ID'])
    if kind=='annotation-extra':extra=E.fromstring(E.tostring(next(e for e in ann.iter()if e.tag in[q+'PathObject',q+'ImageObject',q+'TextObject'])));extra.set('ID','900001');group.append(extra)
    if kind=='annotation-depth':
     for j in range(9):child=E.Element(q+'PageBlock',{'ID':str(910000+j)});child.extend(list(group));group[:]=[child];group=child
   bad[n]=E.tostring(xml)
  target=work/(kind+'.ofd');save(bad,target)
  for cmd in[['convert-pdf',target,work/(kind+'.pdf'),'--flatten-annotations','--embed-attachments'],['render',target,1,120,90,work/(kind+'.png')]]:run(cmd,1)
  assert not(work/(kind+'.pdf')).exists()and not(work/(kind+'.png')).exists()
 for depth in[0,9]:
  badplan=plan('bad-depth-'+str(depth),{'ModificationDate':'2026-10-29','Operations':[{'Action':'wrap-blocks','Page':1,'Id':rect,'Depth':depth}]});run(['edit-annots',badplan,work/f'bad-depth-{depth}.ofd',notes],1)
 run(['edit-annots',leaf,work/'full-leaf-refused.ofd',source],1);assert not(work/'full-leaf-refused.ofd').exists();run(['convert-pdf',source,work/'no-consent.pdf'],1);assert not(work/'no-consent.pdf').exists()
 signed=dict(data);xml=E.fromstring(signed['OFD.xml']);E.SubElement(xml.find(q+'DocBody'),q+'Signatures').text='Signs/Signatures.xml';signed['OFD.xml']=E.tostring(xml);save(signed,work/'signed.ofd');run(['edit-ofd',pageplan,work/'signed-edit.ofd',work/'signed.ofd'],1);run(['merge-ofd',work/'signed-merge.ofd',source,work/'signed.ofd'],1)
 protected=work/'protected.pdf';protected.write_bytes(b'owned output');run(['convert-pdf',source,protected,'--flatten-annotations','--embed-attachments'],1);assert protected.read_bytes()==b'owned output'
 report.update(passed=True,finiteFunctionalAcceptancePassed=True,oldVisualFailuresNotReclassified=True,groupedGeneralAppearancesSupported=False)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('Grouped vector/appearance functional acceptance:',len(report['checks']),'calls; full visual acceptance remains false')
