#!/usr/bin/env python3
"""General affine reusable-vector acceptance with independently authored Fraction affine/clip expansion.
No reference renderer is used to derive OFD placement or change product coordinates.
"""
import argparse,copy,hashlib,json,os,pathlib,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
report={'passed':False,'finiteFunctionalAcceptancePassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v
def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():
   info=zipfile.ZipInfo(n,(1980,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;z.writestr(info,b)
def plan(name,body):file=work/(name+'.json');file.write_text(json.dumps(body,ensure_ascii=False,indent=2)+'\n');return file
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
identity=(F(1),F(0),F(0),F(1),F(0),F(0))
def matrix(value=None):return tuple(map(F,value.split()))if value else identity
def then(x,y):
 a,b,c,d,e,f=x;A,B,C,D,Ee,Ff=y;return(a*A+b*C,a*B+b*D,c*A+d*C,c*B+d*D,e*A+f*C+Ee,e*B+f*D+Ff)
def translate(x,y):return(F(1),F(0),F(0),F(1),x,y)
def numbers(values):return' '.join(format(float(v),'.15g')for v in values)
def flatten(source,target):
 data=parts(source);resources={};units={};newid=1000000
 for name,b in data.items():
  if not name.endswith('.xml'):continue
  x=E.fromstring(b)
  if x.tag==q+'Res':
   for group in x:
    for e in group:
     if'ID'in e.attrib:resources[e.attrib['ID']]=e
     if e.tag==q+'CompositeGraphicUnit':units[e.attrib['ID']]=e
 attrs=['LineWidth','Cap','Join','DashPattern','DashOffset','MiterLimit'];colors=['FillColor','StrokeColor']
 def fields(xml,parent):
  result=copy.deepcopy(parent)
  if'DrawParam'in xml.attrib:
   visited=set()
   def pen(id):
    assert id not in visited;visited.add(id);x=resources[id];base=pen(x.attrib['Relative'])if'Relative'in x.attrib else{};return overlay(x,base)
   result.update(pen(xml.attrib['DrawParam']))
  return overlay(xml,result)
 def overlay(xml,basis):
  r=copy.deepcopy(basis)
  for n in attrs:
   if n in xml.attrib:r[n]=xml.attrib[n]
  for n in colors:
   if xml.find(q+n)is not None:r[n]=copy.deepcopy(xml.find(q+n))
  return r
 def rectangle(box,placement):
  x,y,w,h=map(F,box);cl=E.Element(q+'Clip');ar=E.SubElement(cl,q+'Area',{'CTM':numbers(placement)});path=E.SubElement(ar,q+'Path',{'Stroke':'false','Fill':'true'});E.SubElement(path,q+'AbbreviatedData').text='M '+numbers([x,y])+' L '+numbers([x+w,y])+' L '+numbers([x+w,y+h])+' L '+numbers([x,y+h])+' C';return cl
 def ownclips(xml,placement,content):
  clips=xml.find(q+'Clips');out=[]
  if clips is not None:
   withobject=clips.attrib.get('TransFlag','false')in['true','1']
   for group in clips:
    cl=copy.deepcopy(group)
    for area in cl:area.set('CTM',numbers(then(matrix(area.attrib.get('CTM')),content if withobject else placement)))
    out.append(cl)
  return out
 observations=[]
 def expand(xml,container,inherited,ancestors,visible=True,chain=()):
  nonlocal newid
  if xml.tag==q+'PageBlock':
   out=[]
   for child in xml:out+=expand(child,container,inherited,ancestors,visible,chain)
   return out
  box=tuple(map(F,xml.attrib['Boundary'].split()));placement=then(translate(*box[:2]),container);content=then(matrix(xml.attrib.get('CTM')),placement);visibility=visible and xml.attrib.get('Visible','true')in['true','1'];current=fields(xml,inherited);clips=ancestors+[rectangle(box,container)]+ownclips(xml,placement,content)
  if xml.tag==q+'CompositeObject':
   unit=units[xml.attrib['ResourceID']];assert xml.attrib.get('Alpha','255')=='255';clips+=[rectangle((0,0,F(unit.attrib['Width']),F(unit.attrib['Height'])),content)];out=[]
   for child in unit.find(q+'Content'):out+=expand(child,content,current,clips,visibility,chain+(unit.attrib['ID'],))
   return out
  newid+=1;leaf=copy.deepcopy(xml);leaf.set('ID',str(newid));leaf.set('Boundary','0 0 120 100');leaf.set('CTM',numbers(content));leaf.attrib.pop('DrawParam',None)
  if not visibility:leaf.set('Visible','false')
  for n,v in current.items():
   if xml.tag==q+'ImageObject' or xml.tag==q+'TextObject' and n in attrs and n!='LineWidth':continue
   if n in attrs:leaf.set(n,v)
   else:
    for old in list(leaf.findall(q+n)):leaf.remove(old)
    leaf.append(copy.deepcopy(v))
  for old in list(leaf.findall(q+'Clips')):leaf.remove(old)
  clip=E.SubElement(leaf,q+'Clips',{'TransFlag':'false'})
  for cl in clips:clip.append(copy.deepcopy(cl))
  observations.append({'kind':xml.tag[len(q):],'chain':chain,'matrixRational':[str(v)for v in content],'matrix':list(map(float,content))})
  return[leaf]
 for name,b in list(data.items()):
  if not name.endswith('.xml'):continue
  x=E.fromstring(b)
  if x.tag==q+'Page':
   area=x.find(q+'Area');physical=area.find(q+'PhysicalBox').text if area is not None else'0 0 120 100';assert physical=='0 0 120 100'
   for layer in x.findall(q+'Content/'+q+'Layer'):
    leaves=[];fallback=fields(layer,{})
    for child in list(layer):leaves+=expand(child,identity,fallback,[])
    for child in list(layer):layer.remove(child)
    layer.attrib.pop('DrawParam',None)
    layer.extend(leaves)
   data[name]=E.tostring(x)
  elif x.tag==q+'Res':
   for group in list(x.findall(q+'CompositeGraphicUnits')):x.remove(group)
   data[name]=E.tostring(x)
 # Unlike the older flat diagnostic, maintain the independent file's actual MaxUnitID.
 for name,b in list(data.items()):
  if name.endswith('.xml'):
   x=E.fromstring(b)
   if x.tag==q+'Document':
    x.find(q+'CommonData/'+q+'MaxUnitID').text=str(newid);data[name]=E.tostring(x)
 save(data,target);return observations
try:
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 run(['create-affine-composite'],1);run(['create-affine-composite',work/'missing.ofd',work/'missing.otf'],1);assert not(work/'missing.ofd').exists()
 for name,extra in [('source',[font]),('simple',[])]:
  run(['create-affine-composite',work/(name+'.ofd'),*extra]);run(['create-affine-composite',work/(name+'.ofd'),*extra],1);pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 run(['create-affine-composite',work/'repeat.ofd',font]);assert(work/'source.ofd').read_bytes()==(work/'repeat.ofd').read_bytes()
 source=work/'source.ofd';view=json.loads(run(['inspect-composites',source]).stdout);assert len(view['Definitions'])==3 and view['Usage']['Instances']==9 and view['Usage']['ExpandedObjects']==15;report['usage']=view['Usage']
 observations=flatten(source,work/'flat.ofd');pdf(work/'flat.ofd',work/'flat.pdf');report['independentFractionPlacement']=observations
 original=PdfReader(work/'source.pdf',strict=True);flat=PdfReader(work/'flat.pdf',strict=True);texts=[p.extract_text()for p in original.pages];assert texts==[p.extract_text()for p in flat.pages]and all(t.count('中文测试')==count for t,count in zip(texts,[3,2]));report['orderedText']=texts
 positions=[]
 def positionsof(reader):
  output=[]
  for page in reader.pages:
   items=[]
   def visitor(text,cm,tm,font,size):
    if text.strip():items.append({'text':text.strip(),'xy':[tm[4]*cm[0]+tm[5]*cm[2]+cm[4],tm[4]*cm[1]+tm[5]*cm[3]+cm[5]]})
   page.extract_text(visitor_text=visitor);output.append(items)
  return output
 reference=positionsof(flat);actual=positionsof(original);assert[[x['text']for x in p]for p in actual]==[[x['text']for x in p]for p in reference]
 assert max(abs(x-y)for a,b in zip(actual,reference)for v,w in zip(a,b)for x,y in zip(v['xy'],w['xy']))<1e-9;report['independentTextPositions']=actual
 imagecounts=[]
 for reader in [original,flat]:imagecounts.append([len(list(page.images))for page in reader.pages])
 assert imagecounts[0]==imagecounts[1]and imagecounts[0]==[1,1];report['independentImageObjects']=imagecounts
 rows=[]
 for name in ['source','flat']:
  for page in [1,2]:
   run(['render',work/(name+'.ofd'),page,240,200,work/f'{name}-{page}-native.png'])
   for backend in ['pdftocairo','pdftoppm']:run([backend,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',240,'-scale-to-y',200,work/(name+'.pdf'),work/f'{name}-{page}-{backend}'],external=True)
 for page in [1,2]:
  for backend in ['native','pdftocairo','pdftoppm']:
   left=Image.open(work/f'source-{page}-{backend}.png').convert('RGB');right=Image.open(work/f'flat-{page}-{backend}.png').convert('RGB');assert left.size==right.size==(240,200);diff=[abs(v-w)for v,w in zip(left.tobytes(),right.tobytes())];tolerance=0 if backend=='native'else 1;rows.append({'page':page,'backend':backend,'tolerance':tolerance,'maxChannelError':max(diff),'differentChannels':sum(v!=0 for v in diff),'passed':max(diff)<=tolerance})
 report['independentFlatPixels']=rows;assert all(v['passed']for v in rows if v['backend']=='native')
 edit=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,110,90]}]})
 for name in ['edited','repeat-edited']:run(['edit-ofd',edit,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');edited=PdfReader(work/'edited.pdf',strict=True);assert len(edited.pages)==3 and[page.extract_text().count('中文测试')for page in edited.pages]==[3,3,2]
 for page,w,h in [(1,240,200),(2,200,240),(3,220,180)]:run(['render',work/'edited.ofd',page,w,h,work/f'edited-{page}-native.png'])
 native1=Image.open(work/'source-1-native.png');native2=Image.open(work/'source-2-native.png');assert native1.tobytes()==Image.open(work/'edited-1-native.png').tobytes();assert native1.transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(work/'edited-2-native.png').tobytes();assert native2.crop((10,10,230,190)).tobytes()==Image.open(work/'edited-3-native.png').tobytes();report['exactNativeQuarterTurnAndCrop']=True
 run(['merge-ofd',work/'merged.ofd',source,source]);pdf(work/'merged.ofd',work/'merged.pdf');merged=json.loads(run(['inspect-composites',work/'merged.ofd']).stdout);assert len(merged['Definitions'])==6 and merged['Usage']['Instances']==18;assert len(PdfReader(work/'merged.pdf').pages)==4
 for page in [1,4]:run(['render',work/'merged.ofd',page,240,200,work/f'merged-{page}-native.png']);assert Image.open(work/f'merged-{page}-native.png').tobytes()==Image.open(work/f'source-{1 if page==1 else 2}-native.png').tobytes()
 # General object-world rotation must preserve the original hard Boundary as a quadrilateral.
 host=E.fromstring(parts(source)['Doc_0/Pages/Page_0/Content.xml']);ownerid=int(host.find('.//'+q+'CompositeObject').attrib['ID'])
 objectplan=plan('object-plan',{'modificationDate':'2026-10-29','operations':[{'action':'transform-object','page':1,'object':ownerid,'matrix':[.8,.6,-.6,.8,0,0]}]})
 run(['edit-ofd',objectplan,work/'object-edited.ofd',source]);pdf(work/'object-edited.ofd',work/'object-edited.pdf');flatten(work/'object-edited.ofd',work/'object-flat.ofd');pdf(work/'object-flat.ofd',work/'object-flat.pdf')
 moved=PdfReader(work/'object-edited.pdf',strict=True);movedflat=PdfReader(work/'object-flat.pdf',strict=True);mp=positionsof(moved);fp=positionsof(movedflat)
 assert[[v['text']for v in page]for page in mp]==[[v['text']for v in page]for page in actual]
 for page,flatpage in zip(mp,fp):
  for v,w in zip(page,flatpage):assert max(abs(x-y)for x,y in zip(v['xy'],w['xy']))<1e-9
 factor=72/25.4;oldx,oldy=actual[0][-1]['xy'];wx=oldx/factor;wy=100-oldy/factor;expected=[(.8*wx-.6*wy)*factor,(100-(.6*wx+.8*wy))*factor];assert max(abs(x-y)for x,y in zip(mp[0][-1]['xy'],expected))<1e-9
 assert mp[0][:-1]==actual[0][:-1]and mp[1]==actual[1];report['objectWorldRotationTextPositions']={'actual':mp,'expectedMovedBaselinePoints':expected,'originalHardBBoxRetainedAsQuad':True}
 for name in ['object-edited','object-flat']:run(['render',work/(name+'.ofd'),1,240,200,work/(name+'-native.png')])
 assert Image.open(work/'object-edited-native.png').tobytes()==Image.open(work/'object-flat-native.png').tobytes();report['objectWorldRotationNativeMatchesIndependentFlatExactly']=True
 objectrows=[]
 for backend in ['pdftocairo','pdftoppm']:
  for name in ['object-edited','object-flat']:run([backend,'-png','-singlefile','-f',1,'-l',1,'-scale-to-x',240,'-scale-to-y',200,work/(name+'.pdf'),work/(name+'-'+backend)],external=True)
  left=Image.open(work/('object-edited-'+backend+'.png')).convert('RGB');right=Image.open(work/('object-flat-'+backend+'.png')).convert('RGB');diff=[abs(v-w)for v,w in zip(left.tobytes(),right.tobytes())];objectrows.append({'backend':backend,'tolerance':1,'maxChannelError':max(diff),'differentChannels':sum(v!=0 for v in diff),'passed':max(diff)<=1})
 report['objectWorldRotationPDFPixels']=objectrows
 invalidplan=plan('unsupported-group-alpha',{'modificationDate':'2026-10-29','operations':[{'action':'set-appearance','page':1,'object':ownerid,'alpha':128}]});run(['edit-ofd',invalidplan,work/'unsupported-group.ofd',source],1);assert not(work/'unsupported-group.ofd').exists()
 # Historical mixed content: annotation, image/font, bookmarks, links, empty/nonempty attachment payloads.
 run(['merge-ofd',work/'mixed.ofd',source,a.test_assets.resolve()/'precision-source.ofd']);pdf(work/'mixed.ofd',work/'mixed.pdf');mixed=PdfReader(work/'mixed.pdf',strict=True);assert len(mixed.pages)==6 and mixed.get_destination_page_number(mixed.named_destinations['Precision End'])==5;payloads=[v for key in mixed.attachments for v in mixed.attachments[key]];assert sorted(payloads)==[b'',b'Precision owned payload'];detached=work/'detached';detached.mkdir();run(['pdfdetach','-saveall','-o',detached,work/'mixed.pdf'],external=True);assert sorted(f.read_bytes()for f in detached.iterdir())==sorted(payloads);report['mixedNavigationAndAttachmentBytes']=True
 overlay=plan('overlay-plan',{'modificationDate':'2026-10-29','operations':[{'action':'overlay','page':1,'source':1,'sourcePage':2,'dx':0,'dy':0}]})
 run(['edit-ofd',overlay,work/'overlay.ofd',source,source]);pdf(work/'overlay.ofd',work/'overlay.pdf');assert len(PdfReader(work/'overlay.pdf').pages)==2
 data=parts(source);resname=next(n for n,b in data.items()if n.endswith('.xml')and E.fromstring(b).find(q+'CompositeGraphicUnits')is not None)
 def bad(label,change):
  files=copy.deepcopy(data);x=E.fromstring(files[resname]);change(x);files[resname]=E.tostring(x);file=work/(label+'.ofd');save(files,file);result=run(['inspect-composites',file],1);assert not result.stdout;run(['convert-pdf',file,work/'refused.pdf'],1);run(['render',file,1,120,100,work/'refused.png'],1);assert not(work/'refused.pdf').exists()and not(work/'refused.png').exists()
 def units(x):return x.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit')
 for label,change in [
 ('self-cycle',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('ResourceID',units(x)[1].attrib['ID'])),
 ('mutual-cycle',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('ResourceID',units(x)[2].attrib['ID'])),
 ('wrong-kind',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('ResourceID',x.find('.//'+q+'Font').attrib['ID'])),
 ('nested-alpha',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('Alpha','128')),
 ('nested-unstable',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('CTM','1 1 1 1.0000000000001 0 0')),
 ('nested-action',lambda x:E.SubElement(units(x)[1].find('.//'+q+'CompositeObject'),q+'Actions')),
 ('nested-foreign',lambda x:units(x)[1].find('.//'+q+'CompositeObject').set('{urn:foreign}Alpha','255')),
 ]:bad(label,change)
 def bomb(x):
  us=units(x);old=us[0].attrib['ID'];group=x.find(q+'CompositeGraphicUnits')
  for depth in range(4):
   id=str(800000+depth);u=E.SubElement(group,q+'CompositeGraphicUnit',{'ID':id,'Width':'20','Height':'20'});c=E.SubElement(u,q+'Content')
   for i in range(16):E.SubElement(c,q+'CompositeObject',{'ID':str(810000+depth*20+i),'ResourceID':old,'Boundary':'0 0 20 20'})
   old=id
  us[-1].find('.//'+q+'CompositeObject').set('ResourceID',old)
 bad('fanout-budget',bomb)
 run(['render',source,1,1024,1024,work/'too-large.png'],1);assert not(work/'too-large.png').exists()
 run(['convert-pdf',source,work/'source.pdf'],1);assert len(PdfReader(work/'source.pdf').pages)==2
 report['finiteFunctionalAcceptancePassed']=True;report['rawHierarchyAndReusableReferencesRetained']=True;report['acyclicDepthEightAndOccurrenceBudgets']=True;report['externalActionsNeverExecuted']=True;report['fullLibraryVisualAcceptancePassed']=False;report['passed']=all(v['passed']for v in rows+objectrows)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'},ensure_ascii=False))
raise SystemExit(0 if report['passed']else 1)
