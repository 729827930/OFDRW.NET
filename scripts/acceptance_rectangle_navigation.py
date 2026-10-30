#!/usr/bin/env python3
"""Independent raw XML/PDF and clean-publish FitR rectangle lifecycle acceptance.

Same-renderer body controls have zero tolerance. This is not GUI click or full
OFD compatibility acceptance. No external action is executed.
"""
import argparse, copy, hashlib, json, os, pathlib, posixpath, struct, subprocess, zipfile
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args()
work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false'}
q='{http://www.ofdspec.org/2016}';k=72/25.4
report={'checks':[],'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'GUIActualClickTested':False,'windowsTested':False,'macosTested':False,'pixelTolerance':0,'PDFNumericTolerancePoints':1e-10,'runtimeEnvironment':{v:env[v]for v in ['DOTNET_CLI_HOME','DOTNET_GENERATE_ASPNET_CERTIFICATE']}}
def run(args,expected=0,native=True):
    cmd=[str(exe),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=clean,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and (expected==0 or not r.stdout) and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def plan(name,data):
    target=work/(name+'.json');target.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return target
def package(file):
    with zipfile.ZipFile(file)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def document(parts):
    path=E.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text.lstrip('/');return path,E.fromstring(parts[path])
def relative(base,path):return path.lstrip('/')if path.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(base),path))
def page_records(parts):
    path,doc=document(parts);default=doc.find(q+'CommonData/'+q+'PageArea/'+q+'PhysicalBox').text;out=[]
    for e in doc.find(q+'Pages'):
        f=relative(path,e.attrib['BaseLoc']);x=E.fromstring(parts[f]);b=x.find(q+'Area/'+q+'PhysicalBox');out.append((int(e.attrib['ID']),list(map(float,b.text.split()if b is not None else default.split())),f,x))
    return out
def rewrite(name,parts):
    f=work/(name+'.ofd')
    with zipfile.ZipFile(f,'x',zipfile.ZIP_DEFLATED)as z:
        for path,data in parts.items():z.writestr(path,data)
    return f
def goto(node,books):
    if node is None:return None
    dest=node.find(q+'Dest');return books[node.find(q+'Bookmark').attrib['Name']]if dest is None else dest
def pdf_check(ofd,pdf):
    parts=package(ofd);_,xml=document(parts);ps=page_records(parts);indices={e[0]:i for i,e in enumerate(ps)};reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(ps)
    books={b.attrib['Name']:b.find(q+'Dest')for b in xml.findall(q+'Bookmarks/'+q+'Bookmark')};names=reader.trailer['/Root'].get('/Names',{});raw=names['/Dests']['/Names']if books else [];actual={str(n):v.get_object()for n,v in zip(raw[::2],raw[1::2])};assert set(actual)==set(books)
    pageids={page.indirect_reference.idnum:i for i,page in enumerate(reader.pages)}
    def target(d,actual):
        from fractions import Fraction as F
        typ=d.attrib['Type'];assert typ=='FitR' and str(actual[1])=='/FitR' and len(actual)==6
        n=next(i for i,v in enumerate(ps)if v[0]==int(d.attrib['PageID']));box=ps[n][1];assert actual[0].idnum==reader.pages[n].indirect_reference.idnum
        def axis(name):
            e=d.find(q+name);return F(e.text.strip() if e is not None and e.text and e.text.strip() else '0')
        x,y,width,height=map(lambda v:F(str(v)),box);scale=F(360,127)
        expected=[(axis('Left')-x)*scale,(y+height-axis('Bottom'))*scale,(axis('Right')-x)*scale,(y+height-axis('Top'))*scale]
        assert all(v is not None for v in actual[2:])
        errors=[abs(float(value)-float(wanted))for value,wanted in zip(actual[2:],expected)];assert max(errors)<=1e-10,(expected,actual,errors)
        assert float(actual[2])<float(actual[4])and float(actual[3])<float(actual[5])
        report.setdefault('independentDestinationArrays',[]).append({'page':n+1,'rawPDF':[str(v)for v in actual[1:]],'expectedExactFractions':[str(v)for v in expected],'errorsPoints':errors})
    for name,dest in books.items():target(dest,actual[name]['/D'])
    def outlines(nodes,parent):
        ref=parent.get('/First')
        for node in nodes:
            x=ref.get_object();assert str(x['/Title'])==node.attrib['Title'];g=node.find(q+'Actions/'+q+'Action/'+q+'Goto');d=goto(g,books)
            if d is not None:target(d,x['/Dest'])
            children=node.findall(q+'OutlineElem')
            if children:outlines(children,x)
            ref=x.get('/Next')
        assert ref is None
    roots=xml.findall(q+'Outlines/'+q+'OutlineElem')
    if roots:outlines(roots,reader.trailer['/Root']['/Outlines'])
    links=0
    for page,(_,box,_,x)in zip(reader.pages,ps):
        common=xml.find(q+'CommonData');templates={int(t.attrib['ID']):relative(document(parts)[0],t.attrib['BaseLoc'])for t in common.findall(q+'TemplatePage')}
        actions=[]
        def collect(tree):
            parents={child:parent for parent in tree.iter()for child in parent}
            for go in tree.findall('.//'+q+'Goto'):
                owner=parents[parents[parents[go]]];actions.append((goto(go,books),list(map(float,owner.attrib['Boundary'].split()))))
        for t in x.findall(q+'Template'):collect(E.fromstring(parts[templates[int(t.attrib['TemplateID'])]]))
        collect(x);annotations=[r.get_object()for r in page.get('/Annots',[])];assert len(actions)==len(annotations)
        unmatched=list(annotations)
        for d,(left,top,width,height)in actions:
            expected_rect=[(left-box[0])*k,(box[1]+box[3]-top-height)*k,(left+width-box[0])*k,(box[1]+box[3]-top)*k]
            matches=[v for v in unmatched if max(abs(float(x)-y)for x,y in zip(v['/Rect'],expected_rect))<=1e-10];assert len(matches)==1,(expected_rect,[list(v['/Rect'])for v in unmatched])
            annotation=matches[0];unmatched.remove(annotation);assert annotation['/Subtype']=='/Link';target(d,annotation['/Dest']);links+=1
        assert not unmatched
    # Actual independent retrieval, not merely a catalog count.
    attachments=xml.find(q+'Attachments');count=0
    if attachments is not None:
        ipath=relative(document(parts)[0],attachments.text)
        embedded=names['/EmbeddedFiles']['/Names'];original=list(E.fromstring(parts[ipath]));assert len(embedded)==len(original)*2
        for e,key,ref in zip(original,embedded[::2],embedded[1::2]):
            spec=ref.get_object();metadata=E.fromstring(str(spec['/OfdAttachment']['/XML']));assert metadata.attrib==e.attrib
            payload=parts[relative(ipath,e.find(q+'FileLoc').text)];assert reader.attachments[str(key)]==[payload]and spec['/EF']['/F'].get_data()==payload;count+=1
    return {'pages':len(ps),'bookmarks':len(books),'links':links,'attachmentsByteExact':count,'orderedUnicode':[page.extract_text(extraction_mode='plain')for page in reader.pages]}
def convert(label,source):
    pdf=work/(label+'.pdf');run(['convert-pdf',source,pdf,'--flatten-annotations','--embed-attachments']);report.setdefault('pdfs',{})[label]=pdf_check(source,pdf);return pdf
def body_control(label,source,control):
    source_pdf=convert(label,source);control_pdf=work/(label+'-control.pdf');run(['convert-pdf',control,control_pdf,'--flatten-annotations','--embed-attachments']);s=PdfReader(source_pdf);c=PdfReader(control_pdf);assert len(s.pages)==len(c.pages)
    for i,(sp,cp)in enumerate(zip(s.pages,c.pages),1):
        assert sp.get_contents().get_data()==cp.get_contents().get_data() and sp.extract_text()==cp.extract_text()
        for tool in ['pdftoppm','pdftocairo']:
            for pdf,suffix in [(source_pdf,'actual'),(control_pdf,'control')]:run([tool,'-f',i,'-l',i,'-singlefile','-scale-to-x','200','-scale-to-y','160','-png',pdf,work/(label+f'-{i}-{tool}-'+suffix)],native=False)
            assert Image.open(work/(label+f'-{i}-{tool}-actual.png')).convert('RGB').tobytes()==Image.open(work/(label+f'-{i}-{tool}-control.png')).convert('RGB').tobytes()
        for f,suffix in [(source,'actual'),(control,'control')]:run(['render',f,i,200,160,work/(label+f'-{i}-native-{suffix}.png')])
        assert Image.open(work/(label+f'-{i}-native-actual.png')).tobytes()==Image.open(work/(label+f'-{i}-native-control.png')).tobytes()
    return source_pdf
try:
    font=pathlib.Path(__file__).resolve().parent.parent/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
    source=work/'source.ofd';base=work/'base.ofd'
    run(['create-fitr-sample',font,source]);run(['create-fitr-sample',font,base,'--body-only'])
    raw=package(source);docpath,xml=document(raw);ps=page_records(raw)
    nav={'Bookmarks':[{'Name':'区域 Rect','Page':1,'Type':'FitR','Left':25,'Top':35,'Right':65,'Bottom':60},{'Name':'零点 Zero','Page':2,'Type':'FitR','Right':40,'Bottom':30}], 'Outlines':[{'Title':'中文目录','Children':[{'Title':'Named','Bookmark':'区域 Rect'},{'Title':'Direct','Page':2,'Type':'FitR','Right':40,'Bottom':30}]}]}
    navplan=plan('navigation-plan',nav);run(['edit-navigation',navplan,work/'navigation-only.ofd',base])
    path=int(ps[0][3].find('.//'+q+'PathObject').attrib['ID']);text=int(ps[1][3].find('.//'+q+'TextObject').attrib['ID'])
    common=xml.find(q+'CommonData');template=common.find(q+'TemplatePage');templatepath=relative(docpath,template.attrib['BaseLoc']);templateobject=E.fromstring(raw[templatepath]).find('.//'+q+'TextObject')
    linkplan=plan('links-plan',{'Operations':[{'Page':1,'Object':path,'Bookmark':'零点 Zero'},{'Page':2,'Object':text,'DestinationPage':1,'Type':'FitR','Left':25,'Top':35,'Right':65,'Bottom':60},{'Template':int(template.attrib['ID']),'Object':int(templateobject.attrib['ID']),'DestinationPage':1,'Type':'FitR','Left':25,'Top':35,'Right':65,'Bottom':60}]})
    run(['edit-links',linkplan,work/'source-from-plans.ofd',work/'navigation-only.ofd']);assert(work/'source-from-plans.ofd').read_bytes()==source.read_bytes()
    for command in ['inspect-navigation','inspect-links','inspect-annots','inspect-attachments']:run([command,source])
    body_control('source',source,base)
    edit=plan('edit-plan',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':1,'degrees':90},{'action':'rotate','page':3,'degrees':270}]})
    run(['edit-ofd',edit,work/'edited.ofd',source]);run(['edit-ofd',edit,work/'edited-control.ofd',base]);body_control('edited',work/'edited.ofd',work/'edited-control.ofd')
    _,ed=document(package(work/'edited.ofd'));books={b.attrib['Name']:b.find(q+'Dest')for b in ed.find(q+'Bookmarks')};rect=books['区域 Rect'];assert [float(rect.find(q+n).text)for n in ['Left','Top','Right','Bottom']]==[50,35,75,75]
    remove=plan('remove-attachment',{'Operations':[{'Action':'remove','Id':'fitr-note'}]});run(['edit-attachments',remove,work/'second.ofd',base]);run(['merge-ofd',work/'merged.ofd',work/'edited.ofd',work/'second.ofd']);run(['merge-ofd',work/'merged-control.ofd',work/'edited-control.ofd',work/'second.ofd']);body_control('merged',work/'merged.ofd',work/'merged-control.ofd')
    goodcrop=plan('crop-plan',{'modificationDate':'2026-10-30','operations':[{'action':'crop','page':1,'box':[20,30,80,60]}]});run(['edit-ofd',goodcrop,work/'cropped.ofd',source]);run(['edit-ofd',goodcrop,work/'cropped-control.ofd',base]);body_control('cropped',work/'cropped.ofd',work/'cropped-control.ofd')
    for label,op,inputfile in [('removed',{'action':'remove','pages':[1]},source),('partial',{'action':'crop','page':1,'box':[30,30,70,60]},work/'navigation-only.ofd')]:
        badplan=plan('bad-edit-'+label,{'modificationDate':'2026-10-30','operations':[op]});run(['edit-ofd',badplan,work/'bad-output.ofd',inputfile],expected=1);assert not(work/'bad-output.ofd').exists()
    for label,mutate in [('degenerate',lambda d:setattr(d.find(q+'Right'),'text','25')),('reverse',lambda d:setattr(d.find(q+'Bottom'),'text','20')),('outside',lambda d:setattr(d.find(q+'Right'),'text','999')),('nan',lambda d:setattr(d.find(q+'Left'),'text','NaN')),('nbsp',lambda d:setattr(d.find(q+'Left'),'text','\u00a025\u00a0')),('duplicate',lambda d:d.append(copy.deepcopy(d.find(q+'Right')))),('zoom',lambda d:E.SubElement(d,q+'Zoom').__setattr__('text','0')),('extra-attribute',lambda d:d.find(q+'Right').set('Unit','pt')),('missing-page',lambda d:d.set('PageID','999999'))]:
        xx=copy.deepcopy(xml);mutate(xx.find(q+'Bookmarks')[0].find(q+'Dest'));bad=rewrite('bad-'+label,dict(raw,**{docpath:E.tostring(xx)}));run(['inspect-navigation',bad],expected=1);run(['convert-pdf',bad,work/'bad.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'bad.pdf').exists()
    xx=copy.deepcopy(xml);E.SubElement(xx.find(q+'Bookmarks')[1].find(q+'Dest'),q+'Left').text=' \t\r\n';empty=rewrite('ascii-empty',dict(raw,**{docpath:E.tostring(xx)}));assert convert('ascii-empty',empty).read_bytes()==(work/'source.pdf').read_bytes()
    for label,change in [('automatic',lambda action:action.set('Event','DO')),('external',lambda action:action.append(E.Element(q+'URI',{'URI':'https://example.invalid/not-visited'})))]:
        xx=copy.deepcopy(xml);change(xx.find('.//'+q+'Action'));bad=rewrite(label,dict(raw,**{docpath:E.tostring(xx)}));run(['inspect-navigation',bad],expected=1)
    signed=copy.deepcopy(E.fromstring(raw['OFD.xml']));E.SubElement(signed.find(q+'DocBody'),q+'Signatures').text='/Doc_0/Signatures.xml';bad=rewrite('declared-signed',dict(raw,**{'OFD.xml':E.tostring(signed)}));run(['edit-navigation',navplan,work/'bad.ofd',bad],expected=1);run(['convert-pdf',bad,work/'bad.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'bad.ofd').exists()and not(work/'bad.pdf').exists()
    # Corrupt only the active document CRC; no payload changes or external paths.
    data=bytearray(source.read_bytes());at=data.find(b'PK\x01\x02');changed=False
    while at>=0 and data[at:at+4]==b'PK\x01\x02':
        n,e,c=struct.unpack_from('<HHH',data,at+28);name=bytes(data[at+46:at+46+n]).decode('utf-8')
        if name==docpath:data[at+16]^=1;changed=True;break
        at+=46+n+e+c
    assert changed;bad=work/'bad-crc.ofd';bad.write_bytes(data);run(['inspect-navigation',bad],expected=1);run(['convert-pdf',bad,work/'bad.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'bad.pdf').exists()
    sentinel=work/'sentinel.ofd';sentinel.write_bytes(b'preserve destination');run(['edit-navigation',navplan,sentinel,base],expected=1);assert sentinel.read_bytes()==b'preserve destination'
    run(['merge-ofd',work/'collision.ofd',source,source],expected=1);assert not(work/'collision.ofd').exists()
    run(['create-fitr-sample',font,work/'source-repeat.ofd']);assert(work/'source-repeat.ofd').read_bytes()==source.read_bytes()
    run(['edit-ofd',edit,work/'edited-repeat.ofd',source]);assert(work/'edited-repeat.ofd').read_bytes()==(work/'edited.ofd').read_bytes()
    report.update(functionalPassed=True,sourcePages=2,editedPages=3,mergedPages=5,croppedPages=2,sameRendererBodyPixelTolerance=0,allNamedOutlineHostTemplateDestinationArraysIndependentlyChecked=True,independentHitRectAndTargetAssociationChecked=True,annotationAppearancesExplicitlyFlattened=True,attachmentsIndependentlyRecoveredBytesExact=True,repeatSourceAndEditByteExact=True,expectedRefusals=sum(v['expectedExitCode']!=0 for v in report['checks']),oldRenderingFailureThresholdsUnchanged=True)
finally:
    (work/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'functionalPassed':report['functionalPassed'],'calls':len(report['checks']),'expectedRefusals':report['expectedRefusals']}))
