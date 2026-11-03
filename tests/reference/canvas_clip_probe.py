#!/usr/bin/env python3
"""Actual CLI, independent clip geometry/ZIP/PDF/pixels, and pinned Java state control.
No browser. Original renderer failures keep their own original thresholds.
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
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected))
        assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));return{n:z.read(n)for n in z.namelist()}
    def data(e):return[e2 if e2 in ['M','L','C']else 'M'if e2=='S'else float(e2)for e2 in e.find(N+'AbbreviatedData').text.split()]
    def clip(e):return e.find('./'+N+'Clips/'+N+'Clip/'+N+'Area/'+N+'Path')
    call('create',['create-clipped-canvas',out/'clipped.ofd',font]);original=parts(out/'clipped.ofd');sha=hashlib.sha256((out/'clipped.ofd').read_bytes()).hexdigest()
    page=E.fromstring(original['Doc_0/Pages/Page_0/Content.xml']);paths=page.findall('./'+N+'Content/'+N+'Layer/'+N+'PageBlock/'+N+'PathObject');assert len(paths)==7
    templates=[E.fromstring(v)for k,v in original.items()if k.startswith('Doc_0/Templates/')and k.endswith('Content.xml')];assert len(templates)==1
    holes=templates[0].find('./'+N+'Content/'+N+'Layer/'+N+'PageBlock/'+N+'PathObject');assert holes is not None
    triangle=['M',5.,4.,'L',50.,4.,'L',5.,44.,'C'];replacement=['M',55.,5.,'L',70.,5.,'L',70.,25.,'L',55.,25.,'C']
    assert clip(paths[0])is None and clip(paths[6])is None
    assert data(clip(paths[1]))==data(clip(paths[3]))==data(clip(paths[5]))==triangle
    assert data(clip(paths[2]))==replacement and data(clip(paths[4]))==['M',10.,8.,'L',35.,8.,'L',35.,28.,'L',10.,28.,'C']
    for p in [*paths[1:6],holes]:
        s=p.find(N+'Clips');assert s.attrib=={'TransFlag':'false'}and len(s)==1 and len(s[0])==1 and len(s[0][0])==1
        c=clip(p);assert c.attrib=={'Stroke':'false','Fill':'true'}and len(c)==1
    assert paths[4].attrib['CTM']=='1 0.25 0.5 1 2 1' # Paint matrix must not move captured clip.
    assert len(data(clip(holes)))==26 # Opposite-winding inner contour stays in one NonZero path.
    call('pdf',['convert-pdf',out/'clipped.ofd',out/'clipped.pdf']);pdf=PdfReader(out/'clipped.pdf');assert len(pdf.pages)==3
    texts=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert texts==['中文绘制测试','中文测试','中文']
    # Inspect actual independent PDF luminosity mask forms. Canvas-local captured
    # polygon is translated by Boundary once, without the later leaf's shear CTM.
    masks=[]
    for p in pdf.pages:
        for _,v in p['/Resources'].get('/ExtGState',{}).items():
            s=v.get_object().get('/SMask')
            if s and not isinstance(s,str):masks.append(s.get_object()['/G'].get_object().get_data())
    assert masks and any(b'5 4 m' in m and b'50 4 l' in m and b'1 0 0 1 10 15 cm' in m for m in masks)
    assert any(b'10 8 m' in m and b'35 8 l' in m and b'1 0 0 1 10 15 cm' in m and b'1 0.25 0.5 1 2 1 cm'not in m for m in masks)
    assert any(b'20 10 m' in m and b'20 30 l' in m and b'1 0 0 1 20 20 cm'in m for m in masks);pdf.close()
    # Independent analytic opaque interior samples, original zero tolerance.
    checks=[];points1=[(20,20,(220,30,40)),(72,25,(20,160,70)),(18,46,(130,50,190)),(30,30,(240,200,20)),(50,50,(30,70,220)),(82,67,(0,0,0)),(7,25,(255,255,255)),(93,30,(255,255,255))]
    points2=[(25,25,(20,170,190)),(50,40,(255,255,255)),(75,55,(20,170,190)),(15,25,(255,255,255)),(85,25,(255,255,255))]
    def check(path,label,page):
        im=Image.open(path).convert('RGB');assert im.size==(600,480)
        for x,y,wanted in points1 if page==1 else points2:assert im.getpixel((x*4,y*4))==wanted,(label,page,(x,y),im.getpixel((x*4,y*4)),wanted)
        checks.append(dict(renderer=label,page=page,points=len(points1 if page==1 else points2),zeroTolerance=True))
        return im
    for number in [1,2,3]:call('native'+str(number),['render',out/'clipped.ofd',number,600,480,out/('native-'+str(number)+'.png')]);check(out/('native-'+str(number)+'.png'),'native',number)
    assert Image.open(out/'native-2.png').tobytes()!=Image.open(out/'native-3.png').tobytes() # Different captions, same template.
    if not smoke:
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            exe=shutil.which(tool);assert exe
            for number in [1,2,3]:
                target=out/(label+'-'+str(number));p=subprocess.run([exe,'-f',str(number),'-l',str(number),'-singlefile','-png','-scale-to-x','600','-scale-to-y','480',str(out/'clipped.pdf'),str(target)],capture_output=True,timeout=120);(out/(label+'-'+str(number)+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;check(target.with_suffix('.png'),label,number)
        classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-layout','ofdrw-font'])
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(Path(__file__).with_name('CanvasClipOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'CanvasClipOracle',str(out/'clipped.ofd')],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=p.stdout.decode().strip().splitlines();assert len(lines)==2
        for line,wanted in zip(lines,[paths,[holes]]):
            found=E.fromstring(base64.b64decode(line)).findall(N+'PathObject');assert len(found)==len(wanted)
            for java,net in zip(found,wanted):
                j,n=clip(java),clip(net);assert (j is None)==(n is None)
                if j is not None:assert data(j)==data(n)
        # Java's default TransFlag=false plus inverse CTM and Path Boundary is
        # deliberately not copied. Only captured geometry/state is compared.
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=2,before=4)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',out/'clipped.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);edited=PdfReader(out/'edited.pdf');assert len(edited.pages)==4 and [''.join((p.extract_text()or'').split())for p in edited.pages]==[texts[0],texts[1],texts[2],texts[1]];edited.close()
    def check_rotated(path):
        im=Image.open(path).convert('RGB');assert im.size==(480,600)
        for x,y,wanted in points1:assert im.getpixel((479-y*4,x*4))==wanted,(path,(x,y),im.getpixel((479-y*4,x*4)),wanted)
    call('rotated-native',['render',out/'edited.ofd',1,480,600,out/'rotated.png']);check_rotated(out/'rotated.png')
    call('duplicate-native',['render',out/'edited.ofd',4,600,480,out/'duplicate.png']);assert Image.open(out/'duplicate.png').tobytes()==Image.open(out/'native-2.png').tobytes()
    if not smoke:
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            target=out/('rotated-'+label);p=subprocess.run([shutil.which(tool),'-f','1','-l','1','-singlefile','-png','-scale-to-x','480','-scale-to-y','600',str(out/'edited.pdf'),str(target)],capture_output=True,timeout=120);(out/('rotated-'+label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;check_rotated(target.with_suffix('.png'))
    call('merge',['merge-ofd',out/'merged.ofd',out/'clipped.ofd',out/'edited.ofd']);call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);merged=PdfReader(out/'merged.pdf');assert len(merged.pages)==7;merged.close()
    call('merged-native',['render',out/'merged.ofd',1,600,480,out/'merged.png']);assert Image.open(out/'merged.png').tobytes()==Image.open(out/'native-1.png').tobytes()
    call('overwrite',['create-clipped-canvas',out/'clipped.ofd',font],1);call('missing-font',['create-clipped-canvas',out/'bad.ofd',out/'missing.otf'],1)
    assert not(out/'bad.ofd').exists()and parts(out/'clipped.ofd')==original and hashlib.sha256((out/'clipped.ofd').read_bytes()).hexdigest()==sha
    assert not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    report=dict(passed=True,actualCleanPublishedCLI=True,sourceUnchanged=True,actualChinesePDFText=texts,NonZeroHoleSingleArea=True,clipReplaceAndSaveRestoreAndPaintTransformIndependenceChecked=True,rawOFD12TransFlagFalse=True,actualPDFMaskGeometryAndBoundaryChecked=True,originalJavaCapturedPathAndStateCompared=not smoke,originalJavaInverseCTMAndPathBoundaryWireParityClaimed=False,opaqueZeroTolerancePoints=checks,actualTemplateReuseRotationDuplicateMergePassed=True,atomicFailureAndNoOverwritePassed=True,fullVisualAcceptancePassed=False,GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,smoke=smoke,calls=calls)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k not in ['calls','opaqueZeroTolerancePoints']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);p.add_argument('--upstream',type=Path,default=Path('/workspace/ofdrw-upstream-reference'));a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None,a.upstream.resolve())
