#!/usr/bin/env python3
"""Explicit Region rectangle links: raw XML/independent PDF, coordinates/text/pixels, fresh CLI and refusal controls."""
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
    assert action.attrib=={'Event':'CLICK'}and len(action)in[1,2]
    go=action.find(q+'Goto');dest=go.find(q+'Dest');dest=books[go.find(q+'Bookmark').attrib['Name']]if dest is None else dest
    owner=list(map(float,graphic.attrib['Boundary'].split()));region=action.find(q+'Region');box=owner
    if region is not None:
     assert len(region)==1 and not region.attrib;area=region[0];assert set(area.attrib)=={'Start'} and len(area)in[4,5] and area[-1].tag==q+'Close';assert owner[:2]==[0,0]and list(map(float,graphic.attrib.get('CTM','1 0 0 1 0 0').split()))==[1,0,0,1,0,0]
     vertices=[tuple(map(float,area.attrib['Start'].split()))]+[tuple(map(float,line.attrib['Point1'].split()))for line in area[:-1]]
     if len(vertices)==5:assert vertices[-1]==vertices[0];vertices.pop()
     x=min(p[0]for p in vertices);y=min(p[1]for p in vertices);right=max(p[0]for p in vertices);bottom=max(p[1]for p in vertices);assert set(vertices)=={(x,y),(right,y),(right,bottom),(x,bottom)}
     assert all((a[0]==b[0])!=(a[1]==b[1])for a,b in zip(vertices,vertices[1:]+vertices[:1]));box=[x,y,right-x,bottom-y]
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
    outside=[(x+w+.5-px)*k,(py+ph-y-h/2)*k];assert not(actual[0]<=outside[0]<=actual[2]and actual[1]<=outside[1]<=actual[3]);assert x+w+.5<link['owner'][2]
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
try:
 base=work/'base.ofd';shutil.copyfile(a.test_assets/'region-base.ofd',base);parts=package(base);ps,defs=pages(parts);tpl=int(next(iter(defs)));tplpath=defs[tpl][1];template=ET.fromstring(parts[tplpath]);by_kind={e.tag.split('}')[-1]:int(e.attrib['ID'])for e in objects(template)};host=objects(ps[1]['xml']);host_id=int(next(e for e in host if e.tag==q+'PathObject').attrib['ID']);host_text=int(next(e for e in host if e.tag==q+'TextObject').attrib['ID'])
 ops=[{'Template':tpl,'Object':by_kind['PathObject'],'DestinationPage':5,'Type':'XYZ','Left':40,'Top':60,'Zoom':1.25,'Region':[32,32,10,5]},{'Template':tpl,'Object':by_kind['TextObject'],'Bookmark':'End 结束','Region':[31,46,22,10]},{'Template':tpl,'Object':by_kind['ImageObject'],'DestinationPage':2,'Type':'XYZ','Left':40,'Top':60,'Zoom':0},{'Page':2,'Object':host_id,'DestinationPage':1,'Region':[70,37,5,4]}];link_plan=plan('link-plan',{'Operations':ops});source=work/'source.ofd';run(['edit-links',link_plan,source,base]);assert source.read_bytes()==(a.test_assets/'region-source.ofd').read_bytes();after=package(source)
 for name,data in parts.items():
  if name not in[tplpath,ps[1]['part']]:assert data==after[name]
 view=json.loads(run(['inspect-links',source]).stdout);assert[len(x['Links'])for x in view]==[3,4,3,6,0]and sum(l['HasExplicitRegion']for x in view for l in x['Links'])==11
 for xml in [ET.fromstring(after[tplpath]),ET.fromstring(after[ps[1]['part']])]:
  for action in xml.findall('.//'+q+'Action'):
   if action.find(q+'Region')is not None:assert [c.tag for c in action]==[q+'Region',q+'Goto']
 pdf(base,work/'base.pdf');pdf(source,work/'source.pdf');report['pdfs']={'source':check_pdf(work/'source.pdf',source)};report['sourceCjkBaselines']=baseline_positions(work/'source.pdf',source,[[[31,53]],[[31,53]],[[31,53]],[[31,53],[31,53]],[]])
 page_ops={'modificationDate':'2026-10-28','operations':[{'action':'reorder','pages':[4,1,2,3,5]},{'action':'duplicate','page':2,'before':3},{'action':'rotate','page':6,'degrees':90},{'action':'crop','page':4,'box':[25,25,80,70]}]};page_plan=plan('page-plan',page_ops);edited=work/'edited.ofd';run(['edit-ofd',page_plan,edited,source]);pdf(edited,work/'edited.pdf');report['pdfs']['edited']=check_pdf(work/'edited.pdf',edited);assert report['pdfs']['edited']['templateDefinitions']==0;eps,_=pages(package(edited));links=wire_links(package(edited));assert[len(x)for x in links]==[6,3,3,4,3,0]
 report['editedCjkBaselines']=baseline_positions(work/'edited.pdf',edited,[[[31,53],[31,53]],[[31,53]],[[31,53]],[[31,53]],[[31,53]],[]]);d=links[0][0]['destination'];assert int(d.attrib['PageID'])==eps[5]['id']and[float(d.find(q+n).text)for n in['Left','Top']]==[40,40]
 run(['edit-ofd',page_plan,work/'baseline-edited.ofd',base]);pdf(work/'baseline-edited.ofd',work/'baseline-edited.pdf');assert[p.extract_text()for p in PdfReader(work/'edited.pdf').pages]==[p.extract_text()for p in PdfReader(work/'baseline-edited.pdf').pages]
 # Actual object color and host text editing coexists with unchanged template Regions.
 object_ops={'modificationDate':'2026-10-28','operations':[{'action':'set-appearance','page':2,'object':host_id,'fill':[10,20,30]},{'action':'replace-text','page':2,'object':host_text,'text':'OFD.NET'}]};object_plan=plan('object-plan',object_ops)
 for input,name in[(source,'object-edited'),(base,'object-control')]:run(['edit-ofd',object_plan,work/(name+'.ofd'),input]);pdf(work/(name+'.ofd'),work/(name+'.pdf'))
 report['pdfs']['objectEdited']=check_pdf(work/'object-edited.pdf',work/'object-edited.ofd');assert 'OFD.NET'in PdfReader(work/'object-edited.pdf').pages[1].extract_text()
 # Only deliberate default reset widens an existing Region; a target-only update preserves it.
 update_plan=plan('update-plan',{'Operations':[{'Template':tpl,'Object':by_kind['PathObject'],'DestinationPage':1}]});run(['edit-links',update_plan,work/'updated.ofd',source]);v=json.loads(run(['inspect-links',work/'updated.ofd']).stdout);assert v[0]['Links'][0]['HasExplicitRegion']and v[0]['Links'][0]['Boundary']['X']==32 and v[0]['Links'][0]['Boundary']['Width']==10
 default_plan=plan('default-plan',{'Operations':[{'Template':tpl,'Object':by_kind['PathObject'],'DestinationPage':5,'DefaultBoundary':True}]});run(['edit-links',default_plan,work/'default.ofd',source]);v=json.loads(run(['inspect-links',work/'default.ofd']).stdout);assert not v[0]['Links'][0]['HasExplicitRegion']and v[0]['Links'][0]['Boundary']['Width']==120
 # Distinct source documents have equal IDs; explicit metadata names are disambiguated before merge.
 second=copy.deepcopy(after);dp,doc=document(second)
 for b in doc.find(q+'Bookmarks'):b.set('Name','B:'+b.attrib['Name'])
 for b in doc.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[dp]=ET.tostring(doc);tx=ET.fromstring(second[tplpath])
 for b in tx.findall('.//'+q+'Goto/'+q+'Bookmark'):b.set('Name','B:'+b.attrib['Name'])
 second[tplpath]=ET.tostring(tx);index=resolve(dp,doc.find(q+'Attachments').text);ax=ET.fromstring(second[index])
 for entry in ax:entry.set('ID','B:'+entry.attrib['ID'])
 second[index]=ET.tostring(ax);save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['pdfs']['merged']=check_pdf(work/'merged.pdf',work/'merged.ofd');assert report['pdfs']['merged']['templateDefinitions']==2
 mp,_=pages(package(work/'merged.ofd'));ml=wire_links(package(work/'merged.ofd'));assert int(ml[0][0]['destination'].attrib['PageID'])==mp[4]['id']and int(ml[5][0]['destination'].attrib['PageID'])==mp[9]['id']
 remove_ops=[{k:v for k,v in op.items()if k in['Page','Template','Object']}|{'Remove':True}for op in ops];remove_plan=plan('remove-plan',{'Operations':remove_ops});run(['edit-links',remove_plan,work/'removed.ofd',source]);pdf(work/'removed.ofd',work/'removed.pdf');assert(work/'removed.pdf').read_bytes()==(work/'base.pdf').read_bytes();run(['edit-links',link_plan,work/'repeat.ofd',base]);assert(work/'repeat.ofd').read_bytes()==source.read_bytes()
 assert[p.extract_text()for p in PdfReader(work/'source.pdf').pages]==[p.extract_text()for p in PdfReader(work/'base.pdf').pages]
 for tool in['pdftoppm','pdftocairo']:
  for number in range(1,6):
   for name in['base','source']:run([tool,'-f',number,'-l',number,'-singlefile','-scale-to-x','240','-scale-to-y','200','-png',work/(name+'.pdf'),work/(tool+'-'+name+'-'+str(number))],native=False)
   assert Image.open(work/(tool+'-base-'+str(number)+'.png')).convert('RGB').tobytes()==Image.open(work/(tool+'-source-'+str(number)+'.png')).convert('RGB').tobytes()
 for number in range(1,6):
  for file,name in[(base,'base'),(source,'source')]:run(['render',file,number,240,200,work/(name+'-'+str(number)+'.png')])
  assert(work/('base-'+str(number)+'.png')).read_bytes()==(work/('source-'+str(number)+'.png')).read_bytes()
 for linked,control,page in [('edited','baseline-edited',4),('object-edited','object-control',2)]:
  for name in[linked,control]:run(['render',work/(name+'.ofd'),page,240,200,work/(name+'-native.png')])
  assert Image.open(work/(linked+'-native.png')).convert('RGB').tobytes()==Image.open(work/(control+'-native.png')).convert('RGB').tobytes()
 # Every invalid shape and ambiguous coordinate policy fails before any file/stdout, never via a bounding envelope.
 def mutate_bad(label,mutator):
  bad=copy.deepcopy(after);xml=ET.fromstring(bad[tplpath]);graphic=next(g for g in objects(xml)if g.tag==q+'PathObject');mutator(graphic);bad[tplpath]=ET.tostring(xml);file=work/(label+'.ofd');save(bad,file);r=run(['inspect-links',file],expected=1);assert not r.stdout;run(['convert-pdf',file,work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
 for label,change in [('duplicate-clips',lambda g:g.extend([ET.Element(q+'Clips'),ET.Element(q+'Clips')])),('invalid-local-origin',lambda g:g.set('Boundary','1 0 30 100')),('owner-ctm',lambda g:g.set('CTM','1 0 0 1 2 0')),('region-ctm',lambda g:g.find('.//'+q+'Region').set('CTM','1 0 0 1 0 0')),('area-ctm',lambda g:g.find('.//'+q+'Region/'+q+'Area').set('CTM','1 0 0 1 0 0')),('multi-area',lambda g:g.find('.//'+q+'Region').append(copy.deepcopy(g.find('.//'+q+'Region/'+q+'Area')))),('diagonal',lambda g:g.find('.//'+q+'Region/'+q+'Area/'+q+'Line').set('Point1','40 34')),('unclosed',lambda g:g.find('.//'+q+'Region/'+q+'Area').remove(g.find('.//'+q+'Close'))),('curve',lambda g:setattr(g.find('.//'+q+'Line'),'tag',q+'Arc')),('long-point',lambda g:g.find('.//'+q+'Region/'+q+'Area').set('Start','1'*257)),('foreign',lambda g:setattr(g.find('.//'+q+'Region'),'tag','{urn:foreign}Region')),('automatic',lambda g:g.find('.//'+q+'Action').set('Event','PO'))]:mutate_bad(label,change)
 def external(g):
  a=g.find('.//'+q+'Action');a.remove(a.find(q+'Goto'));ET.SubElement(a,q+'URI',{'URI':'https://invalid.example/never-opened'})
 mutate_bad('external',external)
 for label,operation in [('source-rotate',{'action':'rotate','page':1,'degrees':90}),('source-translate',{'action':'transform-object','page':2,'object':host_id,'matrix':[1,0,0,1,2,3]}),('partial-hit-crop',{'action':'crop','page':1,'box':[35,0,85,100]}),('deleted-target',{'action':'remove','pages':[5]})]:run(['edit-ofd',plan(label,{'modificationDate':'2026-10-28','operations':[operation]}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 for label,op in [('region-default-conflict',ops[0]|{'DefaultBoundary':True}),('remove-region',{'Template':tpl,'Object':by_kind['PathObject'],'Remove':True,'Region':[32,32,10,5]}),('region-count',ops[0]|{'Region':[1,2,3]}),('unknown-region-property',ops[0]|{'AreaCTM':[1,0,0,1,0,0]})]:run(['edit-links',plan(label,{'Operations':[op]}),work/'no.ofd',source],expected=1);assert not(work/'no.ofd').exists()
 # Composition cannot discard a source clip merely to retain an eligible hitbox.
 clipped=copy.deepcopy(after);xml=ET.fromstring(clipped[ps[0]['part']]);xml.find(q+'Area/'+q+'PhysicalBox').text='20 25 70 50';clipped[ps[0]['part']]=ET.tostring(xml);save(clipped,work/'owner-outside.ofd');run(['inspect-links',work/'owner-outside.ofd']);pdf(work/'owner-outside.ofd',work/'owner-outside.pdf');run(['edit-ofd',plan('requires-clip',{'operations':[{'action':'rotate','page':5,'degrees':90}]}),work/'no.ofd',work/'owner-outside.ofd'],expected=1);assert not(work/'no.ofd').exists()
 # Explicit Region remains subject to CRC and existing output protection.
 damaged=bytearray(source.read_bytes())
 with zipfile.ZipFile(source)as z:
  info=z.getinfo(tplpath);offset=info.header_offset;start=offset+30+int.from_bytes(damaged[offset+26:offset+28],'little')+int.from_bytes(damaged[offset+28:offset+30],'little');damaged[start+info.compress_size//2]^=1
 (work/'bad-crc.ofd').write_bytes(damaged);run(['inspect-links',work/'bad-crc.ofd'],expected=1);run(['edit-links',link_plan,source,base],expected=1);run(['edit-links',remove_plan,work/'no.ofd',work/'removed.ofd'],expected=1);assert not(work/'no.ofd').exists()
 report.update({'passed':True,'functionalAcceptancePassed':True,'zeroOwnerOriginIdentityCtmFloor':True,'exactHitRectangleNotOwnerEnvelope':True,'templateAndDestinationRebindingPassed':True,'targetOnlyPreservesRegionExplicitResetRequired':True,'regionBeforeGotoWire':True,'sourcePartsUnchanged':True,'sameBackendBodyPixelsAndUnicodePassed':True,'unsupportedTransformsAndAmbiguousShapesRefused':True,'externalActionsNotExecuted':True,'oldVisualFailuresUnchanged':True})
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'},ensure_ascii=False))
