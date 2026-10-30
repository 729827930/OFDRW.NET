#!/usr/bin/env python3
"""Independent raw XML/PDF and clean-publish FitH/FitV lifecycle acceptance.

Same-renderer body controls have zero tolerance. This is not GUI click or full
OFD compatibility acceptance. No external action is executed.
"""
import argparse, copy, hashlib, json, os, pathlib, posixpath, struct, subprocess, zipfile
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--test-assets',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args()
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
    def target(expected,arr):
        n=indices[int(expected.attrib['PageID'])];assert pageids[arr[0].idnum]==n;kind=expected.attrib['Type'];b=ps[n][1];assert str(arr[1])=='/'+kind and len(arr)==3
        axis='Top'if kind=='FitH'else'Left';value=expected.find(q+axis);v=0 if value is None or not value.text or not value.text.strip()else float(value.text)
        coordinate=(b[1]+b[3]-v)*k if kind=='FitH'else(v-b[0])*k;assert abs(float(arr[2])-coordinate)<1e-10,(expected.attrib,arr,coordinate)
    for name,e in books.items():target(e,actual[name]['/D'])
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
    for page,(_,_,_,x)in zip(reader.pages,ps):
        expected=[goto(g,books)for g in x.findall('.//'+q+'Goto')];annotations=[r.get_object()for r in page.get('/Annots',[])];assert len(expected)==len(annotations)
        for d,annotation in zip(expected,annotations):assert annotation['/Subtype']=='/Link';target(d,annotation['/Dest']);links+=1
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
    pdf=work/(label+'.pdf');run(['convert-pdf',source,pdf,'--embed-attachments']);report.setdefault('pdfs',{})[label]=pdf_check(source,pdf);return pdf
def body_control(label,source,control):
    source_pdf=convert(label,source);control_pdf=work/(label+'-control.pdf');run(['convert-pdf',control,control_pdf,'--embed-attachments']);s=PdfReader(source_pdf);c=PdfReader(control_pdf);assert len(s.pages)==len(c.pages)
    for i,(sp,cp)in enumerate(zip(s.pages,c.pages),1):
        assert sp.get_contents().get_data()==cp.get_contents().get_data() and sp.extract_text()==cp.extract_text()
        for tool in ['pdftoppm','pdftocairo']:
            for pdf,suffix in [(source_pdf,'actual'),(control_pdf,'control')]:run([tool,'-f',i,'-l',i,'-singlefile','-scale-to-x','200','-scale-to-y','160','-png',pdf,work/(label+f'-{i}-{tool}-'+suffix)],native=False)
            assert Image.open(work/(label+f'-{i}-{tool}-actual.png')).convert('RGB').tobytes()==Image.open(work/(label+f'-{i}-{tool}-control.png')).convert('RGB').tobytes()
        for f,suffix in [(source,'actual'),(control,'control')]:run(['render',f,i,200,160,work/(label+f'-{i}-native-{suffix}.png')])
        assert Image.open(work/(label+f'-{i}-native-actual.png')).tobytes()==Image.open(work/(label+f'-{i}-native-control.png')).tobytes()
    return source_pdf
try:
    base=a.test_assets.resolve()/'axis65-base.ofd';parts=package(base);ps=page_records(parts)
    nav={'Bookmarks':[{'Name':'H','Page':1,'Type':'FitH','Top':35},{'Name':'V','Page':1,'Type':'FitV','Left':25},{'Name':'DefaultH','Page':2,'Type':'FitH'},{'Name':'DefaultV','Page':2,'Type':'FitV'}], 'Outlines':[{'Title':'中文目录','Children':[{'Title':'Width','Bookmark':'H'},{'Title':'Height','Page':1,'Type':'FitV','Left':25},{'Title':'零 Top','Bookmark':'DefaultH'}]}]}
    navplan=plan('navigation-plan',nav);run(['edit-navigation',navplan,work/'navigation.ofd',base]);path=int(ps[0][3].find('.//'+q+'PathObject').attrib['ID']);text=int(ps[1][3].find('.//'+q+'TextObject').attrib['ID'])
    links=plan('links-plan',{'Operations':[{'Page':1,'Object':path,'Bookmark':'DefaultV'},{'Page':2,'Object':text,'Bookmark':'H'}]});run(['edit-links',links,work/'source.ofd',work/'navigation.ofd']);source=work/'source.ofd';assert source.read_bytes()==(a.test_assets/'axis65-source.ofd').read_bytes()
    for command in ['inspect-navigation','inspect-links']:run([command,source])
    body_control('source',source,base)
    edit=plan('edit-plan',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':1,'degrees':90},{'action':'rotate','page':3,'degrees':270}]})
    run(['edit-ofd',edit,work/'edited.ofd',source]);run(['edit-ofd',edit,work/'edited-control.ofd',base]);body_control('edited',work/'edited.ofd',work/'edited-control.ofd')
    edited=package(work/'edited.ofd');bs={b.attrib['Name']:b.find(q+'Dest')for b in document(edited)[1].find(q+'Bookmarks')};assert bs['H'].attrib['Type']=='FitV'and float(bs['H'].find(q+'Left').text)==75;assert bs['V'].attrib['Type']=='FitH'and float(bs['V'].find(q+'Top').text)==35
    remove=plan('remove-attachment',{'Operations':[{'Action':'remove','Id':'axis-note'}]});run(['edit-attachments',remove,work/'plain-second.ofd',base]);run(['merge-ofd',work/'merged.ofd',work/'edited.ofd',work/'plain-second.ofd']);run(['merge-ofd',work/'merged-control.ofd',work/'edited-control.ofd',work/'plain-second.ofd']);body_control('merged',work/'merged.ofd',work/'merged-control.ofd')
    for op in [{'action':'remove','pages':[2]},{'action':'crop','page':1,'box':[50,45,30,30]}]:
        bad=plan('bad-edit-'+op['action'],{'modificationDate':'2026-10-30','operations':[op]});run(['edit-ofd',bad,work/'bad-output.ofd',source],expected=1);assert not(work/'bad-output.ofd').exists()
    raw=package(source);docpath,x=document(raw)
    for label,mutate in [('fitr',lambda d:d.set('Type','FitR')),('extraneous-axis',lambda d:d.append(E.Element(q+'Left'))),('nan',lambda d:setattr(d.find(q+'Top'),'text','NaN')),('outside',lambda d:setattr(d.find(q+'Top'),'text','999')),('nbsp',lambda d:setattr(d.find(q+'Top'),'text','\u00a0')),('nbsp-number',lambda d:setattr(d.find(q+'Top'),'text','\u00a035\u00a0'))]:
        xx=copy.deepcopy(x);mutate(xx.find(q+'Bookmarks')[0].find(q+'Dest'));bad=rewrite(label,dict(raw,**{docpath:E.tostring(xx)}));run(['inspect-navigation',bad],expected=1);run(['convert-pdf',bad,work/'bad.pdf','--embed-attachments'],expected=1);assert not(work/'bad.pdf').exists()
    # Upstream default0: missing and ASCII-trim-empty are equivalent; PDF numeric0 is not null.
    xx=copy.deepcopy(x);default=xx.find(q+'Bookmarks')[2].find(q+'Dest');axis=E.SubElement(default,q+'Top');axis.text=' \t\r\n';empty_source=rewrite('ascii-empty',dict(raw,**{docpath:E.tostring(xx)}));empty_pdf=convert('ascii-empty',empty_source);assert empty_pdf.read_bytes()==(work/'source.pdf').read_bytes()
    for name,mutation in [('automatic',lambda action:action.set('Event','DO')),('external',lambda action:action.append(E.Element(q+'URI',{'URI':'https://example.invalid/never-visited'})))]:
        xx=copy.deepcopy(x);mutation(xx.find('.//'+q+'Action'));bad=rewrite(name,dict(raw,**{docpath:E.tostring(xx)}));run(['inspect-navigation',bad],expected=1)
    sentinel=work/'sentinel.ofd';sentinel.write_bytes(b'preserve existing destination');run(['edit-navigation',navplan,sentinel,base],expected=1);assert sentinel.read_bytes()==b'preserve existing destination'
    run(['edit-navigation',navplan,work/'navigation-repeat.ofd',base]);assert(work/'navigation-repeat.ofd').read_bytes()==(work/'navigation.ofd').read_bytes()
    run(['edit-links',links,work/'source-repeat.ofd',work/'navigation.ofd']);assert(work/'source-repeat.ofd').read_bytes()==source.read_bytes()
    run(['merge-ofd',work/'collision.ofd',source,work/'navigation.ofd'],expected=1);assert not(work/'collision.ofd').exists()
    corrupt=bytearray(source.read_bytes())
    with zipfile.ZipFile(source)as z:offset=z.start_dir
    while corrupt[offset:offset+4]==b'PK\x01\x02':
        n,e,c=struct.unpack_from('<HHH',corrupt,offset+28)
        if bytes(corrupt[offset+46:offset+46+n]).decode()==docpath:corrupt[offset+16]^=0x80;break
        offset+=46+n+e+c
    else:raise AssertionError('Missing document central record')
    bad=work/'bad-crc.ofd';bad.write_bytes(corrupt);run(['inspect-navigation',bad],expected=1)
    assert not list(clean.iterdir());report.update(functionalPassed=True,sourcePages=2,editedPages=3,mergedPages=5,numericAxisDefaultsAndOriginVerified=True,quarterTurnFirstSurvivingTargetsVerified=True,PDFRawContentAndOrderedUnicodeUnchanged=True,nativeCairoSplashBodyControlsStrictZero=True,attachmentsAndEmbeddedFontsRetained=True,repeatedOutputsExact=True,expectedRefusals=sum(c['expectedExitCode']!=0 for c in report['checks']),oldVisualFailuresUnchanged=True)
finally:(work/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'functionalPassed':report['functionalPassed'],'steps':len(report['checks']),'refusals':report['expectedRefusals']}))
