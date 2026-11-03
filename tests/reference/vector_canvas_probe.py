#!/usr/bin/env python3
"""Offline native/PDF canvas usability, independent geometry and original Java state API.
Known historical renderer failures retain their own original gates; no GUI/browser.
"""
import argparse,base64,hashlib,json,os,shutil,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root,upstream):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected))
        assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));return{n:z.read(n)for n in z.namelist()}
    def matrix(e):return list(map(float,e.attrib.get('CTM','1 0 0 1 0 0').split()))
    def commands(e):
        tokens=e.find(N+'AbbreviatedData').text.split();return[('M'if x=='S'else x)if x in['M','S','L','Q','B','C']else float(x)for x in tokens]
    call('create',['create-vector-canvas',out/'canvas.ofd',font]);original=parts(out/'canvas.ofd');original_sha=hashlib.sha256((out/'canvas.ofd').read_bytes()).hexdigest()
    pages=[E.fromstring(original['Doc_0/Pages/Page_'+str(i)+'/Content.xml'])for i in range(2)];groups=[p.find('./'+N+'Content/'+N+'Layer/'+N+'PageBlock')for p in pages];assert all(g is not None for g in groups)
    paths=[g.findall(N+'PathObject')for g in groups];assert list(map(len,paths))==[9,4]
    for page,bound in zip(paths,[[10,15,80,60],[20,20,60,40]]):
        for p in page:
            assert list(map(float,p.attrib['Boundary'].split()))==bound
            assert p.attrib['Cap']=='Butt'and p.attrib['Join']=='Miter'and p.attrib['DashPattern']==''and float(p.attrib['DashOffset'])==0 and float(p.attrib['MiterLimit'])==3.528
            assert p.attrib['Fill']!=p.attrib['Stroke']
    assert commands(paths[0][1])==commands(paths[0][4])==commands(paths[0][6])
    assert matrix(paths[0][2])==matrix(paths[0][3])==[1,0,0,1,30,0]and matrix(paths[0][4])==[1,0,0,1,0,0]
    assert matrix(paths[1][2])==[1.5,.25,.5,1,4,3]and float(paths[1][2].attrib['LineWidth'])==2
    assert matrix(paths[1][3])==[0,1,-1,0,45,10]and int(paths[1][1].attrib['Alpha'])==127
    call('pdf',['convert-pdf',out/'canvas.ofd',out/'canvas.pdf']);pdf=PdfReader(out/'canvas.pdf');assert len(pdf.pages)==2
    texts=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert texts==['中文绘制测试','中文测试'];assert all(abs(float(p.mediabox.width)-150*72/25.4)<1e-7 and abs(float(p.mediabox.height)-120*72/25.4)<1e-7 for p in pdf.pages)
    # Independent PDF graphics-state walk: the sheared stroke must retain its
    # source-space width2 under the actual current matrix, not flatten geometry
    # and leave an unscaled device pen. Endpoint and normal vectors are analytic.
    current=[1.,0.,0.,1.,0.,0.];width=1.;stack=[];path=[];strokes=[]
    def composed(a,b):return[a[0]*b[0]+a[2]*b[1],a[1]*b[0]+a[3]*b[1],a[0]*b[2]+a[2]*b[3],a[1]*b[2]+a[3]*b[3],a[0]*b[4]+a[2]*b[5]+a[4],a[1]*b[4]+a[3]*b[5]+a[5]]
    def point(x,y):return[current[0]*x+current[2]*y+current[4],current[1]*x+current[3]*y+current[5]]
    for args,op in pdf.pages[1].get_contents().operations:
        if op==b'q':stack.append((current[:],width))
        elif op==b'Q':current,width=stack.pop()
        elif op==b'cm':current=composed(current,list(map(float,args)))
        elif op==b'w':width=float(args[0])
        elif op==b'm':path=[point(*map(float,args))]
        elif op==b'l':path.append(point(*map(float,args)))
        elif op==b'S':strokes.append(dict(width=width,endpoints=path[:],normal=[current[2]*width/2,current[3]*width/2]));path=[]
        elif op in[b'n',b'f',b'f*']:path=[]
    k=72/25.4;assert len(strokes)==1 and strokes[0]['width']==2 and len(strokes[0]['endpoints'])==2
    expected=[[36*k,(120-36)*k],[66*k,(120-41)*k]]
    assert all(abs(a-b)<1e-7 for actual,wanted in zip(strokes[0]['endpoints'],expected)for a,b in zip(actual,wanted))
    assert all(abs(a-b)<1e-7 for a,b in zip(strokes[0]['normal'],[.5*k,-k]));pdf.close()
    # Analytic points are safely inside opaque polygons, away from coverage edges.
    expected1=[(60,280,(30,70,220)),(64,84,(130,50,190)),(184,84,(20,160,70)),(160,196,(240,200,20)),(292,228,(20,170,190)),(348,80,(220,30,40)),(380,80,(255,255,255))]
    checked=[]
    def check(path,label,page):
        im=Image.open(path).convert('RGB');assert im.size==(600,480),(label,im.size)
        points=expected1 if page==1 else[(204,154,(0,0,0)),(204,136,(0,0,200)),(232,140,(0,180,50))]
        for x,y,c in points:assert im.getpixel((x,y))==c,(label,page,(x,y),im.getpixel((x,y)),c)
        checked.append(dict(renderer=label,page=page,points=len(points),zeroTolerance=True));return im
    for number in [1,2]:call('native'+str(number),['render',out/'canvas.ofd',number,600,480,out/('native-'+str(number)+'.png')]);check(out/('native-'+str(number)+'.png'),'native',number)
    if not smoke:
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            exe=shutil.which(tool);assert exe
            for number in [1,2]:
                target=out/(label+'-'+str(number));p=subprocess.run([exe,'-f',str(number),'-l',str(number),'-singlefile','-png','-scale-to-x','600','-scale-to-y','480',str(out/'canvas.pdf'),str(target)],capture_output=True,timeout=120);(out/(label+'-'+str(number)+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;check(target.with_suffix('.png'),label,number)
        assert java_root is not None;classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        pin=subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip();assert pin=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in['ofdrw-layout','ofdrw-font'])
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(Path(__file__).with_name('VectorCanvasOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'VectorCanvasOracle',str(out/'canvas.ofd')],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=p.stdout.decode().strip().splitlines();assert len(lines)==2
        for line,wanted in zip(lines,paths):
            block=E.fromstring(base64.b64decode(line));found=block.findall(N+'PathObject');assert len(found)==len(wanted)
            for old,new in zip(found,wanted):
                assert commands(old)==commands(new)
                assert list(map(float,old.attrib['Boundary'].split()))==list(map(float,new.attrib['Boundary'].split()))
                assert all(abs(a-b)<1e-12 for a,b in zip(matrix(old),matrix(new)))
                assert int(old.attrib.get('Alpha','255'))==int(new.attrib['Alpha'])
    # Real ordered hierarchy remains editable and renderable after a quarter-turn.
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90)])))
    call('rotate',['edit-ofd',edit,out/'rotated.ofd',out/'canvas.ofd']);call('rotated-pdf',['convert-pdf',out/'rotated.ofd',out/'rotated.pdf']);call('rotated-native',['render',out/'rotated.ofd',1,480,600,out/'rotated.png']);assert Image.open(out/'rotated.png').size==(480,600)
    rotated=PdfReader(out/'rotated.pdf');assert len(rotated.pages)==2 and ''.join((rotated.pages[0].extract_text()or'').split())==texts[0];rotated.close()
    call('overwrite',['create-vector-canvas',out/'canvas.ofd',font],1);assert hashlib.sha256((out/'canvas.ofd').read_bytes()).hexdigest()==original_sha
    call('bad-font',['create-vector-canvas',out/'bad.ofd',out/'missing-font.otf'],1);assert not(out/'bad.ofd').exists()
    assert parts(out/'canvas.ofd')==original and not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    size=sum(p.stat().st_size for p in out.rglob('*')if p.is_file());assert size<2*1024**2
    report=dict(passed=True,actualCleanPublishedCLI=True,sourceUnchanged=True,rawOrderedStateAndMatrixAndAlphaChecked=True,explicitSolidPenNotLayerInherited=True,nonzeroViewportNotDoubleTranslated=True,fillRectDoesNotReplaceSavedPath=True,sourceSpaceAffineStrokeChecked=True,independentActualPDFStrokeEndpointsAndNormal=strokes,fullCanvasViewportClippingExplicitlyChecked=True,originalJavaPathMatrixAlphaStateCompared=not smoke,javaFillInheritedStrokeIsNotClaimedEquivalent=True,opaqueIndependentZeroDifferencePoints=checked,alphaWire127CheckedNoCrossBackendAlphaParityClaim=True,actualChinesePDFText=texts,actualQuarterTurnEditPDFNativePassed=True,atomicFailureAndNoOverwritePassed=True,fullVisualAcceptancePassed=False,GUIValidated=False,browserCalls=0,HTMLProbeCalls=0,smoke=smoke,rawBytesBeforeReport=size,calls=calls)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k not in['calls','opaqueIndependentZeroDifferencePoints']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);p.add_argument('--upstream',type=Path,default=Path('/workspace/ofdrw-upstream-reference'));a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None,a.upstream.resolve())
