#!/usr/bin/env python3
"""Actual clean-published font binding, independent ZIP/XML/FontTools/PDF/Java checks.

No browser, system font fallback, downloads or whole-visual parity claim.
"""
import argparse,base64,hashlib,importlib.metadata,json,os,posixpath,shutil,subprocess
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont

N='{http://www.ofdspec.org/2016}'
def run(published,out,font,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(r.stdout);(out/(label+'.stderr')).write_bytes(r.stderr)
        calls.append(dict(label=label,exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(label,r.stderr)
        return r
    def plan(label,bindings,**extra):
        p=out/(label+'.json');p.write_text(json.dumps(dict(bindings=bindings,**extra),ensure_ascii=False));return p
    def parts(p):
        import zipfile
        with zipfile.ZipFile(p)as z:
            assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));return{n:z.read(n)for n in z.namelist()}
    call('create',['create-unembedded-sample',out/'source.ofd']);original=parts(out/'source.ofd')
    inspected=json.loads(call('inspect',['inspect-font-bindings',out/'source.ofd']).stdout)['Fonts'];assert len(inspected)==2 and all(f['DataPath']is None for f in inspected)
    original_font=font.read_bytes();font_sha=hashlib.sha256(original_font).hexdigest()
    bindings=[dict(resourcePart=f['ResourcePart'],font=f['Font'],expectedFontName=f['FontName'],file=os.path.relpath(font,out))for f in inspected]
    selected={f['ResourcePart']for f in inspected};assert len(selected)==1
    opts=['--flatten-annotations','--embed-custom-tags','--embed-attachments']
    call('missing-pdf',['convert-pdf',out/'source.ofd',out/'unsupported-before.pdf',*opts],1);assert not(out/'unsupported-before.pdf').exists()
    call('missing-native',['render',out/'source.ofd',1,480,360,out/'unsupported-before.png'],1);assert not(out/'unsupported-before.png').exists()
    exact=plan('exact-input',bindings,maxInputBytes=len(original_font)*len(bindings))
    change=json.loads(call('embed',['embed-fonts',exact,out/'embedded.ofd',out/'source.ofd']).stdout)
    assert change['InputBytes']==len(original_font)*len(bindings)and len(change['Changes'])==2
    assert all(v['SHA256']==font_sha and v['Bytes']==len(original_font)and v['OutlineKind']=='CFF1'for v in change['Changes'])
    new=parts(out/'embedded.ofd');extra=set(new)-set(original);assert len(extra)==1
    payload=next(iter(extra));assert new[payload]==original_font
    for n,b in original.items():
        if n not in selected:assert new[n]==b,n
        else:
            before=E.fromstring(b);after=E.fromstring(new[n]);observed=[]
            for row in after.findall('./'+N+'Fonts/'+N+'Font'):
                files=row.findall(N+'FontFile');assert len(files)==1
                basis=posixpath.normpath(posixpath.join(posixpath.dirname(n),after.attrib.get('BaseLoc','.')))
                resolved=posixpath.normpath(files[0].text.lstrip('/'))if files[0].text.startswith('/')else posixpath.normpath(posixpath.join(basis,files[0].text))
                assert resolved==payload;observed.append(int(row.attrib['ID']));row.remove(files[0])
            assert sorted(observed)==sorted(v['Font']for v in inspected)
            assert E.tostring(after)==E.tostring(before),'Only FontFile may change in each selected resource XML'
    assert all(f['DataPath']==payload for f in json.loads(call('inspect-after',['inspect-font-bindings',out/'embedded.ofd']).stdout)['Fonts'])
    with TTFont(font)as ft:
        cmap=ft.getBestCmap();assert all(ord(c)in cmap for c in '中文测试OFD')
        font_info=dict(postScriptName=ft['name'].getDebugName(6),unitsPerEm=ft['head'].unitsPerEm,glyphs=len(ft.getGlyphOrder()),fsType=ft['OS/2'].fsType)
    call('pdf',['convert-pdf',out/'embedded.ofd',out/'embedded.pdf',*opts])
    pdf=PdfReader(out/'embedded.pdf');assert len(pdf.pages)==2
    text=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert text==['中文中文测试OFD','中文'],text
    positions=[]
    for number,page in enumerate(pdf.pages):
        local=[]
        def visitor(t,cm,tm,f,size):
            t=''.join(t.split())
            if t:local.append(dict(text=t,x=tm[4]*cm[0]+tm[5]*cm[2]+cm[4],y=tm[4]*cm[1]+tm[5]*cm[3]+cm[5]))
        page.extract_text(visitor_text=visitor);positions.append(local)
    # Source sample has one TextCode per object, no object CTM or shaping. Its
    # PDF search-layer anchors are compared with independent millimetre geometry.
    expected=[[('中文',10,10),('中文测试',10,26),('OFD',10,44)],[('中文',10,21)]]
    k=72/25.4
    for actual,wanted in zip(positions,expected):
        assert len(actual)==len(wanted),(actual,wanted)
        for a,(t,x,y)in zip(actual,wanted):assert a['text']==t and abs(a['x']-x*k)<1e-7 and abs(a['y']-(90-y)*k)<1e-7,(a,(t,x,y))
    assert pdf.outline[0].title=='字体样例'and pdf.named_destinations['末页'].typ=='/Fit'
    annots=[a.get_object()for a in pdf.pages[0].get('/Annots',[])];assert len(annots)==1 and annots[0]['/Subtype']=='/Link'and annots[0]['/Dest'][1]=='/Fit'
    assert annots[0]['/Dest'][0].idnum==pdf.pages[1].indirect_reference.idnum
    embedded=[];names=pdf.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names']
    for i in range(0,len(names),2):embedded.append(names[i+1].get_object()['/EF']['/F'].get_object().get_data())
    assert '<data>中文原始数据</data>'.encode()in embedded and '原始载荷\n'.encode()in embedded;pdf.close()
    call('native',['render',out/'embedded.ofd',1,480,360,out/'embedded.png']);renders=[]
    def pixels(path,label):
        im=Image.open(path).convert('RGB');assert im.size==(480,360)
        assert im.getpixel((320,96))==(20,150,90)
        ink=sum(im.getpixel((x,y))!=(255,255,255)for x in range(40,200)for y in range(80,106));assert ink>50
        renders.append(dict(renderer=label,size=list(im.size),opaqueImageInteriorZeroDifference=True,bodyTextBandNonwhitePixels=ink))
    pixels(out/'embedded.png','native')
    if not smoke:
        for name,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            exe=shutil.which(tool);assert exe
            p=out/('pdf-'+name);r=subprocess.run([exe,'-singlefile','-png','-scale-to-x','480','-scale-to-y','360',str(out/'embedded.pdf'),str(p)],capture_output=True,timeout=120)
            (out/(name+'.stderr')).write_bytes(r.stderr);assert r.returncode==0;pixels(p.with_suffix('.png'),name)
    call('overwrite',['embed-fonts',exact,out/'embedded.ofd',out/'source.ofd'],1);assert parts(out/'embedded.ofd')==new
    call('already-embedded',['embed-fonts',exact,out/'replacement.ofd',out/'embedded.ofd'],1);assert not(out/'replacement.ofd').exists()
    short=plan('one-byte-over',bindings,maxInputBytes=len(original_font)*len(bindings)-1)
    call('input-one-byte-over',['embed-fonts',short,out/'bad-budget.ofd',out/'source.ofd'],1);assert not(out/'bad-budget.ofd').exists()
    if not smoke:
        zero=[bindings[0],{**bindings[1],'file':'must-not-open.font'}]
        result=call('zero-remaining',['embed-fonts',plan('zero-remaining',zero,maxInputBytes=len(original_font)),out/'bad-zero.ofd',out/'source.ofd'],1)
        assert b'aggregate file-input budget exhausted'in result.stderr and not(out/'bad-zero.ofd').exists()
        invalid=[bindings[0],{**bindings[1],'expectedFontName':'wrong original name'}]
        call('late-failure',['embed-fonts',plan('late-failure',invalid),out/'bad-late.ofd',out/'source.ofd'],1);assert not(out/'bad-late.ofd').exists()
        call('duplicate',['embed-fonts',plan('duplicate',[bindings[0],bindings[0]]),out/'bad-duplicate.ofd',out/'source.ofd'],1);assert not(out/'bad-duplicate.ofd').exists()
        call('partial',['embed-fonts',plan('partial',[bindings[0]]),out/'partial.ofd',out/'source.ofd'])
        call('partial-pdf',['convert-pdf',out/'partial.ofd',out/'bad-partial.pdf',*opts],1);assert not(out/'bad-partial.pdf').exists()
        import zipfile
        with zipfile.ZipFile(out/'signed.ofd','x',zipfile.ZIP_DEFLATED)as z:
            for n,data in original.items():
                if n=='OFD.xml':
                    root=E.fromstring(data);E.SubElement(root.find(N+'DocBody'),N+'Signatures').text='must-not-follow';data=E.tostring(root,encoding='utf-8',xml_declaration=True)
                z.writestr(n,data)
        call('signed',['embed-fonts',exact,out/'bad-signed.ofd',out/'signed.ofd'],1);assert not(out/'bad-signed.ofd').exists()
        assert java_root is not None
        classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir()
        cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        r=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',cp,'-d',str(classes),str(Path(__file__).with_name('FontBindingOracle.java'))],capture_output=True,timeout=120)
        (out/'javac.stderr').write_bytes(r.stderr);assert r.returncode==0,r.stderr
        for name in ['source','embedded']:
            r=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'FontBindingOracle',str(out/(name+'.ofd'))],capture_output=True,timeout=120)
            (out/(name+'-java.stdout')).write_bytes(r.stdout);(out/(name+'-java.stderr')).write_bytes(r.stderr);assert r.returncode==0,r.stderr
            lines=r.stdout.decode().strip().splitlines();assert lines[0]=='pages=2'and len(lines)==3
            for line,wanted in zip(lines[1:],sorted(inspected,key=lambda f:f['Font'])):
                ident,n,p,h=line.split('|');n=base64.b64decode(n).decode();p=base64.b64decode(p).decode()
                assert int(ident)==wanted['Font']and n==wanted['FontName']
                if name=='source':assert p=='-'and h=='-'
                else:assert p.lstrip('/')==payload and h==font_sha
    assert parts(out/'source.ofd')==original and not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    raw=sum(p.stat().st_size for p in out.rglob('*')if p.is_file());assert raw<2*1024**2
    report=dict(passed=True,actualCleanPublishedCLI=True,sourceMissingFontRejectedByPDFAndNative=True,originalPartsExactExceptSelectedResources=True,
                onlyNewFontFileFieldsAndOneDeduplicatedExactPayload=True,sourceTextAndCoordinatesAndIDsUnchanged=True,
                independentUnicodeOnceAtSourceBaselineCoordinates=True,PDFText=text,PDFTextAnchors=positions,fontSHA256=font_sha,fontTools=font_info,
                attachmentsCustomXMLNavigationAndLinkDestinationPreserved=True,exactInputBudgetAndOneByteOverChecked=True,
                atomicFailureAndNoOverwritePassed=True,partialEmbeddingDoesNotClaimAllFontsBound=not smoke,
                actualOriginalJavaResourceBytesVerified=not smoke,smoke=smoke,renders=renders,
                noSystemFontDiscovery=True,originalFaceIdentityOrWholeFontValidityClaimed=False,fullVisualAcceptancePassed=False,
                GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,rawBytesBeforeReport=raw,calls=calls,
                versions={n:importlib.metadata.version(n)for n in ['pypdf','Pillow','fonttools']})
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
    print(json.dumps({k:v for k,v in report.items()if k not in ['calls','renders','PDFTextAnchors']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--font',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path)
    a=p.parse_args();font=a.font or Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    run(a.published.resolve(),a.output.resolve(),font.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None)
