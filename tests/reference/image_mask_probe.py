#!/usr/bin/env python3
"""Original Java pixel methods, independent PNG/PDF RGBA and real OFD pipelines.
Explicit image processing, not document redaction or cryptographic seals. No browser.
"""
import argparse,base64,hashlib,json,os,random,shutil,struct,subprocess,zipfile,zlib
from pathlib import Path
from PIL import Image,PngImagePlugin
from pypdf import PdfReader

def run(pub,out,smoke,java_root,upstream):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def pixels(im):
        raw=im.tobytes();return[tuple(raw[i:i+4])for i in range(0,len(raw),4)]
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    rgba=[(255,255,255,255),(230,0,0,255),(0,0,230,255),(20,30,40,255),(50,50,50,255),(0,0,0,255),
          (49,49,49,255),(0,150,0,255),(240,200,0,255),(245,245,245,255),(80,20,30,0),(200,0,200,255)]
    image=Image.new('RGBA',(6,2));image.putdata(rgba);metadata=PngImagePlugin.PngInfo();metadata.add_text('owned','self-generated-test');image.save(out/'source.png',pnginfo=metadata)
    ramp=Image.new('RGBA',(256,1));ramp.putdata([(i,i,i,(i*73)%256)for i in range(256)]);ramp.save(out/'ramp.png')
    rng=random.Random(133);random_image=Image.frombytes('RGBA',(257,7),bytes(rng.randrange(256)for _ in range(257*7*4)));random_image.save(out/'random.png')
    random_mask=Image.frombytes('RGBA',(257,7),bytes(rng.randrange(256)for _ in range(257*7*4)));random_mask.save(out/'random-mask.png')
    mask=Image.new('RGBA',(6,2));mask.putdata([(244,244,244,255),(245,245,245,0),(255,240,239,255),(255,240,240,0),(255,255,255,255),(0,0,0,0)]*2);mask.save(out/'mask.png')
    mismatch=Image.new('RGBA',(2,6));mismatch.save(out/'mismatch.png')
    indexed=Image.new('P',(6,2));indexed.putpalette([v for p in rgba for v in p[:3]]+[0]*(768-3*len(rgba)));indexed.putdata(range(12));indexed.info['transparency']=bytes(p[3]for p in rgba);indexed.save(out/'indexed.png')
    snapshots={p.name:hashlib.sha256(p.read_bytes()).hexdigest()for p in out.glob('*.png')};actions=[];records=[];expected={}
    def control(label,kind,source,extra):
        a=Image.open(out/source).convert('RGBA');target=out/(label+'.png')
        if kind=='clear':
            call(label,['image-clear-white',out/source,target,extra]);wanted=[p if((p[2]*19595+p[1]*38469+p[0]*7472)>>16)<extra else(0,0,0,0)for p in pixels(a)]
        else:
            b=Image.open(out/extra).convert('RGBA');call(label,['image-mask',out/source,out/extra,target]);wanted=pixels(a)if a.size!=b.size else[p if sum(m[:3])//3>244 else(0,0,0,0)for p,m in zip(pixels(a),pixels(b))]
        result=Image.open(target);assert result.mode=='RGBA'and result.size==a.size and pixels(result)==wanted,label
        assert not result.info # New pixels, not a metadata-preserving file editor.
        expected[label]=bytes(v for p in wanted for v in p);actions.append('|'.join(map(str,[label,kind,source,extra])))
        records.append(dict(label=label,width=a.width,height=a.height,RGBAsha256=hashlib.sha256(expected[label]).hexdigest()))
    control('cleared','clear','source.png',50);control('masked','mask','source.png','mask.png');control('unchanged-size','mask','source.png','mismatch.png');control('indexed-clear','clear','indexed.png',50)
    for n in [0,50,245,255]:control('ramp-'+str(n),'clear','ramp.png',n)
    control('random-clear','clear','random.png',50);control('random-mask-result','mask','random.png','random-mask.png')
    call('default-threshold',['image-clear-white',out/'ramp.png',out/'default.png']);assert Image.open(out/'default.png').tobytes()==expected['ramp-245']
    assert Image.open(out/'cleared.png').getpixel((1,0))==(230,0,0,255)and Image.open(out/'cleared.png').getpixel((2,0))==(0,0,0,0)
    if not smoke:
        (out/'actions.txt').write_text('\n'.join(actions)+'\n');classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,sorted((java_root/'lib').glob('*.jar'))))
        assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        source=upstream/'ofdrw-reader/src/main/java/org/ofdrw/reader/tools/ImageUtils.java';assert hashlib.sha256(source.read_bytes()).hexdigest()=='d109fdc85e4cfc3fd42da206ac7b188e1232e9052d558f55d871903acd3b609f'
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',cp,'-d',str(classes),str(source),str(Path(__file__).with_name('ImageMaskOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'ImageMaskOracle',str(out)],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=p.stdout.decode().strip().splitlines();assert lines[-1]=='gray|76|149|29'and len(lines)==len(actions)+1
        for line in lines[:-1]:
            name,w,h,data=line.split('|');assert base64.b64decode(data)==expected[name],name
    def chunk(kind,data):return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data)&0xffffffff)
    original=(out/'source.png').read_bytes();(out/'bad-crc.png').write_bytes(original[:-1]+bytes([original[-1]^1]));(out/'gamma.png').write_bytes(original[:33]+chunk(b'gAMA',struct.pack('>I',45455))+original[33:])
    (out/'huge.png').write_bytes(original[:8]+chunk(b'IHDR',struct.pack('>IIBBBBB',5000,5000,8,6,0,0,0))+original[33:])
    for name in ['bad-crc','gamma','huge']:
        call(name,['image-clear-white',out/(name+'.png'),out/(name+'-output.png')],1);assert not(out/(name+'-output.png')).exists()
    call('bad-threshold',['image-clear-white',out/'source.png',out/'bad-threshold.png',256],1);assert not(out/'bad-threshold.png').exists()
    clear_sha=hashlib.sha256((out/'cleared.png').read_bytes()).hexdigest();call('overwrite',['image-clear-white',out/'source.png',out/'cleared.png',50],1);assert hashlib.sha256((out/'cleared.png').read_bytes()).hexdigest()==clear_sha
    call('missing-mask',['image-mask',out/'source.png',out/'missing.png',out/'missing-mask-output.png'],1);assert not(out/'missing-mask-output.png').exists()
    call('source-output',['image-clear-white',out/'source.png',out/'source.png'],1)
    call('create',['create-image-mask-sample',font,out/'images.ofd',out/'source.png',out/'cleared.png']);call('pdf',['convert-pdf',out/'images.ofd',out/'images.pdf'])
    with zipfile.ZipFile(out/'images.ofd')as z:
        assert z.testzip()is None;payloads=[z.read(n)for n in z.namelist()if n.startswith('Doc_0/Res/')and n.endswith('.png')]
        assert (out/'source.png').read_bytes()in payloads and (out/'cleared.png').read_bytes()in payloads
    pdf=PdfReader(out/'images.pdf');texts=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert texts==['中文绘制测试','中文测试','中文']
    images=[];visited=set()
    def visit(resources,depth=0):
        assert depth<8
        for _,value in resources.get('/XObject',{}).items():
            key=(value.idnum,value.generation);obj=value.get_object()
            if key in visited:continue
            visited.add(key);assert len(visited)<64
            if obj.get('/Subtype')=='/Form':visit(obj['/Resources'],depth+1)
            elif obj.get('/Subtype')=='/Image':
                assert int(obj['/Width'])==6 and int(obj['/Height'])==2 and obj['/ColorSpace']=='/DeviceRGB'
                rgb=obj.get_data();alpha=obj['/SMask'].get_object().get_data()if '/SMask'in obj else bytes([255])*12;assert len(rgb)==36 and len(alpha)==12
                images.append(bytes(v for i in range(12)for v in[*rgb[i*3:i*3+3],alpha[i]]))
    visit(pdf.pages[0]['/Resources'])
    assert bytes(image.tobytes())in images and expected['cleared']in images;pdf.close()
    bg=(30,70,220);before=pixels(image);after=pixels(Image.open(out/'cleared.png'));checks=[]
    def check(path,label,page,rotated=False):
        im=Image.open(path).convert('RGB');assert im.size==((480,600)if rotated else(600,480))
        for row in range(2):
            for col in range(6):
                groups=[(10,before),(80,after)]if page==1 else[(20,after)]
                for left,pixels in groups:
                    rgba=pixels[row*6+col];wanted=tuple(rgba[:3])if rgba[3]==255 else bg;assert rgba[3]in[0,255]
                    x=int((left+col*10+5)*4);y=(25+row*10)*4;point=(479-y,x)if rotated else(x,y);assert im.getpixel(point)==wanted,(label,page,point,im.getpixel(point),wanted)
        checks.append(dict(renderer=label,page=page,rotated=rotated,zeroToleranceOpaqueAndTransparentInterior=True))
    for number in [1,2,3]:call('native'+str(number),['render',out/'images.ofd',number,600,480,out/('native-'+str(number)+'.png')]);check(out/('native-'+str(number)+'.png'),'native',number)
    if not smoke:
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            for number in [1,2,3]:
                target=out/(label+'-'+str(number));p=subprocess.run([shutil.which(tool),'-f',str(number),'-l',str(number),'-singlefile','-png','-scale-to-x','600','-scale-to-y','480',str(out/'images.pdf'),str(target)],capture_output=True,timeout=120);(out/(label+'-'+str(number)+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;check(target.with_suffix('.png'),label,number)
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=2,before=4)])))
    call('edit',['edit-ofd',plan,out/'edited.ofd',out/'images.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);assert len(PdfReader(out/'edited.pdf').pages)==4
    call('rotated',['render',out/'edited.ofd',1,480,600,out/'rotated.png']);check(out/'rotated.png','native-edit',1,True)
    call('duplicate',['render',out/'edited.ofd',4,600,480,out/'duplicate.png']);assert Image.open(out/'duplicate.png').tobytes()==Image.open(out/'native-2.png').tobytes()
    if not smoke:
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            target=out/('rotated-'+label);p=subprocess.run([shutil.which(tool),'-f','1','-l','1','-singlefile','-png','-scale-to-x','480','-scale-to-y','600',str(out/'edited.pdf'),str(target)],capture_output=True,timeout=120);(out/('rotated-'+label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;check(target.with_suffix('.png'),label+'-edit',1,True)
    call('merge',['merge-ofd',out/'merged.ofd',out/'images.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==7
    call('merged-native',['render',out/'merged.ofd',1,600,480,out/'merged.png']);assert Image.open(out/'merged.png').tobytes()==Image.open(out/'native-1.png').tobytes()
    assert all(hashlib.sha256((out/n).read_bytes()).hexdigest()==sha for n,sha in snapshots.items())and not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    report=dict(passed=True,actualCleanPublishedCLI=True,sourceInputsUnchanged=True,RGBAExactAgainstIndependentPillow=records,originalWholePinnedJavaImageUtilsActuallyExecuted=not smoke,originalBGRGrayQuirkPreserved=True,maskAlphaIgnored=True,integerMeanGreaterThan244=True,independentPDFRGBAndAlphaStreamsExact=True,actualChinesePDFText=texts,actualNativeAndPDFTemplateRotateDuplicateMergePassed=True,opaqueAndTransparentZeroTolerancePoints=checks,missingMalformedAndUnsupportedAtomicFailurePassed=True,fullVisualAcceptancePassed=False,GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,smoke=smoke,calls=calls)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k not in['calls','RGBAExactAgainstIndependentPillow','opaqueAndTransparentZeroTolerancePoints']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);p.add_argument('--upstream',type=Path,default=Path('/workspace/ofdrw-upstream-reference'));a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None,a.upstream.resolve())
