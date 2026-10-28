#!/usr/bin/env python3
"""Real inline navigation lifecycle, page rebinding and PDF outline/named-destination/attachment checks."""
import argparse,copy,hashlib,json,os,pathlib,posixpath,subprocess,zipfile,xml.etree.ElementTree as ET
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'checks':[],'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False}
def run(args,expected=0,native=True):
    cmd=[str(exe),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=clean,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def package(file):
    with zipfile.ZipFile(file)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def doc(parts):
    path=ET.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text.lstrip('/');return path,ET.fromstring(parts[path])
def pages(parts):
    path,x=doc(parts);out=[]
    for page in x.find(q+'Pages'):
        loc=page.attrib['BaseLoc'];part=loc.lstrip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(path),loc));area=ET.fromstring(parts[part]).find(q+'Area');physical=list(map(float,area.find(q+'PhysicalBox').text.split()));application=area.find(q+'ApplicationBox');out.append((int(page.attrib['ID']),physical,list(map(float,application.text.split()))if application is not None else physical))
    return out
def write_plan(name,value):
    f=work/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f
def navigation_plan(source,prefix=''):
    ps=pages(package(source));last=len(ps)
    def xy(number):b=ps[number-1][2];return {'Left':b[0]+b[2]/2,'Top':b[1]+b[3]/2}
    return {'Bookmarks':[{'Name':prefix+'起点 Start','Page':1,'Type':'XYZ',**xy(1),'Zoom':1.25},{'Name':prefix+'End','Page':last}], 'Outlines':[{'Title':'目录 Contents','Count':999,'Children':[{'Title':'中文起点','Bookmark':prefix+'起点 Start'},{'Title':'Closed','Expanded':False,'Count':77,'Children':[{'Title':'中间 Middle','Page':min(3,last)},{'Title':'Nested','Children':[{'Title':'末页 Leaf','Page':last,'Type':'XYZ',**xy(last),'Zoom':0}]}]},{'Title':'End','Page':last}]}]}
def raw_nav(file):return doc(package(file))[1]
def pdf_check(pdf_file,ofd_file):
    parts=package(ofd_file);_,xml=doc(parts);ps=pages(parts);indices={p[0]:i for i,p in enumerate(ps)};pdf=PdfReader(pdf_file,strict=True);assert len(pdf.pages)==len(ps);rootpdf=pdf.trailer['/Root'];names=rootpdf['/Names'];assert'/Dests'in names and'/EmbeddedFiles'in names
    books={b.attrib['Name']:b.find(q+'Dest')for b in xml.find(q+'Bookmarks')};assert set(pdf.named_destinations)==set(books)
    def target(expected,actual):
        page=indices[int(expected.attrib['PageID'])];assert pdf.get_destination_page_number(actual)==page
        if expected.attrib['Type']=='Fit':assert actual['/Type']=='/Fit';return
        b=ps[page][1];left=float(expected.find(q+'Left').text);top=float(expected.find(q+'Top').text);k=72/25.4;assert actual['/Type']=='/XYZ';assert abs(float(actual['/Left'])-(left-b[0])*k)<1e-10 and abs(float(actual['/Top'])-(b[1]+b[3]-top)*k)<1e-10
        z=expected.find(q+'Zoom');value=0 if z is None else float(z.text)
        if value==0:assert str(actual['/Zoom'])=='NullObject'
        else:assert float(actual['/Zoom'])==value
    for name,d in books.items():target(d,pdf.named_destinations[name])
    # Resolve the outline tree independently via raw parent/sibling/child links, not PDF /Count hints.
    def visible(nodes):return sum(1+(visible(list(n.findall(q+'OutlineElem')))if n.attrib.get('Expanded','true')=='true'else 0)for n in nodes)
    def walk(expected,parent):
        current=parent.raw_get('/First');previous=None;seen=[]
        for node in expected:
            obj=current.get_object();assert str(obj['/Title'])==node.attrib['Title'];assert obj.raw_get('/Parent').idnum==parent.indirect_reference.idnum
            if previous is None:assert'/Prev'not in obj
            else:assert obj.raw_get('/Prev').idnum==previous.idnum
            action=node.find(q+'Actions/'+q+'Action/'+q+'Goto')
            if action is None:assert'/Dest'not in obj and'/A'not in obj
            else:
                dest=action.find(q+'Dest');dest=books[action.find(q+'Bookmark').attrib['Name']]if dest is None else dest
                from pypdf.generic import Destination,TextStringObject,Fit
                target(dest,Destination(TextStringObject(node.attrib['Title']),obj['/Dest'][0],Fit(obj['/Dest'][1],obj['/Dest'][2:])))
            children=list(node.findall(q+'OutlineElem'))
            if children:count=visible(children);assert obj['/Count']==(count if node.attrib.get('Expanded','true')=='true'else-count);walk(children,obj)
            else:assert'/First'not in obj and'/Last'not in obj
            seen.append(current.idnum);previous=current;current=obj.raw_get('/Next')if'/Next'in obj else None
        assert current is None and parent.raw_get('/Last').idnum==seen[-1]
    expected=list(xml.find(q+'Outlines'));out=rootpdf['/Outlines'];assert out['/Count']==visible(expected);walk(expected,out)
    tree=names['/Dests']['/Names'];keys=[str(x)for x in tree[::2]];assert [x.encode('utf-16-be')for x in keys]==sorted(x.encode('utf-16-be')for x in keys)
    detach=work/(pdf_file.stem+'-detached');detach.mkdir();run(['pdfdetach','-saveall','-o',detach,pdf_file],native=False)
    index=xml.find(q+'Attachments').text;index=index.lstrip('/')if index.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(doc(parts)[0]),index));attachments=list(ET.fromstring(parts[index]));embedded=names['/EmbeddedFiles']['/Names'];assert len(embedded)==len(attachments)*2
    for attachment,key,reference in zip(attachments,embedded[::2],embedded[1::2]):
        location=attachment.find(q+'FileLoc').text;path=location.lstrip('/')if location.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(index),location));data=parts[path];spec=reference.get_object();metadata=ET.fromstring(str(spec['/OfdAttachment']['/XML']));assert metadata.attrib==attachment.attrib and metadata.find(q+'FileLoc').text==location
        assert spec['/EF']['/F'].get_data()==data and pdf.attachments[str(key)]==[data]and(detach/str(key)).read_bytes()==data
    assert len(list(detach.iterdir()))==5 and len(pdf.attachments)==5
    return {'pages':len(ps),'namedTargets':len(books),'outlineRootVisibleCount':int(out['/Count']),'attachments':5,'targetsAndCountsVerified':True}
try:
    base=root/'samples/documents/attachment-pipeline/edited.ofd';source=work/'source.ofd';plan=navigation_plan(base);write_plan('navigation-plan',plan);run(['edit-navigation',work/'navigation-plan.json',source,base]);inspect=json.loads(run(['inspect-navigation',source]).stdout);assert len(inspect['Bookmarks'])==2
    before=package(base);after=package(source);document,_=doc(before)
    for n,data in before.items():
        if n!=document:assert after[n]==data
    run(['convert-pdf',source,work/'source.pdf','--flatten-annotations','--embed-attachments']);report['pdfs']={'source':pdf_check(work/'source.pdf',source)}
    edit={'modificationDate':'2026-10-28','operations':[{'action':'reorder','pages':[6,1,2,3,4,5]},{'action':'duplicate','page':2,'before':3},{'action':'rotate','page':2,'degrees':90},{'action':'rotate','page':1,'degrees':270}]};write_plan('page-plan',edit);edited=work/'edited.ofd';run(['edit-ofd',work/'page-plan.json',edited,source]);run(['convert-pdf',edited,work/'edited.pdf','--flatten-annotations','--embed-attachments']);report['pdfs']['edited']=pdf_check(work/'edited.pdf',edited)
    srcpages=pages(after);newpages=pages(package(edited));newxml=raw_nav(edited);newbooks={b.attrib['Name']:b.find(q+'Dest')for b in newxml.find(q+'Bookmarks')};assert int(newbooks['起点 Start'].attrib['PageID'])==newpages[1][0];assert int(newbooks['End'].attrib['PageID'])==newpages[0][0]
    p0=plan['Bookmarks'][0];b=srcpages[0][1];expected=(b[0]+b[3]-(p0['Top']-b[1]),b[1]+p0['Left']-b[0]);assert tuple(float(newbooks['起点 Start'].find(q+n).text)for n in ['Left','Top'])==expected
    bbase=root/'samples/documents/text-annotations/edited.ofd';bplan=navigation_plan(bbase,'B:');write_plan('second-plan',bplan);second=work/'second.ofd';run(['edit-navigation',work/'second-plan.json',second,bbase]);merged=work/'merged.ofd';run(['merge-ofd',merged,source,second]);run(['convert-pdf',merged,work/'merged.pdf','--flatten-annotations','--embed-attachments']);report['pdfs']['merged']=pdf_check(work/'merged.pdf',merged);assert len(PdfReader(work/'merged.pdf').pages)==9
    run(['edit-navigation',work/'navigation-plan.json',work/'source-repeat.ofd',base]);assert(work/'source-repeat.ofd').read_bytes()==source.read_bytes()
    empty_plan=write_plan('clear-plan',{'Bookmarks':[],'Outlines':[]});run(['edit-navigation',empty_plan,work/'cleared.ofd',source]);run(['convert-pdf',work/'cleared.ofd',work/'cleared.pdf','--flatten-annotations','--embed-attachments']);assert(work/'cleared.pdf').read_bytes()==(root/'samples/documents/attachment-pipeline/edited.pdf').read_bytes()
    for tool in ['pdftoppm','pdftocairo']:
        for pdf,label in [(work/'cleared.pdf','before'),(work/'source.pdf','after')]:run([tool,'-f','1','-singlefile','-scale-to-x','400','-scale-to-y','320','-png',pdf,work/(tool+'-'+label)],native=False)
        assert Image.open(work/(tool+'-before.png')).convert('RGB').tobytes()==Image.open(work/(tool+'-after.png')).convert('RGB').tobytes()
    for plan_name,ops,error in [('delete-target',[{'action':'remove','pages':[6]}],'removed'),('crop-target',[{'action':'crop','page':1,'box':[srcpages[0][1][0],srcpages[0][1][1],srcpages[0][1][2]*.4,srcpages[0][1][3]]}],'outside'),('overlay',[{'action':'overlay','page':1,'source':2,'sourcePage':1,'annotationLayers':True}],'navigation')]:
        file=write_plan(plan_name,{'modificationDate':'2026-10-28','operations':ops});result=run(['edit-ofd',file,work/'no.ofd',source,bbase],expected=1);assert error.lower()in result.stderr.lower()and not(work/'no.ofd').exists()
    clear=write_plan('delete-cleared',{'modificationDate':'2026-10-28','operations':[{'action':'clear-navigation'},{'action':'remove','pages':[6]},{'action':'rotate','page':1,'degrees':90}]});run(['edit-ofd',clear,work/'delete-cleared.ofd',source]);assert json.loads(run(['inspect-navigation',work/'delete-cleared.ofd']).stdout)['Bookmarks']==[]
    # Valid CRC mutations exercise navigation semantics, not malformed ZIP shortcuts.
    for label,mutate in [('unknown-page',lambda x:x.find('.//'+q+'Dest').set('PageID','999999')),('auto-action',lambda x:x.find('.//'+q+'Action').set('Event','DO')),('partial-xyz',lambda x:x.find(q+'Bookmarks')[0].find(q+'Dest').remove(x.find(q+'Bookmarks')[0].find(q+'Dest/'+q+'Left'))),('duplicate-book',lambda x:x.find(q+'Bookmarks').append(copy.deepcopy(x.find(q+'Bookmarks')[0]))),('fitr',lambda x:x.find('.//'+q+'Dest').set('Type','FitR'))]:
        parts=dict(after);x=ET.fromstring(parts[document]);mutate(x);parts[document]=ET.tostring(x);bad=work/(label+'.ofd')
        with zipfile.ZipFile(bad,'w',zipfile.ZIP_DEFLATED)as out:
            for name,data in parts.items():out.writestr(name,data)
        run(['inspect-navigation',bad],expected=1);run(['convert-pdf',bad,work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
    same=navigation_plan(bbase);write_plan('collision-plan',same); # Target count differs from6page plan; build a valid same-name3page source.
    run(['edit-navigation',work/'collision-plan.json',work/'collision.ofd',bbase]);result=run(['merge-ofd',work/'no.ofd',source,work/'collision.ofd'],expected=1);assert'bookmark Name collision'in result.stderr and not(work/'no.ofd').exists()
    run(['edit-navigation',work/'navigation-plan.json',source,base],expected=1);run(['inspect-navigation',source,-1],expected=1)
    corrupt=bytearray(source.read_bytes())
    with zipfile.ZipFile(source)as z:offset=z.start_dir
    import struct
    while corrupt[offset:offset+4]==b'PK\x01\x02':
        n,e,c=struct.unpack_from('<HHH',corrupt,offset+28)
        if bytes(corrupt[offset+46:offset+46+n]).decode('utf-8')==document:corrupt[offset+16]^=0x80;break
        offset+=46+n+e+c
    else:raise AssertionError('Navigation Document.xml central directory missing')
    bad=work/'bad-crc.ofd';bad.write_bytes(corrupt);r=run(['inspect-navigation',bad],expected=1);assert'CRC-32 mismatch'in r.stderr;run(['convert-pdf',bad,work/'no.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'no.pdf').exists()
    bad=work/'broken.ofd';bad.write_bytes(b'broken zip');run(['inspect-navigation',bad],expected=1);run(['edit-navigation',empty_plan,work/'no.ofd',bad],expected=1);assert not(work/'no.ofd').exists()
    assert not list(clean.iterdir());report.update(passed=True,functionalAcceptancePassed=True,sourcePartsUnchanged=True,bodySameBackendPixelsExact=True,firstOccurrenceRotatedPointVerified=True,oldVisualFailuresUnchanged=True)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'commands':len(report['checks']),'pdfs':len(report.get('pdfs',{}))}))
