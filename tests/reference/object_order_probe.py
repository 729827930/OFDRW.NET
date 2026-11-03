#!/usr/bin/env python3
"""Offline clean-publication object-order acceptance; independent ZIP/XML/PDF/pixels.

The original raster failures elsewhere remain failures. This probe's new gate is
exact opaque interior colours and no changed native pixels beyond the analytic
overlap plus one coverage-edge pixel, not whole-document raster equivalence.
"""
import argparse, collections, copy, hashlib, importlib.metadata, json, os, posixpath, shutil, subprocess, zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

NS='{http://www.ofdspec.org/2016}'
def run(published,output,font,smoke=False,java_root=None):
    assert not output.exists();output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(name,args,expected=0):
        result=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(name+'.stdout')).write_bytes(result.stdout);(output/(name+'.stderr')).write_bytes(result.stderr)
        calls.append(dict(label=name,exitCode=result.returncode,expected=expected))
        assert result.returncode==expected and b'Unhandled exception'not in result.stderr,(name,result.stderr)
        return result
    def plan(name,value):p=output/(name+'.json');p.write_text(json.dumps(value,ensure_ascii=False));return p
    def parts(path):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
            return {n:z.read(n)for n in z.namelist()}
    def containers(page):
        # Independent explicit schema walk; the oracle below uses upstream Java's typed list.
        out=[]
        def visit(e):
            out.append((e.tag.removeprefix(NS),int(e.attrib['ID']),[int(c.attrib['ID'])for c in e]))
            for c in e:
                if c.tag==NS+'PageBlock':visit(c)
        for layer in page.findall('./'+NS+'Content/'+NS+'Layer'):visit(layer)
        return out
    call('create',['create-order-sample',output/'before.ofd',font]);before=parts(output/'before.ofd')
    docroot=E.fromstring(before['OFD.xml']).find('./'+NS+'DocBody/'+NS+'DocRoot').text.strip();doc=E.fromstring(before[docroot]);pages=doc.find(NS+'Pages');pagepaths=[posixpath.normpath(posixpath.join(posixpath.dirname(docroot),p.attrib['BaseLoc']))for p in pages];assert len(pagepaths)==2
    page=E.fromstring(before[pagepaths[0]]);main=page.find('./'+NS+'Content/'+NS+'Layer/'+NS+'PageBlock');assert main is not None
    mainid=int(main.attrib['ID']);original=[int(e.attrib['ID'])for e in main];assert len(original)==4
    reverse=list(reversed(original));spec=dict(operations=[dict(page=1,container=mainid,order=reverse)])
    edit=plan('reverse',spec);inspection=json.loads(call('inspect',['inspect-object-order',output/'before.ofd',1]).stdout)
    assert any(g['Id']==mainid and g['Children']==original for g in inspection['Containers'])
    call('reverse',['edit-object-order',edit,output/'after.ofd',output/'before.ofd']);after=parts(output/'after.ofd');assert before.keys()==after.keys()
    for n in before:
        if n!=pagepaths[0]:assert before[n]==after[n],n
    changed=E.fromstring(after[pagepaths[0]]);modified=changed.find('./'+NS+'Content/'+NS+'Layer/'+NS+'PageBlock');assert[int(e.attrib['ID'])for e in modified]==reverse
    items={int(e.attrib['ID']):e for e in list(modified)}
    for e in list(modified):modified.remove(e)
    for i in original:modified.append(items[i])
    assert E.tostring(changed)==E.tostring(page),'Only immediate sibling order may change'
    call('repeat',['edit-object-order',edit,output/'repeated.ofd',output/'after.ofd']);assert parts(output/'repeated.ofd')==after
    restore=plan('restore',dict(operations=[dict(page=1,container=mainid,order=original)]));call('restore',['edit-object-order',restore,output/'restored.ofd',output/'after.ofd']);restored=parts(output/'restored.ofd');assert E.tostring(E.fromstring(restored[pagepaths[0]]))==E.tostring(page)
    for n in before:
        if n!=pagepaths[0]:assert restored[n]==before[n]
    pdf_records=[];pixel_records=[]
    for name,expected_text,colour in [('before','中文测试OFD中文',(30,70,220)),('after','OFD中文中文测试',(220,30,40))]:
        call(name+'-pdf',['convert-pdf',output/(name+'.ofd'),output/(name+'.pdf'),'--embed-custom-tags','--embed-attachments'])
        p=PdfReader(output/(name+'.pdf'));assert len(p.pages)==2
        texts=[''.join((v.extract_text()or'').split())for v in p.pages];assert texts==[expected_text,'中文'],texts
        positions=[]
        def text_visit(text,cm,tm,font,size):
            text=''.join(text.split())
            if text:positions.append((text,tuple(map(float,cm)),tuple(map(float,tm)),float(size)))
        p.pages[0].extract_text(visitor_text=text_visit)
        names=p.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'];embedded=[]
        for i in range(0,len(names),2):embedded.append(names[i+1].get_object()['/EF']['/F'].get_object().get_data())
        assert b'<order xmlns=\'urn:order\'>\xe4\xb8\xad\xe6\x96\x87\xe5\x8e\x9f\xe5\xa7\x8b\xe6\x95\xb0\xe6\x8d\xae</order>'in embedded
        assert '原始载荷\n'.encode()in embedded
        root=p.trailer['/Root'];annots=[a.get_object()for a in p.pages[0].get('/Annots',[])];assert len(annots)==1
        assert annots[0]['/Subtype']=='/Link'and annots[0]['/Dest'][1]=='/Fit'
        assert annots[0]['/Dest'][0].idnum==p.pages[1].indirect_reference.idnum
        assert abs(float(p.pages[0].mediabox.width)-120*72/25.4)<1e-7 and abs(float(p.pages[0].mediabox.height)-90*72/25.4)<1e-7
        pdf_records.append(dict(name=name,text=texts,positions=positions,embedded=sorted(hashlib.sha256(b).hexdigest()for b in embedded),linkRect=list(map(float,annots[0]['/Rect']))));p.close()
        call(name+'-native',['render',output/(name+'.ofd'),1,480,360,output/(name+'.png')]);image=Image.open(output/(name+'.png')).convert('RGB');assert image.size==(480,360)
        for x in range(136,145):
            for y in range(116,125):assert image.getpixel((x,y))==colour
        pixel_records.append(dict(renderer='native',name=name,centreRGB=list(image.getpixel((140,120))),zeroToleranceInterior=True))
        if not smoke:
            for label,tool in [('Splash',shutil.which('pdftoppm')),('Cairo',shutil.which('pdftocairo'))]:
                assert tool,'Required independent renderer unavailable'
                target=output/(name+'-'+label);r=subprocess.run([tool,'-singlefile','-png','-scale-to-x','480','-scale-to-y','360',str(output/(name+'.pdf')),str(target)],capture_output=True,timeout=120)
                (output/(name+'-'+label+'.stderr')).write_bytes(r.stderr);assert r.returncode==0
                im=Image.open(target.with_suffix('.png')).convert('RGB');assert im.size==(480,360)
                for x in range(136,145):
                    for y in range(116,125):assert im.getpixel((x,y))==colour
                pixel_records.append(dict(renderer=label,name=name,centreRGB=list(im.getpixel((140,120))),zeroToleranceInterior=True))
    assert sorted(pdf_records[0]['positions'],key=repr)==sorted(pdf_records[1]['positions'],key=repr),'PDF Unicode positions must not move/duplicate'
    assert pdf_records[0]['embedded']==pdf_records[1]['embedded']and pdf_records[0]['linkRect']==pdf_records[1]['linkRect']
    a=Image.open(output/'before.png').convert('RGB');b=Image.open(output/'after.png').convert('RGB');changed_pixels=0
    for y in range(360):
        for x in range(480):
            if a.getpixel((x,y))!=b.getpixel((x,y)):
                changed_pixels+=1;assert 99<=x<=240 and 79<=y<=160,'Native geometry changed outside overlap coverage edge'
    assert changed_pixels>1000
    call('overwrite',['edit-object-order',edit,output/'after.ofd',output/'before.ofd'],1);assert parts(output/'after.ofd')==after
    malformed=plan('duplicate',dict(operations=[dict(page=1,container=mainid,order=[reverse[0]]*len(reverse))]));call('duplicate',['edit-object-order',malformed,output/'invalid.ofd',output/'before.ofd'],1);assert not(output/'invalid.ofd').exists()
    if not smoke:
        for label,operation in [('missing',dict(page=1,container=999999,order=reverse)),('incomplete',dict(page=1,container=mainid,order=reverse[:-1])),('foreign',dict(page=1,container=mainid,order=[999999,*reverse[1:]])),('page',dict(page=0,container=mainid,order=reverse))]:
            call(label,['edit-object-order',plan(label,dict(operations=[operation])),output/(label+'.ofd'),output/'before.ofd'],1);assert not(output/(label+'.ofd')).exists()
        signed=output/'signed.ofd'
        with zipfile.ZipFile(signed,'x',zipfile.ZIP_DEFLATED)as z:
            for n,data in before.items():
                if n=='OFD.xml':
                    x=E.fromstring(data);E.SubElement(x.find(NS+'DocBody'),NS+'Signatures').text='must-not-follow';data=E.tostring(x,encoding='utf-8',xml_declaration=True)
                z.writestr(n,data)
        call('signed',['edit-object-order',edit,output/'invalid-signed.ofd',signed],1);assert not(output/'invalid-signed.ofd').exists()
        # Original Java package reader and typed getPageBlocks traversal.
        assert java_root is not None
        classes=output/'java-classes';classes.mkdir();tmp=output/'java-temp';tmp.mkdir()
        source=Path(__file__).with_name('ObjectOrderOracle.java')
        # The installed runtime exposes javac as a module; list pinned local JARs
        # explicitly, because compiler-module arguments do not get launcher globs.
        jars=sorted((java_root/'lib').glob('*.jar'));assert jars
        classpath=os.pathsep.join(map(str,[java_root/'classes',*jars]))
        result=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',classpath,'-d',str(classes),str(source)],capture_output=True,timeout=120);(output/'javac.stderr').write_bytes(result.stderr);assert result.returncode==0,result.stderr
        for name in ['before','after']:
            result=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+classpath,'ObjectOrderOracle',str(output/(name+'.ofd'))],capture_output=True,timeout=120)
            (output/(name+'-java.stdout')).write_bytes(result.stdout);(output/(name+'-java.stderr')).write_bytes(result.stderr);assert result.returncode==0,result.stderr
            lines=result.stdout.decode().strip().splitlines();assert lines[0]=='pages=2'
            expected=containers(E.fromstring((before if name=='before'else after)[pagepaths[0]]));parsed=[]
            for line in lines[1:]:kind,ident,ids=line.split(':');parsed.append((kind,int(ident),list(map(int,ids.split(',')))if ids else[]))
            assert parsed==expected,(name,parsed,expected)
    assert not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    raw=sum(p.stat().st_size for p in output.rglob('*')if p.is_file());assert raw<2*1024**2
    report=dict(passed=True,actualCleanPublishedCLI=True,onlySelectedPagePartChanged=True,allIDsParentageCoordinatesAndUnrelatedPartsPreserved=True,
                independentZIPXMLAndPDF=True,expectedUnicodeOrderBefore='中文测试OFD中文',expectedUnicodeOrderAfter='OFD中文中文测试',
                independentUnicodeTextNoDuplicationAndPositionsUnchanged=True,attachmentsCustomXMLAndLinkDestinationPreserved=True,
                unchangedNativePixelsOutsideAnalyticOverlapPlusOneCoveragePixel=True,changedNativePixels=changed_pixels,
                opaqueInteriorZeroTolerance=True,actualJavaTypedTraversal=not smoke,smoke=smoke,pixels=pixel_records,pdf=pdf_records,
                atomicFailuresAndRepeatPassed=True,GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,fullVisualAcceptancePassed=False,
                rawOutputBytesBeforeReport=raw,testToolVersions={n:importlib.metadata.version(n)for n in ['pypdf','Pillow']},calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
    print(json.dumps({k:v for k,v in report.items()if k not in ['calls','pdf','pixels']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--font',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path)
    a=p.parse_args();font=a.font or Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    run(a.published.resolve(),a.output.resolve(),font.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None)
