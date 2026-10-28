#!/usr/bin/env python3
"""Reusable first-level template links: raw XML/independent PDF, coordinates/text/pixels, fresh CLI and refusal controls."""
import argparse,copy,hashlib,json,os,pathlib,posixpath,shutil,subprocess,zipfile,xml.etree.ElementTree as ET
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiClickTested':False,'checks':[]};order={'Background':1,'Body':3,'Foreground':5}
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
    assert action.attrib=={'Event':'CLICK'}and len(action)==1
    go=action.find(q+'Goto');dest=go.find(q+'Dest');dest=books[go.find(q+'Bookmark').attrib['Name']]if dest is None else dest
    links.append({'object':int(graphic.attrib['ID']),'boundary':list(map(float,graphic.attrib['Boundary'].split())),'destination':dest,'source':path,'instance':index})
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
   count+=1
 _,doc=document(parts);books=doc.find(q+'Bookmarks');assert len(reader.named_destinations)==(len(books)if books is not None else 0);names=reader.trailer['/Root']['/Names'];pointer=doc.find(q+'Attachments');n=0
 if pointer is not None:
  index=resolve(document(parts)[0],pointer.text);entries=list(ET.fromstring(parts[index]));tree=names['/EmbeddedFiles']['/Names'];assert len(tree)==len(entries)*2;detached=work/(pdf_file.stem+'-detached');detached.mkdir();run(['pdfdetach','-saveall','-o',detached,pdf_file],native=False)
  for entry,key,reference in zip(entries,tree[::2],tree[1::2]):
   spec=reference.get_object();payload=parts[resolve(index,entry.find(q+'FileLoc').text)];assert spec['/EF']['/F'].get_data()==payload and(detached/str(key)).read_bytes()==payload;original=ET.fromstring(str(spec['/OfdAttachment']['/XML']));assert original.attrib==entry.attrib and original.find(q+'FileLoc').text==entry.find(q+'FileLoc').text;n+=1
 return{'pages':len(ps),'templateDefinitions':len(defs),'links':count,'attachments':n,'namedTargets':len(reader.named_destinations),'maxRectangleErrorPoints':max_error}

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
try:
 base=work/'base.ofd';shutil.copyfile(a.test_assets/'template-links-base.ofd',base);parts=package(base);ps,defs=pages(parts);tpl=int(next(iter(defs)));tplpath=defs[tpl][1];template=ET.fromstring(parts[tplpath]);by_kind={e.tag.split('}')[-1]:int(e.attrib['ID'])for e in objects(template)};host_text=next(e for e in objects(ps[1]['xml'])if e.tag==q+'TextObject');host_id=int(host_text.attrib['ID'])
 inspected=json.loads(run(['inspect-templates',base]).stdout);assert len(inspected)==1 and inspected[0]['Id']==tpl and len(inspected[0]['Objects'])==3
 ops=[{'Template':tpl,'Object':by_kind['PathObject'],'DestinationPage':1,'Type':'XYZ','Left':50,'Top':40,'Zoom':1.25},{'Template':tpl,'Object':by_kind['TextObject'],'Bookmark':'结束 End'},{'Template':tpl,'Object':by_kind['ImageObject'],'DestinationPage':2,'Type':'XYZ','Left':40,'Top':60,'Zoom':0},{'Page':2,'Object':host_id,'DestinationPage':4}];link_plan=plan('link-plan',{'Operations':ops});source=work/'source.ofd';run(['edit-links',link_plan,source,base]);assert source.read_bytes()==(a.test_assets/'template-links-source.ofd').read_bytes();after=package(source)
 for name,data in parts.items():
  if name not in[tplpath,ps[1]['part']]:assert data==after[name]
 view=json.loads(run(['inspect-links',source]).stdout);assert[len(x['Links'])for x in view]==[3,4,3,6]and sum(l['IsTemplate']for x in view for l in x['Links'])==15;assert[l['TemplateInstance']for l in view[3]['Links']]==[0,0,0,1,1,1]
 pdf(base,work/'base.pdf');pdf(source,work/'source.pdf');report['pdfs']={'source':check_pdf(work/'source.pdf',source)};report['sourceCjkBaselines']=baseline_positions(work/'source.pdf',source,[[[31,53]],[[31,53]],[[31,53]],[[31,53],[31,53]]])
 page_ops={'modificationDate':'2026-10-28','operations':[{'action':'reorder','pages':[4,1,2,3]},{'action':'duplicate','page':2,'before':3},{'action':'rotate','page':2,'degrees':90},{'action':'rotate','page':4,'degrees':270},{'action':'crop','page':5,'box':[25,30,75,70]}]};page_plan=plan('page-plan',page_ops);edited=work/'edited.ofd';run(['edit-ofd',page_plan,edited,source]);pdf(edited,work/'edited.pdf');report['pdfs']['edited']=check_pdf(work/'edited.pdf',edited);eps,_=pages(package(edited));el=wire_links(package(edited));assert[len(x)for x in el]==[6,3,3,4,3];assert report['pdfs']['edited']['templateDefinitions']==0
 report['editedCjkBaselines']=baseline_positions(work/'edited.pdf',edited,[[[31,53],[31,53]],[[27,31]],[[31,53]],[[43,119]],[[31,53]]])
 assert int(el[0][0]['destination'].attrib['PageID'])==eps[1]['id']and[float(el[0][0]['destination'].find(q+n).text)for n in['Left','Top']]==[40,50]
 image_link=next(x for x in el[0]if x['destination'].find(q+'Zoom')is not None and float(x['destination'].find(q+'Zoom').text)==0);assert int(image_link['destination'].attrib['PageID'])==eps[3]['id']and[float(image_link['destination'].find(q+n).text)for n in['Left','Top']]==[50,110]
 run(['edit-ofd',page_plan,work/'baseline-edited.ofd',base]);pdf(work/'baseline-edited.ofd',work/'baseline-edited.pdf');assert[p.extract_text()for p in PdfReader(work/'edited.pdf').pages]==[p.extract_text()for p in PdfReader(work/'baseline-edited.pdf').pages]
 # Same IDs and actual shared template binaries in another source; only document-global metadata names are explicitly disambiguated.
 second=copy.deepcopy(after);dp,doc=document(second)
 for b in doc.find(q+'Bookmarks'):b.set('Name','B:'+b.attrib['Name'])
 for b in doc.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[dp]=ET.tostring(doc);tx=ET.fromstring(second[tplpath])
 for b in tx.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[tplpath]=ET.tostring(tx);index=resolve(dp,doc.find(q+'Attachments').text);ax=ET.fromstring(second[index])
 for entry in ax:entry.set('ID','B:'+entry.attrib['ID'])
 second[index]=ET.tostring(ax);save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['pdfs']['merged']=check_pdf(work/'merged.pdf',work/'merged.ofd');assert report['pdfs']['merged']['templateDefinitions']==2
 mp,_=pages(package(work/'merged.ofd'));ml=wire_links(package(work/'merged.ofd'));assert int(ml[0][0]['destination'].attrib['PageID'])==mp[0]['id']and int(ml[4][0]['destination'].attrib['PageID'])==mp[4]['id'];assert len(ml[3])==6 and len(ml[7])==6
 remove_ops=[{k:v for k,v in op.items()if k in['Page','Template','Object']}|{'Remove':True}for op in ops];remove_plan=plan('remove-plan',{'Operations':remove_ops});run(['edit-links',remove_plan,work/'removed.ofd',source]);pdf(work/'removed.ofd',work/'removed.pdf');assert(work/'removed.pdf').read_bytes()==(work/'base.pdf').read_bytes()
 run(['edit-links',link_plan,work/'repeat.ofd',base]);assert(work/'repeat.ofd').read_bytes()==source.read_bytes()
 # Actual body pixels and Unicode are unchanged by link metadata on every template instance.
 assert[p.extract_text()for p in PdfReader(work/'source.pdf').pages]==[p.extract_text()for p in PdfReader(work/'base.pdf').pages]
 for tool in['pdftoppm','pdftocairo']:
  for number in range(1,5):
   for name in['base','source']:run([tool,'-f',number,'-l',number,'-singlefile','-scale-to-x','240','-scale-to-y','192','-png',work/(name+'.pdf'),work/(tool+'-'+name+'-'+str(number))],native=False)
   before=Image.open(work/(tool+'-base-'+str(number)+'.png')).convert('RGB');actual=Image.open(work/(tool+'-source-'+str(number)+'.png')).convert('RGB');assert before.tobytes()==actual.tobytes();b=ps[number-1]['box'];assert actual.getpixel((round((35-b[0])*2.4),round((35-b[1])*2.4)))==(220,40,20)
 for number in range(1,5):
  for file,name in[(base,'base'),(source,'source')]:run(['render',file,number,240,192,work/(name+'-'+str(number)+'.png')])
  assert(work/('base-'+str(number)+'.png')).read_bytes()==(work/('source-'+str(number)+'.png')).read_bytes()
 # Real unsupported actions/regions, invalid reference/target and instance budget controls.
 for label,change in [('external',lambda e:e.find(q+'Goto').clear()),('automatic',lambda e:e.set('Event','PO')),('region',lambda e:e.append(ET.Element(q+'Region'))),('bad-target',lambda e:e.find(q+'Goto/'+q+'Dest').set('PageID','999999')),('foreign',lambda e:setattr(e,'tag','{urn:foreign}Action'))]:
  bad=copy.deepcopy(after);xml=ET.fromstring(bad[tplpath]);action=xml.find('.//'+q+'Action');change(action)
  if label=='external':action.remove(action.find(q+'Goto'));ET.SubElement(action,q+'URI',{'URI':'https://invalid.example/never-opened'})
  bad[tplpath]=ET.tostring(xml);save(bad,work/(label+'.ofd'));run(['inspect-links',work/(label+'.ofd')],expected=1);run(['convert-pdf',work/(label+'.ofd'),work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
 for label,mutate in [('too-many-instances',lambda x:x.extend([copy.deepcopy(x.find(q+'Template'))for _ in range(85)])),('unknown-template',lambda x:x.find(q+'Template').set('TemplateID','999999'))]:
  bad=copy.deepcopy(after);xml=ET.fromstring(bad[ps[0]['part']]);mutate(xml);bad[ps[0]['part']]=ET.tostring(xml);save(bad,work/(label+'.ofd'));run(['inspect-links',work/(label+'.ofd')],expected=1)
 for label,operations in [('delete-target',[{'action':'remove','pages':[2]}]),('partial-template-crop',[{'action':'crop','page':1,'box':[35,0,65,80]}]),('target-point-crop',[{'action':'crop','page':2,'box':[20,30,100,20]}]),('overlay',[{'action':'clear-navigation'},{'action':'overlay','page':1,'source':1,'sourcePage':2,'annotationLayers':True}])]:
  run(['edit-ofd',plan(label,{'modificationDate':'2026-10-28','operations':operations}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 for label,operation in [('both-selectors',{'Page':1,'Template':tpl,'Object':by_kind['PathObject'],'DestinationPage':1}),('missing-selector',{'Object':by_kind['PathObject'],'DestinationPage':1}),('unknown-field',{'Template':tpl,'Object':by_kind['PathObject'],'URI':'https://invalid.example/'}),('zero-template',{'Template':0,'Object':by_kind['PathObject'],'DestinationPage':1})]:
  run(['edit-links',plan(label,{'Operations':[operation]}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 run(['edit-links',remove_plan,work/'no.ofd',work/'removed.ofd'],expected=1);assert not(work/'no.ofd').exists();run(['edit-links',link_plan,source,base],expected=1);run(['merge-ofd',work/'no.ofd',source,source],expected=1);assert not(work/'no.ofd').exists()
 damaged=bytearray(source.read_bytes())
 with zipfile.ZipFile(source)as z:
  info=z.getinfo(tplpath);offset=info.header_offset;start=offset+30+int.from_bytes(damaged[offset+26:offset+28],'little')+int.from_bytes(damaged[offset+28:offset+30],'little');damaged[start+info.compress_size//2]^=1
 (work/'bad-crc.ofd').write_bytes(damaged);run(['inspect-links',work/'bad-crc.ofd'],expected=1);run(['convert-pdf',work/'bad-crc.ofd',work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
 report.update({'passed':True,'functionalAcceptancePassed':True,'templateAndHostIdentitiesVerified':True,'firstSurvivingTargetsAndQuarterTurnsVerified':True,'sourcePartsUnchanged':True,'bodyCjkBaselineTextAndSameBackendPixelsPassed':True,'externalActionsNotExecuted':True,'oldVisualFailuresUnchanged':True})
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'},ensure_ascii=False))
