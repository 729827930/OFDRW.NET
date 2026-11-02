#!/usr/bin/env python3
"""Published navigation edits on a Chinese business-XML document; offline independent checks."""
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

NS='{http://www.ofdspec.org/2016}'
def run(published,baseline,output):
    assert json.loads((baseline/'report.json').read_bytes())['passed']
    source=baseline/'added.ofd';before_pdf=baseline/'added.pdf'
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(name,args,expected=0):
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(name+'.stdout')).write_bytes(r.stdout);(output/(name+'.stderr')).write_bytes(r.stderr);calls.append(dict(label=name,exitCode=r.returncode,expected=expected))
        assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(name,r.stderr);return r
    def plan(name,data):p=output/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False));return p
    def parts(p):
        with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    original=parts(source)
    def preserved(p,reference=original):
        actual=parts(p);assert actual.keys()==reference.keys()
        for n in reference:
            if n!='Doc_0/Document.xml':assert actual[n]==reference[n],n
        a=E.fromstring(reference['Doc_0/Document.xml']);b=E.fromstring(actual['Doc_0/Document.xml'])
        for root in[a,b]:
            for e in list(root):
                if e.tag in[NS+'Outlines',NS+'Bookmarks']:root.remove(e)
        assert E.tostring(a)==E.tostring(b)
        return actual
    update=plan('update',dict(Bookmarks=[dict(Name='章节',Page=1,Type='XYZ',Left=20,Top=30,Zoom=1.5)],Outlines=[dict(Title='更新中文目录',Bookmark='章节',Children=[dict(Title='末页 End',Page=2)])]))
    call('update',['edit-navigation',update,output/'updated.ofd',source]);preserved(output/'updated.ofd')
    call('repeat',['edit-navigation',update,output/'repeated.ofd',output/'updated.ofd']);assert parts(output/'repeated.ofd')==parts(output/'updated.ofd')
    clear=plan('clear',dict(Bookmarks=[],Outlines=[]));call('dangling-clear',['edit-navigation',clear,output/'dangling.ofd',output/'updated.ofd'],1);assert not(output/'dangling.ofd').exists()
    hosts=[e for n,b in original.items()if n.endswith('/Content.xml')for e in E.fromstring(b).iter()if e.tag in[NS+'TextObject',NS+'PathObject',NS+'ImageObject']and e.find('.//'+NS+'Bookmark')is not None];assert len(hosts)==1 and hosts[0].find('.//'+NS+'Bookmark').attrib['Name']=='章节'
    unlink=plan('unlink',dict(Operations=[dict(Page=1,Object=int(hosts[0].attrib['ID']),Remove=True)]));call('unlink',['edit-links',unlink,output/'unlinked.ofd',output/'updated.ofd'])
    unlinked=parts(output/'unlinked.ofd');assert unlinked['Doc_0/Document.xml']==parts(output/'updated.ofd')['Doc_0/Document.xml']
    for n in original:
        if not n.endswith('/Content.xml')and n!='Doc_0/Document.xml':assert unlinked[n]==original[n]
    call('clear',['edit-navigation',clear,output/'cleared.ofd',output/'unlinked.ofd']);cleared=preserved(output/'cleared.ofd',unlinked);d=E.fromstring(cleared['Doc_0/Document.xml']);assert d.find(NS+'Bookmarks')is None and d.find(NS+'Outlines')is None and d.find(NS+'CustomTags')is not None
    def pdf(path):
        p=PdfReader(path)
        assert[(x.extract_text()or'').replace(' ','').strip()for x in p.pages]==['中文测试','中文']
        streams=[];names=p.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names']
        for i in range(0,len(names),2):
            f=names[i+1].get_object();streams.append(f['/EF']['/F'].get_object().get_data())
        contents=[page.get_contents().get_data()for page in p.pages]
        indices={(page.indirect_reference.idnum,page.indirect_reference.generation):i for i,page in enumerate(p.pages)}
        links=[]
        for page in p.pages:
            row=[]
            for a in page.get('/Annots',[]):
                a=a.get_object();v=a['/Dest'];row.append(dict(rect=list(map(float,a['/Rect'])),page=indices[(v[0].idnum,v[0].generation)],kind=str(v[1]),axes=list(map(float,v[2:]))))
            links.append(row)
        return p,sorted(streams),contents,links
    old,embedded,contents,links=pdf(before_pdf)
    for name in['updated','cleared']:
        call(name+'-pdf',['convert-pdf',output/(name+'.ofd'),output/(name+'.pdf'),'--embed-custom-tags','--embed-attachments'])
        p,s,c,l=pdf(output/(name+'.pdf'));assert s==embedded and c==contents
        if name=='updated':
            assert [len(v)for v in l]==[3,1]and l[0][1:]==links[0][1:]and l[1]==links[1]and l[0][0]['rect']==links[0][0]['rect']and l[0][0]['page']==0 and l[0][0]['kind']=='/XYZ'
        else:assert l==[links[0][1:],links[1]]
        if name=='updated':
            v=p.named_destinations['章节'];assert p.get_destination_page_number(v)==0 and v.typ=='/XYZ'and abs(float(v.left)-(20-10)*72/25.4)<1e-7 and abs(float(v.top)-(float(p.pages[0].mediabox.height)-(30-20)*72/25.4))<1e-7 and float(v.zoom)==1.5
            assert l[0][0]['axes']==[float(v.left),float(v.top),float(v.zoom)]
            assert p.outline[0].title=='更新中文目录'and p.get_destination_page_number(p.outline[0])==0
        else:assert not p.named_destinations and not p.outline
        p.close()
    old.close()
    call('native',['render',output/'updated.ofd',1,240,160,output/'updated.png']);assert Image.open(output/'updated.png').convert('RGB').tobytes()==Image.open(baseline/'added.png').convert('RGB').tobytes()
    invalid=plan('missing',dict(Bookmarks=[dict(Name='章节',Page=999)],Outlines=[]));call('missing',['edit-navigation',invalid,output/'missing.ofd',source],1);assert not(output/'missing.ofd').exists()
    call('overwrite',['edit-navigation',update,output/'updated.ofd',source],1);assert parts(output/'updated.ofd')==parts(output/'repeated.ofd')
    # Declared custom XML is still not automatically rebound during page operations.
    edit=plan('edit',dict(operations=[dict(action='reorder',pages=[2,1])],modificationDate='2026-11-02'))
    call('page-refusal',['edit-ofd',edit,output/'bad-edit.ofd',output/'updated.ofd'],1);assert not(output/'bad-edit.ofd').exists()
    assert not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    raw=sum(p.stat().st_size for p in output.rglob('*')if p.is_file());assert raw<1024**2
    report=dict(passed=True,actualPublishedCLI=True,sourceSHA256=hashlib.sha256(source.read_bytes()).hexdigest(),rawUnrelatedPartsExact=True,passiveXMLAndSchemaAndAttachmentsExact=True,independentPDFTextContentStreamsAndEmbeddedBytesExact=True,linkRectanglesAndTargetRebindingAndExplicitRemovalChecked=True,updatedDestinationAndOutlineCoordinatesChecked=True,nativeBodyPixelsUnchanged=True,failedTargetsAndOverwriteAtomic=True,pageRebindingStillRefused=True,repeatedEditPassed=True,rawOutputBytes=raw,GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,fullVisualAcceptancePassed=False,calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');assert sum(p.stat().st_size for p in output.rglob('*')if p.is_file())<1024**2
    print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--published',type=Path,required=True);a.add_argument('--baseline',type=Path,required=True);a.add_argument('--output',type=Path,required=True);v=a.parse_args();run(v.published.resolve(),v.baseline.resolve(),v.output.resolve())
