#!/usr/bin/env python3
"""Offline published-CLI internal object links, page rebinding, independent PDF structure/body checks."""
import argparse,copy,hashlib,json,os,pathlib,posixpath,subprocess,zipfile,xml.etree.ElementTree as ET
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiClickTested':False,'checks':[]}
def run(args,expected=0,native=True):
 cmd=[str(exe),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=clean,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def package(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def resolve(owner,path):return path.lstrip('/')if path.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(owner),path))
def document(parts):
 path=ET.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text.lstrip('/');return path,ET.fromstring(parts[path])
def pages(parts):
 path,doc=document(parts);out=[]
 for page in doc.find(q+'Pages'):
  loc=resolve(path,page.attrib['BaseLoc']);xml=ET.fromstring(parts[loc]);box=list(map(float,xml.find(q+'Area/'+q+'PhysicalBox').text.split()));out.append({'id':int(page.attrib['ID']),'part':loc,'xml':xml,'box':box})
 return out
def plan(name,value):
 path=work/(name+'.json');path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
def save(parts,path):
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
  for name,data in parts.items():z.writestr(name,data)
def objects(page):return[e for e in page['xml'].find(q+'Content').iter()if e.tag in[q+'TextObject',q+'PathObject',q+'ImageObject']]
def wire_links(parts):
 _,doc=document(parts);book_elements=doc.find(q+'Bookmarks');books={b.attrib['Name']:b.find(q+'Dest')for b in (book_elements if book_elements is not None else [])};result=[]
 for page in pages(parts):
  links=[]
  for obj in objects(page):
   action=obj.find(q+'Actions/'+q+'Action')
   if action is None:continue
   assert action.attrib=={'Event':'CLICK'}and len(action)==1
   go=action.find(q+'Goto');dest=go.find(q+'Dest');dest=books[go.find(q+'Bookmark').attrib['Name']]if dest is None else dest
   links.append({'object':int(obj.attrib['ID']),'boundary':list(map(float,obj.attrib['Boundary'].split())),'dest':dest})
  result.append(links)
 return result
def pdf_check(pdf_file,ofd_file):
 parts=package(ofd_file);ps=pages(parts);links=wire_links(parts);pdf=PdfReader(pdf_file,strict=True);assert len(pdf.pages)==len(ps);ids={p['id']:i for i,p in enumerate(ps)};checked=0;k=72/25.4
 for i,(page,expected)in enumerate(zip(pdf.pages,links)):
  annotations=page.get('/Annots',[]);assert len(annotations)==len(expected)
  for ref,link in zip(annotations,expected):
   annot=ref.get_object();assert annot['/Subtype']=='/Link'and annot['/Type']=='/Annot';assert'/A'not in annot and'/AA'not in annot and'/URI'not in annot;assert list(annot['/Border'])==[0,0,0];assert annot.raw_get('/P').idnum==page.indirect_reference.idnum
   x,y,w,h=link['boundary'];px,py,pw,ph=ps[i]['box'];expected_rect=[(x-px)*k,(py+ph-y-h)*k,(x+w-px)*k,(py+ph-y)*k];assert max(abs(float(a)-b)for a,b in zip(annot['/Rect'],expected_rect))<1e-10
   d=link['dest'];target=ids[int(d.attrib['PageID'])];actual=annot['/Dest'];assert actual[0].indirect_reference.idnum==pdf.pages[target].indirect_reference.idnum;assert str(actual[1])=='/'+d.attrib['Type']
   if d.attrib['Type']=='XYZ':
    b=ps[target]['box'];expected_xy=[(float(d.find(q+'Left').text)-b[0])*k,(b[1]+b[3]-float(d.find(q+'Top').text))*k];assert max(abs(float(a)-b)for a,b in zip(actual[2:4],expected_xy))<1e-10
    zoom=d.find(q+'Zoom');z=0 if zoom is None else float(zoom.text)
    if z==0:assert str(actual[4])=='NullObject'
    else:assert float(actual[4])==z
   checked+=1
 # Link /Annots coexist with outline Dests and the exact original payload bytes.
 _,doc=document(parts);names=pdf.trailer['/Root'].get('/Names',{});books=doc.find(q+'Bookmarks');assert len(pdf.named_destinations)==(len(books)if books is not None else 0)
 attachment=doc.find(q+'Attachments');count=0
 if attachment is not None:
  index=resolve(document(parts)[0],attachment.text);metadata=list(ET.fromstring(parts[index]));embedded=names['/EmbeddedFiles']['/Names'];assert len(embedded)==2*len(metadata)
  directory=work/(pdf_file.stem+'-detached');directory.mkdir();run(['pdfdetach','-saveall','-o',directory,pdf_file],native=False)
  for m,key,ref in zip(metadata,embedded[::2],embedded[1::2]):
   payload=parts[resolve(index,m.find(q+'FileLoc').text)];spec=ref.get_object();assert spec['/EF']['/F'].get_data()==payload and(directory/str(key)).read_bytes()==payload;original=ET.fromstring(str(spec['/OfdAttachment']['/XML']));assert original.attrib==m.attrib and original.find(q+'FileLoc').text==m.find(q+'FileLoc').text;count+=1
 return{'pages':len(ps),'links':checked,'attachments':count,'namedTargets':len(pdf.named_destinations),'rectanglesAndDestinationsExact':True}
def pdf(file,out):run(['convert-pdf',file,out,'--flatten-annotations','--embed-attachments'])
try:
 base=root/'samples/documents/navigation/source.ofd';parts=package(base);ps=pages(parts)
 specs=[{'Page':1,'Object':98,'Bookmark':'End'},{'Page':1,'Object':99,'DestinationPage':2,'Type':'XYZ','Left':50,'Top':40,'Zoom':0},{'Page':2,'Object':111,'DestinationPage':1,'Type':'XYZ','Left':40,'Top':60,'Zoom':1.25},{'Page':3,'Object':127,'DestinationPage':2}]
 link_plan=plan('link-plan',{'Operations':specs});source=work/'source.ofd';run(['edit-links',link_plan,source,base]);after=package(source);changed={ps[s['Page']-1]['part']for s in specs}
 for name,data in parts.items():
  if name not in changed:assert after[name]==data
 inspection=json.loads(run(['inspect-links',source]).stdout);assert [len(p['Links'])for p in inspection]==[2,1,1,0,0,0]
 run(['edit-links',link_plan,work/'repeat.ofd',base]);assert source.read_bytes()==(work/'repeat.ofd').read_bytes()
 pdf(base,work/'base.pdf');pdf(source,work/'source.pdf');report['pdfs']={'source':pdf_check(work/'source.pdf',source)}
 edit={'modificationDate':'2026-10-28','operations':[{'action':'reorder','pages':[6,1,2,3,4,5]},{'action':'duplicate','page':2,'before':3},{'action':'rotate','page':2,'degrees':90},{'action':'rotate','page':4,'degrees':270}]};page_plan=plan('page-plan',edit);edited=work/'edited.ofd';run(['edit-ofd',page_plan,edited,source]);pdf(edited,work/'edited.pdf');report['pdfs']['edited']=pdf_check(work/'edited.pdf',edited)
 eparts=package(edited);eps=pages(eparts);els=wire_links(eparts);assert [len(x)for x in els]==[0,2,2,1,1,0,0]
 assert int(els[1][1]['dest'].attrib['PageID'])==eps[3]['id']and int(els[2][1]['dest'].attrib['PageID'])==eps[3]['id'];assert [float(els[1][1]['dest'].find(q+n).text)for n in ['Left','Top']]==[40,50]
 assert int(els[3][0]['dest'].attrib['PageID'])==eps[1]['id']and[float(els[3][0]['dest'].find(q+n).text)for n in ['Left','Top']]==[70,50]
 assert els[1][0]['boundary']==[73,40,15,80]and els[2][0]['boundary']==[30,42,80,15]
 # Same resource/object/page IDs in a second logical document, with explicitly unique global metadata names.
 second_parts=copy.deepcopy(parts);dp,dx=document(second_parts)
 for b in dx.find(q+'Bookmarks'):b.set('Name','B:'+b.attrib['Name'])
 for b in dx.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second_parts[dp]=ET.tostring(dx);attachment_index=resolve(dp,dx.find(q+'Attachments').text);ax=ET.fromstring(second_parts[attachment_index])
 for entry in ax:entry.set('ID','B:'+entry.attrib['ID'])
 second_parts[attachment_index]=ET.tostring(ax);save(second_parts,work/'second-base.ofd');other_specs=copy.deepcopy(specs);other_specs[0]['Bookmark']='B:End';run(['edit-links',plan('second-plan',{'Operations':other_specs}),work/'second.ofd',work/'second-base.ofd'])
 run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['pdfs']['merged']=pdf_check(work/'merged.pdf',work/'merged.ofd');ml=wire_links(package(work/'merged.ofd'));mp=pages(package(work/'merged.ofd'));assert int(ml[0][1]['dest'].attrib['PageID'])==mp[1]['id']and int(ml[6][1]['dest'].attrib['PageID'])==mp[7]['id']
 # Direct link updates/removes, unknown/double remove, and navigation clear closure.
 update=plan('update-plan',{'Operations':[{'Page':1,'Object':98,'DestinationPage':3}]});run(['edit-links',update,work/'updated.ofd',source]);assert int(wire_links(package(work/'updated.ofd'))[0][0]['dest'].attrib['PageID'])==ps[2]['id']
 removes={'Operations':[{'Page':s['Page'],'Object':s['Object'],'Remove':True}for s in specs]};remove_plan=plan('remove-plan',removes);run(['edit-links',remove_plan,work/'removed.ofd',source]);assert all(not x for x in wire_links(package(work/'removed.ofd')));pdf(work/'removed.ofd',work/'removed.pdf');assert(work/'removed.pdf').read_bytes()==(work/'base.pdf').read_bytes()
 empty=plan('clear-nav',{'Bookmarks':[],'Outlines':[]});run(['edit-navigation',empty,work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 clear=plan('clear-page-nav',{'modificationDate':'2026-10-28','operations':[{'action':'clear-navigation'}]});run(['edit-ofd',clear,work/'cleared-nav.ofd',source]);assert document(package(work/'cleared-nav.ofd'))[1].find(q+'Bookmarks')is None;assert sum(map(len,wire_links(package(work/'cleared-nav.ofd'))))==4
 # Metadata-only links do not alter visible body or Unicode extraction on actual independent renderers.
 assert [p.extract_text()for p in PdfReader(work/'source.pdf').pages]==[p.extract_text()for p in PdfReader(work/'base.pdf').pages]
 for tool in ['pdftoppm','pdftocairo']:
  for number in [1,2,3]:
   for name in ['base','source']:run([tool,'-f',number,'-l',number,'-singlefile','-scale-to-x','400','-scale-to-y','320','-png',work/(name+'.pdf'),work/(tool+'-'+name+'-'+str(number))],native=False)
   assert Image.open(work/(tool+'-base-'+str(number)+'.png')).convert('RGB').tobytes()==Image.open(work/(tool+'-source-'+str(number)+'.png')).convert('RGB').tobytes()
 for number in [1,2,3]:
  for file,name in [(base,'base'),(source,'source')]:run(['render',file,number,240,192,work/(name+'-'+str(number)+'.png')])
  assert(work/('base-'+str(number)+'.png')).read_bytes()==(work/('source-'+str(number)+'.png')).read_bytes()
 # Explicit fail closed; never execute an action or open its URI.
 mutations=[('external',lambda x:x.find(q+'Goto').clear()),('auto',lambda x:x.set('Event','PO')),('region',lambda x:x.append(ET.Element(q+'Region'))),('unknown-page',lambda x:x.find(q+'Goto/'+q+'Dest').set('PageID','999999')),('foreign',lambda x:setattr(x,'tag','{urn:foreign}Action'))]
 for label,change in mutations:
  altered=copy.deepcopy(after);page=ET.fromstring(altered[ps[1]['part']]);action=page.find('.//'+q+'Action');change(action)
  if label=='external':action.remove(action.find(q+'Goto'));ET.SubElement(action,q+'URI',{'URI':'https://invalid.example/never-opened'})
  altered[ps[1]['part']]=ET.tostring(page);bad=work/(label+'.ofd');save(altered,bad);run(['inspect-links',bad],expected=1);run(['convert-pdf',bad,work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
 for label,ops in [('delete-target',[{'action':'remove','pages':[2]}]),('partial-host-crop',[{'action':'crop','page':1,'box':[40,30,80,80]}]),('skew',[{'action':'transform-object','page':1,'object':98,'matrix':[1,.2,0,1,0,0]}]),('hidden',[{'action':'set-appearance','page':1,'object':98,'visible':False}]),('overlay',[{'action':'clear-navigation'},{'action':'overlay','page':1,'source':1,'sourcePage':6,'annotationLayers':True}])]:
  run(['edit-ofd',plan(label,{'modificationDate':'2026-10-28','operations':ops}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 run(['edit-links',remove_plan,work/'no.ofd',work/'removed.ofd'],expected=1);assert not(work/'no.ofd').exists()
 run(['edit-links',plan('unknown-fields',{'Operations':[{'Page':1,'Object':98,'URI':'https://invalid.example/'}]}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 run(['edit-links',link_plan,source,base],expected=1);assert package(source)==after
 run(['merge-ofd',work/'no.ofd',source,source],expected=1);assert not(work/'no.ofd').exists()
 # Actual stale CRC in a linked active XML part, not only ZIP structural validation.
 damaged=bytearray(source.read_bytes())
 with zipfile.ZipFile(source)as z:
  info=z.getinfo(ps[0]['part']);offset=info.header_offset;start=offset+30+int.from_bytes(damaged[offset+26:offset+28],'little')+int.from_bytes(damaged[offset+28:offset+30],'little');damaged[start+info.compress_size//2]^=1
 (work/'bad-crc.ofd').write_bytes(damaged);run(['inspect-links',work/'bad-crc.ofd'],expected=1);run(['convert-pdf',work/'bad-crc.ofd',work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
 (work/'broken.ofd').write_bytes(b'broken');run(['inspect-links',work/'broken.ofd'],expected=1)
 report.update({'passed':True,'functionalAcceptancePassed':True,'sourcePartsUnchanged':True,'sameRendererCairoSplashAndNativeBodyExact':True,'unicodeTextUnchanged':True,'firstSurvivingOccurrenceAndQuarterTurnVerified':True,'sameIdsAcrossDocumentsRebound':True,'externalActionsRejectedWithoutExecution':True,'oldVisualFailuresUnchanged':True})
finally:
 (work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'},ensure_ascii=False))
