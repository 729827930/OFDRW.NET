#!/usr/bin/env python3
"""Published attachment lifecycle with independent XML, PDF streams/navigation and pixel controls."""
import argparse,hashlib,json,os,subprocess,posixpath,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

NS='{http://www.ofdspec.org/2016}'
def run(published,output,font,legacy_baseline=None):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr);calls.append(dict(label=label,args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr;return r
    def plan(name,data):p=output/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False));return p
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    def unchanged(before,after):
        a=parts(before);b=parts(after);assert set(a)<=set(b)
        for n in a:
            if n!='Doc_0/Document.xml':assert a[n]==b[n],n
        x=E.fromstring(a['Doc_0/Document.xml']);y=E.fromstring(b['Doc_0/Document.xml'])
        for root in [x,y]:
            for e in list(root):
                if e.tag==NS+'Attachments':root.remove(e)
        assert E.tostring(x)==E.tostring(y)
    def attachments(path):
        d=parts(path);root=E.fromstring(d['Doc_0/Document.xml']);p=root.find(NS+'Attachments')
        if p is None:return[]
        index=posixpath.normpath(posixpath.join('Doc_0',p.text.strip())) if not p.text.startswith('/')else p.text.strip('/');rows=[]
        assert list(root).index(p)<list(root).index(root.find(NS+'CustomTags'))
        for e in E.fromstring(d[index]):
            loc=e.find(NS+'FileLoc').text;part=loc.strip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(index),loc));rows.append((e.attrib,d[part]))
        return rows
    call('base',['create-writer-links',font,output/'base.ofd','--grouped'])
    nav=plan('nav',dict(Bookmarks=[dict(Name='章节',Page=2,Type='XYZ',Left=20,Top=30,Zoom=1.5)],Outlines=[dict(Title='目录',Bookmark='章节',Children=[dict(Title='返回',Page=1)])]))
    call('nav',['edit-navigation',nav,output/'nav.ofd',output/'base.ofd'])
    data=b"<invoice xmlns='urn:owned'>\xe4\xb8\xad\xe6\x96\x87</invoice>\n";schema=b"<schema xmlns='http://www.w3.org/2001/XMLSchema'/>\n";payload='中文附件\n'.encode();replacement=b'\x00\xff\x07'
    for n,b in [('data.xml',data),('schema.xml',schema),('payload.bin',payload),('empty.bin',b''),('replacement.bin',replacement)]: (output/n).write_bytes(b)
    tags=plan('tags',dict(entries=[dict(typeId='urn:invoice',nameSpace='urn:owned',payload=1,schema=2)]));call('tags',['edit-custom-tags',tags,output/'tagged.ofd',output/'nav.ofd',output/'data.xml',output/'schema.xml'])
    add=plan('add',dict(Operations=[dict(Action='add',Id='opaque/一',Name='../中文.xml',Payload=0,Usage='report'),dict(Action='add',Id='repeat',Name='../中文.xml',Payload=0),dict(Action='add',Id='empty',Name='../中文.xml',Payload=1)]))
    call('add',['edit-attachments',add,output/'added.ofd',output/'tagged.ofd',output/'payload.bin',output/'empty.bin']);unchanged(output/'tagged.ofd',output/'added.ofd');rows=attachments(output/'added.ofd');assert[r[0]['ID']for r in rows]==['opaque/一','repeat','empty']and[r[1]for r in rows]==[payload,payload,b'']
    meta=plan('meta',dict(Operations=[dict(Action='metadata',Id='opaque/一',Name='重命名.xml',Visible=False,Format='arbitrary-label')]))
    call('meta',['edit-attachments',meta,output/'metadata.ofd',output/'added.ofd']);unchanged(output/'added.ofd',output/'metadata.ofd');assert attachments(output/'metadata.ofd')[0][1]==payload
    replace=plan('replace',dict(Operations=[dict(Action='replace',Id='opaque/一',Name='替换.bin',Payload=0)]))
    call('replace',['edit-attachments',replace,output/'replaced.ofd',output/'metadata.ofd',output/'replacement.bin']);unchanged(output/'metadata.ofd',output/'replaced.ofd');assert[r[1]for r in attachments(output/'replaced.ofd')]==[replacement,payload,b'']
    remove=plan('remove',dict(Operations=[dict(Action='remove',Id=v)for v in ['opaque/一','repeat','empty']]))
    call('remove',['edit-attachments',remove,output/'removed.ofd',output/'replaced.ofd']);unchanged(output/'replaced.ofd',output/'removed.ofd');assert not attachments(output/'removed.ofd')
    def read_pdf(path,expected):
        with PdfReader(path)as p:
            assert[(page.extract_text()or'').replace(' ','').strip()for page in p.pages]==['中文测试','中文'];assert[len(page.get('/Annots',[]))for page in p.pages]==[3,1]
            dest=p.named_destinations['章节'];assert p.get_destination_page_number(dest)==1 and dest.typ=='/XYZ';assert p.outline[0].title=='目录'and p.get_destination_page_number(p.outline[0])==1
            streams=[];custom=[];efs=p.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names']
            for i in range(0,len(efs),2):
                spec=efs[i+1].get_object();raw=spec['/EF']['/F'].get_object().get_data()
                if '/OfdAttachment'in spec:
                    m=E.fromstring(str(spec['/OfdAttachment']['/XML']));streams.append((m.attrib['ID'],raw,spec['/EF'].raw_get('/F')))
                else:custom.append(raw)
            assert[(i,b)for i,b,_ in streams]==expected and sorted(custom)==sorted([data,schema])
            if len(expected)==3 and expected[0][1]==expected[1][1]:assert streams[0][2]==streams[1][2]
            indexes={(page.indirect_reference.idnum,page.indirect_reference.generation):i for i,page in enumerate(p.pages)}
            return[[(list(map(float,a.get_object()['/Rect'])),a.get_object()['/Dest'][1],indexes[(a.get_object()['/Dest'][0].idnum,a.get_object()['/Dest'][0].generation)],list(a.get_object()['/Dest'][2:]))for a in page.get('/Annots',[])]for page in p.pages]
    signatures=[]
    for label,expected in [('tagged',[]),('added',[('opaque/一',payload),('repeat',payload),('empty',b'')]),('replaced',[('opaque/一',replacement),('repeat',payload),('empty',b'')]),('removed',[])]:
        args=['convert-pdf',output/(label+'.ofd'),output/(label+'.pdf'),'--embed-custom-tags']
        if expected:args.append('--embed-attachments')
        call(label+'-pdf',args);signatures.append(read_pdf(output/(label+'.pdf'),expected))
    assert all(s==signatures[0]for s in signatures)
    for label in ['tagged','added']:
        call(label+'-png',['render',output/(label+'.ofd'),1,240,160,output/(label+'.png')])
    assert Image.open(output/'tagged.png').convert('RGB').tobytes()==Image.open(output/'added.png').convert('RGB').tobytes()
    call('consent',['convert-pdf',output/'added.ofd',output/'no-consent.pdf','--embed-attachments'],1);assert not(output/'no-consent.pdf').exists()
    old=(output/'added.ofd').read_bytes();call('overwrite',['edit-attachments',meta,output/'added.ofd',output/'added.ofd'],1);assert(output/'added.ofd').read_bytes()==old
    call('duplicate',['edit-attachments',add,output/'duplicate.ofd',output/'added.ofd',output/'payload.bin',output/'empty.bin'],1);assert not(output/'duplicate.ofd').exists()
    edit=plan('edit',dict(operations=[dict(action='reorder',pages=[2,1]),dict(action='rotate',page=1,degrees=90)],modificationDate='2026-11-02'))
    call('retain-businessXML-refusal',['edit-ofd',edit,output/'unsupported.ofd',output/'added.ofd'],1);assert not(output/'unsupported.ofd').exists()
    clear=plan('clear',dict(entries=[]));call('clear',['edit-custom-tags',clear,output/'cleared.ofd',output/'added.ofd']);call('edit',['edit-ofd',edit,output/'edited.ofd',output/'cleared.ofd']);assert[r[1]for r in attachments_without_tags(output/'edited.ofd')]==[payload,payload,b'']
    call('edited-pdf',['convert-pdf',output/'edited.ofd',output/'edited.pdf','--embed-attachments'])
    if legacy_baseline:
        call('legacy',['create-container-sample',font,output/'legacy.ofd','--baseline']);assert(output/'legacy.ofd').read_bytes()==legacy_baseline.read_bytes()
    raw=sum(p.stat().st_size for p in output.rglob('*')if p.is_file());assert raw<1024*1024 and not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    report=dict(passed=True,actualPublishedCLI=True,originalNavigationAndCustomPartsExact=True,attachmentLifecycleExact=True,canonicalChildOrder=True,independentPDFEmbeddedBytesAndUnicodeAndLinksExact=True,duplicatePayloadStreamsShared=True,nativeBodyPixelsUnchanged=True,unsafeOrUnconsentedOperationsRefused=True,explicitClearThenPageEditsPassed=True,legacyRawBytesExact=legacy_baseline is not None,rawOutputBytes=raw,HTMLProbeCalls=0,browserCalls=0,GUIValidated=False,fullVisualAcceptancePassed=False,calls=calls)
    report['rawOutputBytesIncludingReport']=0
    while True:
        encoded=(json.dumps(report,ensure_ascii=False,indent=2)+'\n').encode();total=raw+len(encoded)
        if report['rawOutputBytesIncludingReport']==total:break
        report['rawOutputBytesIncludingReport']=total
    assert total<1024*1024
    (output/'report.json').write_bytes(encoded);assert sum(p.stat().st_size for p in output.rglob('*')if p.is_file())==total
    print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
def attachments_without_tags(path):
    with zipfile.ZipFile(path)as z:
        d=E.fromstring(z.read('Doc_0/Document.xml'));loc=d.find(NS+'Attachments').text;p=loc.strip('/')if loc.startswith('/')else posixpath.normpath('Doc_0/'+loc);rows=[]
        for e in E.fromstring(z.read(p)):
            loc=e.find(NS+'FileLoc').text;n=loc.strip('/')if loc.startswith('/')else posixpath.normpath(posixpath.dirname(p)+'/'+loc);rows.append((e.attrib,z.read(n)))
        return rows
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--font',type=Path);p.add_argument('--legacy-baseline',type=Path);a=p.parse_args();font=a.font or Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf';run(a.published.resolve(),a.output.resolve(),font.resolve(),a.legacy_baseline.resolve()if a.legacy_baseline else None)
