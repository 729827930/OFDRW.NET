#!/usr/bin/env python3
"""Offline actual metadata-only CLI edits; raw ZIP/XML and independent PDF/pixels/Java.
No browser, font discovery, download, timestamp repair or whole-library parity claim.
"""
import argparse,base64,copy,hashlib,json,os,shutil,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected))
        assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    def plan(name,changes,docid):
        p=out/(name+'.json');p.write_text(json.dumps(dict(expectedDocId=docid,changes=changes),ensure_ascii=False));return p
    def parts(p):
        with zipfile.ZipFile(p)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));return{n:z.read(n)for n in z.namelist()}
    def write(p,values):
        with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    def info(raw):return E.fromstring(raw).find('./'+N+'DocBody/'+N+'DocInfo')
    def tree(e):return(e.tag,sorted(e.attrib.items()),e.text or'',[(tree(c),c.tail or'')for c in e])
    call('create',['create-unembedded-sample',out/'created.ofd']);source=parts(out/'created.ofd');root=E.fromstring(source['OFD.xml']);meta=root.find('./'+N+'DocBody/'+N+'DocInfo');meta.find(N+'CreationDate').text='2023-7-12'
    modified=meta.find(N+'ModDate')
    if modified is None:modified=E.SubElement(meta,N+'ModDate')
    modified.text='2024-2-3'
    custom=E.SubElement(meta,N+'CustomDatas')
    for text in ['原始一','原始二']:E.SubElement(custom,N+'CustomData',Name='same').text=text
    source['OFD.xml']=E.tostring(root,encoding='utf-8',xml_declaration=True);write(out/'source.ofd',source);docid=meta.find(N+'DocID').text
    changes=dict(title='新标题 <中文>',author='测试作者',subject='表单分类',abstract='备注\r\n😀',keywords=['重复','','  ','重复'],creatorVersion='')
    p=plan('changes',changes,docid);call('edit-missing-font',['edit-document-info',p,out/'edited.ofd',out/'source.ofd']);edited=parts(out/'edited.ofd');assert edited.keys()==source.keys()
    for n,b in source.items():
        if n!='OFD.xml':assert b==edited[n],n
    original=E.fromstring(source['OFD.xml']);changed=E.fromstring(edited['OFD.xml']);after=info(edited['OFD.xml'])
    for name,tag in [('title','Title'),('author','Author'),('subject','Subject'),('abstract','Abstract'),('creatorVersion','CreatorVersion')]:assert(after.find(N+tag).text or'')==changes[name]
    assert[(e.text or'')for e in after.find(N+'Keywords')]==changes['keywords']
    assert after.find(N+'CreationDate').text=='2023-7-12'and after.find(N+'ModDate').text=='2024-2-3'
    for x in [original,changed]:
        m=x.find('./'+N+'DocBody/'+N+'DocInfo')
        for tag in ['Title','Author','Subject','Abstract','Keywords','CreatorVersion']:
            for child in list(m):
                if child.tag==N+tag:m.remove(child)
    assert E.tostring(original)==E.tostring(changed),'Only selected metadata may change'
    opts=['--flatten-annotations','--embed-attachments','--embed-custom-tags']
    call('missing-font-still-refuses',['convert-pdf',out/'edited.ofd',out/'unsupported.pdf',*opts],1);assert not(out/'unsupported.pdf').exists()
    call('overwrite',['edit-document-info',p,out/'edited.ofd',out/'source.ofd'],1);assert parts(out/'edited.ofd')==edited
    call('wrong-id',['edit-document-info',plan('wrong-id',changes,'wrong'),out/'bad-id.ofd',out/'source.ofd'],1);assert not(out/'bad-id.ofd').exists()
    late=plan('late-type',dict(title='must-not-write',keywords=[None]),docid);call('bad-type',['edit-document-info',late,out/'bad-type.ofd',out/'source.ofd'],1);assert not(out/'bad-type.ofd').exists()
    nulls=plan('nulls',dict(title=None,keywords=[]),docid);call('nulls',['edit-document-info',nulls,out/'nulls.ofd',out/'edited.ofd']);m=info(parts(out/'nulls.ofd')['OFD.xml']);assert m.find(N+'Title')is None and m.find(N+'Keywords')is not None and len(m.find(N+'Keywords'))==0
    call('null-keywords',['edit-document-info',plan('null-keywords',dict(keywords=None),docid),out/'no-keywords.ofd',out/'nulls.ofd']);assert info(parts(out/'no-keywords.ofd')['OFD.xml']).find(N+'Keywords')is None
    # The final aggregate is valid although adding Title before deleting the old
    # Abstract would exceed the bound. JSON object order must not affect admission.
    large=copy.deepcopy(source);x=E.fromstring(large['OFD.xml']);m=x.find('./'+N+'DocBody/'+N+'DocInfo');E.SubElement(m,N+'Abstract').text='a'*16384;k=E.SubElement(m,N+'Keywords')
    for _ in range(4):E.SubElement(k,N+'Keyword').text='k'*4000
    large['OFD.xml']=E.tostring(x,encoding='utf-8',xml_declaration=True);write(out/'large.ofd',large)
    for name,fields in [('order-one',dict(title='t'*4096,abstract=None)),('order-two',dict(abstract=None,title='t'*4096))]:call(name,['edit-document-info',plan(name,fields,docid),out/(name+'.ofd'),out/'large.ofd'])
    assert parts(out/'order-one.ofd')==parts(out/'order-two.ofd')
    declaration=json.loads(call('font-inspect',['inspect-font-bindings',out/'source.ofd']).stdout)['Fonts'];font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    fp=out/'fonts.json';fp.write_text(json.dumps(dict(bindings=[dict(resourcePart=f['ResourcePart'],font=f['Font'],expectedFontName=f['FontName'],file=str(font))for f in declaration])))
    records=[]
    for name in ['source','edited']:
        call(name+'-bind',['embed-fonts',fp,out/(name+'-bound.ofd'),out/(name+'.ofd')]);call(name+'-pdf',['convert-pdf',out/(name+'-bound.ofd'),out/(name+'.pdf'),*opts]);call(name+'-native',['render',out/(name+'-bound.ofd'),1,480,360,out/(name+'.png')])
        pdf=PdfReader(out/(name+'.pdf'));texts=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert texts==['中文中文测试OFD','中文']
        if name=='edited':
            assert pdf.metadata.title==changes['title']and pdf.metadata.author==changes['author']and pdf.metadata.subject==changes['subject']
            emitted=E.fromstring(pdf.metadata['/OfdDocumentInfo0']);assert tree(emitted)==tree(after),'Complete ordered metadata XML infoset must match OFD, including dates/CustomDatas/CR'
        names=pdf.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'];embedded=[names[i+1].get_object()['/EF']['/F'].get_object().get_data()for i in range(0,len(names),2)];assert '<data>中文原始数据</data>'.encode()in embedded and '原始载荷\n'.encode()in embedded
        assert len(pdf.pages[0]['/Annots'])==1 and pdf.named_destinations['末页'].typ=='/Fit';pdf.close();records.append(dict(name=name,text=texts,embedded=sorted(hashlib.sha256(b).hexdigest()for b in embedded)))
    assert records[0]['embedded']==records[1]['embedded']
    assert Image.open(out/'source.png').convert('RGB').tobytes()==Image.open(out/'edited.png').convert('RGB').tobytes()
    renderers=['native']
    if not smoke:
        for name,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            exe=shutil.which(tool);assert exe;images=[]
            for doc in ['source','edited']:
                target=out/(doc+'-'+name);p=subprocess.run([exe,'-singlefile','-png','-scale-to-x','480','-scale-to-y','360',str(out/(doc+'.pdf')),str(target)],capture_output=True,timeout=120)
                (out/(doc+'-'+name+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;images.append(Image.open(target.with_suffix('.png')).convert('RGB'))
            assert images[0].size==images[1].size==(480,360)and images[0].tobytes()==images[1].tobytes();renderers.append(name)
        assert java_root is not None;classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',cp,'-d',str(classes),str(Path(__file__).with_name('DocumentInfoOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'DocumentInfoOracle',str(out/'edited.ofd')],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        observed=[base64.b64decode(v).decode()if v!='-'else None for v in p.stdout.decode().strip().split('|')];assert observed==[docid,changes['title'],changes['author'],changes['subject']],observed
        for label,raw in [('duplicate','{"expectedDocId":'+json.dumps(docid)+',"changes":{"title":"one","title":"two"}}'),('unknown',json.dumps(dict(expectedDocId=docid,changes=dict(docId='new'))))]:
            bad=out/(label+'.json');bad.write_text(raw);call(label,['edit-document-info',bad,out/(label+'.ofd'),out/'source.ofd'],1);assert not(out/(label+'.ofd')).exists()
        signed=copy.deepcopy(source);x=E.fromstring(signed['OFD.xml']);E.SubElement(x.find(N+'DocBody'),N+'Signatures').text='must-not-follow';signed['OFD.xml']=E.tostring(x,encoding='utf-8',xml_declaration=True);write(out/'signed.ofd',signed);call('signed',['edit-document-info',plan('signed-plan',changes,docid),out/'bad-signed.ofd',out/'signed.ofd'],1);assert not(out/'bad-signed.ofd').exists()
    assert parts(out/'source.ofd')==source and not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    raw=sum(p.stat().st_size for p in out.rglob('*')if p.is_file());assert raw<4*1024**2
    report=dict(passed=True,actualCleanPublishedCLI=True,onlySelectedRawDocInfoChanged=True,allOtherPartsExact=True,DocIDAndRawDatesAndCustomDataPreserved=True,missingFontsNotDecodedOrSilentlyReplaced=True,explicitAbsentEmptyKeywordsAndWhitespaceStates=True,atomicAggregatePatchIndependentOfJSONOrder=True,actualPDFTitleAuthorSubjectAndExactMetadataXML=True,UnicodeNavigationAndOpaqueCompanionsPreserved=True,sameBackendFullPageBodyPixelsZeroDifference=renderers,actualOriginalJavaGettersPassed=not smoke,atomicFailureAndNoOverwritePassed=True,sourceStillUnchanged=True,fullVisualAcceptancePassed=False,GUIValidated=False,browserCalls=0,HTMLProbeCalls=0,smoke=smoke,rawBytesBeforeReport=raw,calls=calls)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None)
