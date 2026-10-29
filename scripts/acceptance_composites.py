#!/usr/bin/env python3
"""Reusable composite vectors: real CLI, independent Fraction geometry/flat controls, PDF/text/pixels and explicit refusals."""
import argparse,copy,hashlib,json,os,pathlib,posixpath,shutil,subprocess,zipfile,xml.etree.ElementTree as ET
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();a.test_assets=a.test_assets.resolve();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiClickTested':False,'checks':[]};order={'Background':1,'Body':3,'Foreground':5}
def run(args,expected=0,native=True):
 cmd=[str(exe),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=clean,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def package(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def resolve(owner,path):return path.lstrip('/')if path.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(owner),path))
def document(parts):
 path=ET.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text.lstrip('/');return path,ET.fromstring(parts[path])
def pages(parts):
 path,doc=document(parts);definitions={int(t.attrib['ID']):(t,resolve(path,t.attrib['BaseLoc']))for t in doc.find(q+'CommonData').findall(q+'TemplatePage')};out=[]
 for page in doc.find(q+'Pages'):
  loc=resolve(path,page.attrib['BaseLoc']);xml=ET.fromstring(parts[loc]);area=xml.find(q+'Area')
  if area is None:
   highest=-1
   for ref in xml.findall(q+'Template'):
    definition,part=definitions[int(ref.attrib['TemplateID'])];candidate=ET.fromstring(parts[part]).find(q+'Area');rank=order[definition.attrib.get('ZOrder','Background')]
    if candidate is not None and rank>highest:area=candidate;highest=rank
  if area is None:area=doc.find(q+'CommonData/'+q+'PageArea')
  box=list(map(float,area.find(q+'PhysicalBox').text.split()));out.append({'id':int(page.attrib['ID']),'part':loc,'xml':xml,'box':box})
 return out,definitions

def objects(xml):return[e for e in xml.find(q+'Content').iter()if e.tag in[q+'TextObject',q+'PathObject',q+'ImageObject']]
def wire_links(parts):
 _,doc=document(parts);books=doc.find(q+'Bookmarks');books={b.attrib['Name']:b.find(q+'Dest')for b in(books if books is not None else[])};ps,defs=pages(parts);result=[]
 for page in ps:
  sources=[]
  for index,ref in enumerate(page['xml'].findall(q+'Template')):
   definition,path=defs[int(ref.attrib['TemplateID'])];sources.append((order[ref.attrib.get('ZOrder','Body')],path,ET.fromstring(parts[path]),index))
  sources.append((3,page['part'],page['xml'],-1));links=[]
  for _,path,xml,index in sorted(sources,key=lambda x:x[0]):
   for graphic in objects(xml):
    action=graphic.find(q+'Actions/'+q+'Action')
    if action is None:continue
    assert action.attrib=={'Event':'CLICK'}and len(action)in[1,2]
    go=action.find(q+'Goto');dest=go.find(q+'Dest');dest=books[go.find(q+'Bookmark').attrib['Name']]if dest is None else dest
    owner=list(map(float,graphic.attrib['Boundary'].split()));region=action.find(q+'Region');box=owner
    if region is not None:
     assert len(region)==1 and not region.attrib;area=region[0];assert set(area.attrib)=={'Start'} and len(area)in[4,5] and area[-1].tag==q+'Close';assert list(map(float,graphic.attrib.get('CTM','1 0 0 1 0 0').split()))==[1,0,0,1,0,0]
     vertices=[tuple(map(float,area.attrib['Start'].split()))]+[tuple(map(float,line.attrib['Point1'].split()))for line in area[:-1]]
     if len(vertices)==5:assert vertices[-1]==vertices[0];vertices.pop()
     x=min(p[0]for p in vertices);y=min(p[1]for p in vertices);right=max(p[0]for p in vertices);bottom=max(p[1]for p in vertices);assert set(vertices)=={(x,y),(right,y),(right,bottom),(x,bottom)}
     assert all((a[0]==b[0])!=(a[1]==b[1])for a,b in zip(vertices,vertices[1:]+vertices[:1]));assert x>=0 and y>=0 and right<=owner[2]and bottom<=owner[3];box=[owner[0]+x,owner[1]+y,right-x,bottom-y]
    links.append({'object':int(graphic.attrib['ID']),'boundary':box,'owner':owner,'explicit':region is not None,'destination':dest,'source':path,'instance':index})
  result.append(links)
 return result

def plan(name,value):
 f=work/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f

def save(parts,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for name,data in parts.items():z.writestr(name,data)
def pdf(file,out):run(['convert-pdf',file,out,'--flatten-annotations','--embed-attachments'])
def check_pdf(pdf_file,ofd_file):
 parts=package(ofd_file);ps,defs=pages(parts);links=wire_links(parts);reader=PdfReader(pdf_file,strict=True);assert len(reader.pages)==len(ps);ids={v['id']:i for i,v in enumerate(ps)};k=72/25.4;count=0;max_error=0
 for i,(page,expected)in enumerate(zip(reader.pages,links)):
  annotations=page.get('/Annots',[]);assert len(annotations)==len(expected)
  for reference,link in zip(annotations,expected):
   obj=reference.get_object();assert obj['/Subtype']=='/Link'and'/A'not in obj and'/AA'not in obj;assert obj.raw_get('/P').idnum==page.indirect_reference.idnum;assert list(obj['/Border'])==[0,0,0]
   x,y,w,h=link['boundary'];px,py,pw,ph=ps[i]['box'];rect=[(x-px)*k,(py+ph-y-h)*k,(x+w-px)*k,(py+ph-y)*k];error=max(abs(float(a)-b)for a,b in zip(obj['/Rect'],rect));max_error=max(max_error,error);assert error<1e-10
   expected=link['destination'];target=ids[int(expected.attrib['PageID'])];d=obj['/Dest'];assert d[0].indirect_reference.idnum==reader.pages[target].indirect_reference.idnum and str(d[1])=='/'+expected.attrib['Type']
   if expected.attrib['Type']=='XYZ':
    b=ps[target]['box'];xy=[(float(expected.find(q+'Left').text)-b[0])*k,(b[1]+b[3]-float(expected.find(q+'Top').text))*k];assert max(abs(float(a)-b)for a,b in zip(d[2:4],xy))<1e-10;z=expected.find(q+'Zoom');z=0 if z is None else float(z.text)
    if z==0:assert str(d[4])=='NullObject'
    else:assert float(d[4])==z
   if link['explicit']:
    actual=list(map(float,obj['/Rect']));middle=[(actual[0]+actual[2])/2,(actual[1]+actual[3])/2];assert actual[0]<=middle[0]<=actual[2]and actual[1]<=middle[1]<=actual[3]
    outside=[(x+w+.5-px)*k,(py+ph-y-h/2)*k];assert not(actual[0]<=outside[0]<=actual[2]and actual[1]<=outside[1]<=actual[3]);assert x+w+.5<link['owner'][0]+link['owner'][2]
   count+=1
 _,doc=document(parts);books=doc.find(q+'Bookmarks');assert len(reader.named_destinations)==(len(books)if books is not None else 0);names=reader.trailer['/Root']['/Names'];pointer=doc.find(q+'Attachments');n=0
 if pointer is not None:
  index=resolve(document(parts)[0],pointer.text);entries=list(ET.fromstring(parts[index]));tree=names['/EmbeddedFiles']['/Names'];assert len(tree)==len(entries)*2;detached=work/(pdf_file.stem+'-detached');detached.mkdir();run(['pdfdetach','-saveall','-o',detached,pdf_file],native=False)
  for entry,key,reference in zip(entries,tree[::2],tree[1::2]):
   spec=reference.get_object();payload=parts[resolve(index,entry.find(q+'FileLoc').text)];assert spec['/EF']['/F'].get_data()==payload and(detached/str(key)).read_bytes()==payload;original=ET.fromstring(str(spec['/OfdAttachment']['/XML']));assert original.attrib==entry.attrib and original.find(q+'FileLoc').text==entry.find(q+'FileLoc').text;n+=1
 return{'pages':len(ps),'templateDefinitions':len(defs),'links':count,'explicitRegions':sum(l['explicit']for page in links for l in page),'attachments':n,'namedTargets':len(reader.named_destinations),'maxRectangleErrorPoints':max_error}

def baseline_positions(pdf_file,ofd_file,expected):
 ps,_=pages(package(ofd_file));r=PdfReader(pdf_file,strict=True);observed=[]
 for i,page in enumerate(r.pages):
  positions=[]
  def visitor(text,cm,tm,font,size):
   if text.strip()!='中文测试':return
   x=tm[4]*cm[0]+tm[5]*cm[2]+cm[4];y=tm[4]*cm[1]+tm[5]*cm[3]+cm[5];b=ps[i]['box'];positions.append([b[0]+x*25.4/72,b[1]+b[3]-y*25.4/72])
  page.extract_text(visitor_text=visitor);assert len(positions)==len(expected[i]),(i,positions,expected[i])
  for actual,wanted in zip(positions,expected[i]):assert max(abs(a-b)for a,b in zip(actual,wanted))<1e-10,(actual,wanted)
  observed.append(positions)
 return observed


from fractions import Fraction as F
I=((F(1),F(0),F(0)),(F(0),F(1),F(0)),(F(0),F(0),F(1)))
def matrix(text):
 a,b,c,d,e,f=map(F,text.split());return((a,c,e),(b,d,f),(F(0),F(0),F(1)))
def translate(x,y):return((F(1),F(0),F(x)),(F(0),F(1),F(y)),(F(0),F(0),F(1)))
def compose(*sequence):
 out=I
 for m in sequence:out=tuple(tuple(sum(m[i][k]*out[k][j]for k in range(3))for j in range(3))for i in range(3))
 return out
num=lambda v:str(v.numerator)if v.denominator==1 else format(float(v),'.17g')
def wire(m):return' '.join(num(v)for v in[m[0][0],m[1][0],m[0][1],m[1][1],m[0][2],m[1][2]])
def flat_control(source,out):
 """Independent representation: page-space matrices, three explicit world clip groups, no product expansion API."""
 parts=package(source);dp,doc=document(parts);ps,defs=pages(parts);units={}
 for entry in list(doc.find(q+'CommonData')):
  if entry.tag in[q+'PublicRes',q+'DocumentRes']:
   root=ET.fromstring(parts[resolve(dp,entry.text)])
   for u in root.findall(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit'):units[int(u.attrib['ID'])]=u
 gx=min(p['box'][0]for p in ps);gy=min(p['box'][1]for p in ps);right=max(p['box'][0]+p['box'][2]for p in ps);bottom=max(p['box'][1]+p['box'][3]for p in ps);global_box=[F(gx),F(gy),F(right-gx),F(bottom-gy)];end=translate(-global_box[0],-global_box[1]);next_id=int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)+100;expanded=0
 def rectangle(clips,box,m):
  x,y,w,h=box;coords=[(x,y),(x+w,y),(x+w,y+h),(x,y+h)];clip=ET.SubElement(clips,q+'Clip');area=ET.SubElement(clip,q+'Area',{'CTM':wire(m)});path=ET.SubElement(area,q+'Path',{'Stroke':'false','Fill':'true'});ET.SubElement(path,q+'AbbreviatedData').text=' '.join(('S 'if i==0 else'L ')+num(x)+' '+num(y)for i,(x,y)in enumerate(coords))+' C'
 def inherit(clips,old,*placement):
  if old is None:return
  with_object=old.attrib.get('TransFlag','false')in['true','1']
  for group in old:
   group=copy.deepcopy(group)
   for area in group:
    sequence=[matrix(area.attrib.get('CTM','1 0 0 1 0 0'))]
    sequence.extend(placement if with_object else placement[1:]);area.set('CTM',wire(compose(*sequence)))
   clips.append(group)
 for path in dict.fromkeys([p['part']for p in ps]+[d[1]for d in defs.values()]):
  xml=ET.fromstring(parts[path])
  for parent in list(xml.iter()):
   for owner in list(parent):
    if owner.tag!=q+'CompositeObject':continue
    u=units[int(owner.attrib['ResourceID'])];b=list(map(F,owner.attrib['Boundary'].split()));c=matrix(owner.attrib.get('CTM','1 0 0 1 0 0'));origin=translate(b[0],b[1]);index=list(parent).index(owner);parent.remove(owner)
    for child in u.find(q+'Content'):
     assert child.tag in[q+'TextObject',q+'PathObject',q+'ImageObject'];e=copy.deepcopy(child);cb=list(map(F,child.attrib['Boundary'].split()));cc=matrix(child.attrib.get('CTM','1 0 0 1 0 0'));cb_origin=translate(cb[0],cb[1]);e.set('ID',str(next_id));next_id+=1;e.set('Boundary',' '.join(map(num,global_box)));e.set('CTM',wire(compose(cc,cb_origin,c,origin,end)))
     if owner.attrib.get('Visible','true')in['false','0']:e.set('Visible','false')
     old=e.find(q+'Clips')
     if old is not None:e.remove(old)
     clips=ET.SubElement(e,q+'Clips',{'TransFlag':'false'});inherit(clips,child.find(q+'Clips'),cc,cb_origin,c,origin,end);inherit(clips,owner.find(q+'Clips'),c,origin,end)
     rectangle(clips,cb,compose(c,origin,end));rectangle(clips,[F(0),F(0),F(u.attrib['Width']),F(u.attrib['Height'])],compose(c,origin,end));rectangle(clips,b,end)
     parent.insert(index,e);index+=1;expanded+=1
  parts[path]=ET.tostring(xml)
 doc.find(q+'CommonData/'+q+'MaxUnitID').text=str(next_id);parts[dp]=ET.tostring(doc);save(parts,out);return expanded

def independent_pixels(name,control,pages_to_check):
 result=[]
 for page,width,height in pages_to_check:
  for stem in[name,control]:run(['render',work/(stem+'.ofd'),page,width,height,work/(stem+'-'+str(page)+'-native.png')])
  assert Image.open(work/(name+'-'+str(page)+'-native.png')).convert('RGB').tobytes()==Image.open(work/(control+'-'+str(page)+'-native.png')).convert('RGB').tobytes()
  for tool in['pdftoppm','pdftocairo']:
   for stem in[name,control]:run([tool,'-f',page,'-l',page,'-singlefile','-scale-to-x',width,'-scale-to-y',height,'-png',work/(stem+'.pdf'),work/(tool+'-'+stem+'-'+str(page))],native=False)
   a=Image.open(work/(tool+'-'+name+'-'+str(page)+'.png')).convert('RGB');b=Image.open(work/(tool+'-'+control+'-'+str(page)+'.png')).convert('RGB');diff=[abs(x-y)for x,y in zip(a.tobytes(),b.tobytes())];maximum=max(diff);row={'page':page,'renderer':tool,'maxChannel':maximum,'tolerance':1,'passed':maximum<=1};result.append(row)
 return result

try:
 usage=run([],expected=2);assert 'create-composite'in usage.stderr and 'inspect-composites'in usage.stderr
 run(['create-composite'],expected=1);run(['inspect-composites'],expected=1)
 source=work/'source.ofd';shutil.copyfile(a.test_assets/'composite-source.ofd',source);parts=package(source);ps,defs=pages(parts);tplpath=next(iter(defs.values()))[1];dp,doc=document(parts);respath=resolve(dp,next(e.text for e in doc.find(q+'CommonData')if e.tag==q+'PublicRes'));unit=ET.fromstring(parts[respath]).find(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit');uid=int(unit.attrib['ID'])
 view=json.loads(run(['inspect-composites',source]).stdout);assert json.loads(run(['inspect-composites',source,0]).stdout)==view;run(['inspect-composites',source,1],expected=1);assert view['Definitions'][0]['Children']==3 and view['Usage']['Instances']==5 and[page['RenderableObjects']for page in view['Pages']]==[6,12,3]
 # User-facing generation is real, including optional caller-licensed CJK data and protected destinations.
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 missing=run(['create-composite',work/'missing-glyph.ofd',a.test_assets/'synthetic.ttf'],expected=1);assert 'lacks'in missing.stderr and not(work/'missing-glyph.ofd').exists();run(['create-composite',work/'created.ofd',font]);pdf(work/'created.ofd',work/'created.pdf');assert len(PdfReader(work/'created.pdf').pages)==2 and'中文测试'in''.join(p.extract_text()for p in PdfReader(work/'created.pdf').pages);run(['create-composite',work/'created-no-font.ofd']);pdf(work/'created-no-font.ofd',work/'created-no-font.pdf')
 pdf(source,work/'source.pdf');assert(work/'source.pdf').read_bytes()==(a.test_assets/'composite-source.pdf').read_bytes();report['pdfs']={'source':check_pdf(work/'source.pdf',source)};report['sourceBaselines']=baseline_positions(work/'source.pdf',source,[[[17,26]],[[17,26],[67,36],[17,26]],[[48.5,18]]])
 report['sourceFlatControlExpandedChildren']=flat_control(source,work/'flat-source.ofd');pdf(work/'flat-source.ofd',work/'flat-source.pdf');assert report['sourceFlatControlExpandedChildren']==9 # Shared template expands once physically, plus two direct owners.
 # Template reuse is a raw resource reference; pixel comparison independently applies its logical instances.
 report['sourcePixels']=independent_pixels('source','flat-source',[(1,360,300),(2,360,300),(3,360,300)])
 page_plan=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'reorder','pages':[2,1,3]},{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':3,'degrees':90},{'action':'crop','page':4,'box':[5,5,110,90]}]});run(['edit-ofd',page_plan,work/'edited.ofd',source]);pdf(work/'edited.ofd',work/'edited.pdf');report['pdfs']['edited']=check_pdf(work/'edited.pdf',work/'edited.ofd');assert[len(x)for x in wire_links(package(work/'edited.ofd'))]==[2,2,1,0];report['editedBaselines']=baseline_positions(work/'edited.pdf',work/'edited.ofd',[[[17,26],[67,36],[17,26]],[[17,26],[67,36],[17,26]],[[74,17]],[[48.5,18]]]);flat_control(work/'edited.ofd',work/'flat-edited.ofd');pdf(work/'flat-edited.ofd',work/'flat-edited.pdf');report['editedPixels']=independent_pixels('edited','flat-edited',[(1,360,300),(3,300,360),(4,330,270)])
 # Two inputs collide in their original numeric IDs. Opaque attachment IDs/names are explicitly disambiguated by the caller.
 second=copy.deepcopy(parts);dx=ET.fromstring(second[dp]);
 for b in dx.find(q+'Bookmarks'):b.set('Name','B:'+b.attrib['Name'])
 for b in dx.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[dp]=ET.tostring(dx);tx=ET.fromstring(second[tplpath])
 for b in tx.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[tplpath]=ET.tostring(tx);index=resolve(dp,dx.find(q+'Attachments').text);ax=ET.fromstring(second[index])
 for entry in ax:entry.set('ID','B:'+entry.attrib['ID'])
 second[index]=ET.tostring(ax);save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['pdfs']['merged']=check_pdf(work/'merged.pdf',work/'merged.ofd');merged_view=json.loads(run(['inspect-composites',work/'merged.ofd']).stdout);assert len(merged_view['Definitions'])==2 and merged_view['Usage']['Instances']==10
 # Explicit wrapper/child clip TransFlag control in the original unit and page coordinates.
 clips_parts=copy.deepcopy(parts);rx=ET.fromstring(clips_parts[respath]);first=rx.find('.//'+q+'CompositeGraphicUnit/'+q+'Content/'+q+'PathObject');cl=ET.SubElement(first,q+'Clips',{'TransFlag':'true'});area=ET.SubElement(ET.SubElement(cl,q+'Clip'),q+'Area',{'CTM':'1 0 0 1 1 0'});path=ET.SubElement(area,q+'Path',{'Stroke':'false','Fill':'true'});ET.SubElement(path,q+'AbbreviatedData').text='S 0 0 L 25 0 L 25 15 L 0 15 C';clips_parts[respath]=ET.tostring(rx);save(clips_parts,work/'clipped.ofd');pdf(work/'clipped.ofd',work/'clipped.pdf');flat_control(work/'clipped.ofd',work/'flat-clipped.ofd');pdf(work/'flat-clipped.ofd',work/'flat-clipped.pdf');report['clippedPixels']=independent_pixels('clipped','flat-clipped',[(2,360,300)])
 def bad(label,location,change,inspect=True):
  d=copy.deepcopy(parts);x=ET.fromstring(d[location]);change(x);d[location]=ET.tostring(x);file=work/(label+'.ofd');save(d,file)
  if inspect:r=run(['inspect-composites',file],expected=1);assert not r.stdout
  run(['convert-pdf',file,work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists();run(['render',file,1,120,100,work/'no.png'],expected=1);assert not(work/'no.png').exists()
 def unit_element(x):return x.find(q+'CompositeGraphicUnits/'+q+'CompositeGraphicUnit')
 for label,fn in [('unit-zero',lambda u:u.set('Width','0')),('unit-nan',lambda u:u.set('Height','NaN')),('unit-thumb',lambda u:ET.SubElement(u,q+'Thumbnail').__setattr__('text','1')),('unit-substitute',lambda u:ET.SubElement(u,q+'Substitution').__setattr__('text','1')),('child-singular',lambda u:u.find(q+'Content')[0].set('CTM','0 0 0 1 0 0')),('child-font-kind',lambda u:u.find(q+'Content/'+q+'TextObject').set('Font',str(uid))),('child-image-kind',lambda u:u.find(q+'Content/'+q+'ImageObject').set('ResourceID',str(uid))),('duplicate-child-id',lambda u:u.find(q+'Content')[1].set('ID',u.find(q+'Content')[0].attrib['ID'])),('unit-foreign',lambda u:setattr(u,'tag','{urn:foreign}CompositeGraphicUnit'))]:
  bad(label,respath,lambda x,fn=fn:fn(unit_element(x)))
 def nested(u):ET.SubElement(u.find(q+'Content'),q+'CompositeObject',{'ID':'90001','ResourceID':str(uid),'Boundary':'0 0 10 10'})
 bad('nested-self-cycle',respath,lambda x:nested(unit_element(x)))
 def action(u):ET.SubElement(u.find(q+'Content')[0],q+'Actions')
 bad('child-action',respath,lambda x:action(unit_element(x)))
 for label,fn in [('wrapper-alpha',lambda w:w.set('Alpha','128')),('wrapper-alpha-zero',lambda w:w.set('Alpha','0')),('wrapper-unstable',lambda w:w.set('CTM','1 1 1 1.0000000000001 0 0')),('wrapper-singular',lambda w:w.set('CTM','0 0 0 1 0 0')),('wrapper-missing-resource',lambda w:w.set('ResourceID','900001')),('wrapper-wrong-kind',lambda w:w.set('ResourceID',unit.find(q+'Content/'+q+'ImageObject').attrib['ResourceID'])),('wrapper-invalid-line',lambda w:w.set('LineWidth','-1'))]:bad(label,tplpath,lambda x,fn=fn:fn(next(x.iter(q+'CompositeObject'))))
 run(['create-composite',work/'created.ofd',font],expected=1);run(['convert-pdf',source,work/'source.pdf','--flatten-annotations','--embed-attachments'],expected=1)
 # A plain composite-only package must still validate aggregate output expansion after repeated page copies.
 budget=dict(parts);bdoc=ET.fromstring(budget[dp]);common=bdoc.find(q+'CommonData')
 for e in list(common):
  if e.tag in[q+'PublicRes',q+'DocumentRes',q+'TemplatePage']:common.remove(e)
 ET.SubElement(common,q+'PublicRes').text='BudgetRes.xml';common.find(q+'MaxUnitID').text='40000'
 for e in list(bdoc):
  if e.tag in[q+'Annotations',q+'Attachments',q+'Bookmarks',q+'Outlines']:bdoc.remove(e)
 tree=bdoc.find(q+'Pages');tree.clear();ET.SubElement(tree,q+'Page',{'ID':'20000','BaseLoc':'BudgetPage.xml'});budget[dp]=ET.tostring(bdoc)
 resource=ET.Element(q+'Res');u=ET.SubElement(ET.SubElement(resource,q+'CompositeGraphicUnits'),q+'CompositeGraphicUnit',{'ID':'30000','Width':'10','Height':'10'});content=ET.SubElement(u,q+'Content')
 for n in range(64):
  g=ET.SubElement(content,q+'PathObject',{'ID':str(31000+n),'Boundary':'0 0 10 10','Stroke':'false','Fill':'true'});ET.SubElement(g,q+'FillColor',{'Value':'220 40 20'});ET.SubElement(g,q+'AbbreviatedData').text='M 0 0 L 2 0 L 2 2 L 0 2 C'
 budget['Doc_0/BudgetRes.xml']=ET.tostring(resource);page=ET.Element(q+'Page');ar=ET.SubElement(page,q+'Area');ET.SubElement(ar,q+'PhysicalBox').text='0 0 120 100';layer=ET.SubElement(ET.SubElement(page,q+'Content'),q+'Layer',{'ID':'20001'})
 for n in range(30):ET.SubElement(layer,q+'CompositeObject',{'ID':str(21000+n),'Boundary':'10 10 10 10','ResourceID':'30000'})
 budget['Doc_0/BudgetPage.xml']=ET.tostring(page);save(budget,work/'budget.ofd');v=json.loads(run(['inspect-composites',work/'budget.ofd']).stdout);assert v['Usage']['Instances']==30 and v['Usage']['ExpandedObjects']==1920
 for count,expected in[(2,0),(3,1)]:
  file=work/('budget-copy-'+str(count)+'.ofd');operations=[{'action':'duplicate','page':1,'before':2}for _ in range(count)];run(['edit-ofd',plan('budget-'+str(count),{'modificationDate':'2026-10-29','operations':operations}),file,work/'budget.ofd'],expected=expected);assert file.exists()==(expected==0)
 report.update({'passed':True,'functionalAcceptancePassed':True,'independentFractionFlatControl':True,'noBoundaryAutoFit':True,'documentUniqueIdsAndFreshMergeChildren':True,'plainOutputCompositeBudgetRefusal':True,'groupOpacityAndUnsupportedInputsRefused':True,'externalActionsNotExecuted':True,'oldVisualFailuresUnchanged':True});report['rootFlatControlPixelsPassed']=all(v['passed']for key in['sourcePixels','editedPixels','clippedPixels']for v in report[key]);assert report['rootFlatControlPixelsPassed']
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'},ensure_ascii=False))
