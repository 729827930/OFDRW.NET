#!/usr/bin/env python3
"""Actual PNG CLI, independent Fraction/RGBA/chunk checks and original Java surface.
Background is a pre-composition RGB matte, never a replacement of white ink.
"""
import argparse,hashlib,io,json,os,struct,subprocess,zipfile,zlib
from fractions import Fraction as F
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}';BG=(17,31,47)

def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    fixture=root/'tests/Ofdrw.Tests/Fixtures/PngBackground'
    for row in json.loads((fixture/'original-white-manifest.json').read_text())['files']:
        raw=(fixture/row['path']).read_bytes();assert len(raw)==row['bytes']and hashlib.sha256(raw).hexdigest()==row['sha256']
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
    def png(raw,ppm=None):
        assert raw[:8]==b'\x89PNG\r\n\x1a\n';at=8;chunks=[]
        while at<len(raw):
            n=struct.unpack_from('>I',raw,at)[0];kind=raw[at+4:at+8];data=raw[at+8:at+8+n];assert zlib.crc32(kind+data)==struct.unpack_from('>I',raw,at+8+n)[0];chunks.append((kind,data));at+=n+12
        assert at==len(raw)and chunks[0][1][8:]==b'\x08\x02\0\0\0'
        assert[k for k,_ in chunks]==([b'IHDR',b'pHYs',b'IDAT',b'IEND']if ppm is not None else[b'IHDR',b'IDAT',b'IEND'])
        if ppm is not None:assert struct.unpack('>IIB',chunks[1][1])==(int(F(str(ppm))*1000+F(1,2)),)*2+(1,)
        im=Image.open(io.BytesIO(raw));assert im.mode=='RGB';im.load();return im
    def archive(path,ppm,background=None):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None;names=z.namelist();m=json.loads(z.read('manifest.json'));assert names==['manifest.json']+[p['EntryName']for p in m['Pages']]and m['Schema']=='OFDRW.NET.PNG/1'
            assert m.get('BackgroundRGB')==(list(background)if background is not None else None);images=[]
            for p in m['Pages']:
                raw=z.read(p['EntryName']);assert len(raw)==p['Bytes']and hashlib.sha256(raw).hexdigest()==p['SHA256'];im=png(raw,ppm);assert im.size==(p['Width'],p['Height']);images.append(im)
        return m,images
    def parts(path):
        with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
    def write(path,values):
        with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    physical=root/'samples/documents/png-export/physical.ofd';oldzip=root/'samples/documents/png-export/physical.zip'
    call('default',['export-png',physical,out/'default.zip','--ppm','2.5']);assert(out/'default.zip').read_bytes()==oldzip.read_bytes()
    call('explicit-white',['export-png',physical,out/'white.zip','--ppm','2.5','--background','#FFFFFF']);assert(out/'white.zip').read_bytes()==oldzip.read_bytes()
    archive(out/'default.zip',2.5)
    base=parts(physical);expected_count=0
    for label,application,pattern,white,alpha in [('physical',False,False,False,255),('application',True,False,False,255),('pattern',False,True,False,255),('white-ink',False,False,True,255),('alpha',False,False,False,128)]:
        values=dict(base);doc=E.fromstring(values['Doc/Document.xml']);page=E.fromstring(values['Doc/P.xml']);path=page.find('.//'+N+'PathObject');path.set('Alpha',str(alpha));fill=path.find(N+'FillColor');fill.set('Value','255 255 255'if white else'20 140 220')
        if application:E.SubElement(doc.find('.//'+N+'PageArea'),N+'ApplicationBox').text='-2.2 7.4 4.3 2.2'
        if pattern:
            fill.attrib.clear();p=E.SubElement(fill,N+'Pattern',Width='2',Height='1.2',XStep='3.5',YStep='2.2',RelativeTo='Object',ReflectMethod='Normal');cell=E.SubElement(p,N+'CellContent');leaf=E.SubElement(cell,N+'PathObject',ID='4',Boundary='0 0 2 1.2',Stroke='false',Fill='true',Rule='NonZero');E.SubElement(leaf,N+'AbbreviatedData').text='M 0 0 L 2 0 L 2 1.2 L 0 1.2 C';E.SubElement(leaf,N+'FillColor',Value='20 140 220')
        values['Doc/Document.xml']=E.tostring(doc,encoding='utf-8',xml_declaration=True);values['Doc/P.xml']=E.tostring(page,encoding='utf-8',xml_declaration=True);source=out/(label+'.ofd');write(source,values)
        call(label,['export-png',source,out/(label+'.zip'),'--ppm','2.5','--background','111f2f']);meta,images=archive(out/(label+'.zip'),2.5,BG);im=images[0];assert im.size==(26,11);expected=bytearray()
        for y in range(11):
            for x in range(26):
                count=0
                for sy in range(8):
                    for sx in range(8):
                        xx=F(16*x+2*sx+1,40);yy=F(16*y+2*sy+1,40);inside=xx<F('10.2')and yy<F('4.1')
                        if application:inside=inside and F('.8')<=xx<=F('5.1')and F('.4')<=yy<=F('2.6')
                        if pattern:inside=inside and xx%F('3.5')<2 and yy%F('2.2')<F('1.2')
                        count+=inside
                for fg,bg in zip((255,255,255)if white else(20,140,220),BG):expected.append(int(F(fg*alpha*count+bg*(255*64-alpha*count),255*64)+F(1,2)))
        assert im.tobytes()==expected;expected_count+=26*11
    # A pixel-aligned real OFD containing white ink, two alpha layers and an
    # RGBA image. Fraction expectations precede comparison with Java bytes.
    rootxml=E.Element(N+'OFD',Version='1.2',DocType='OFD');body=E.SubElement(rootxml,N+'DocBody');info=E.SubElement(body,N+'DocInfo');E.SubElement(info,N+'DocID').text='PNG-BACKGROUND139';E.SubElement(body,N+'DocRoot').text='Doc/Document.xml'
    doc=E.Element(N+'Document');common=E.SubElement(doc,N+'CommonData');E.SubElement(common,N+'MaxUnitID').text='7';area=E.SubElement(common,N+'PageArea');E.SubElement(area,N+'PhysicalBox').text='0 0 8 4';E.SubElement(common,N+'DocumentRes').text='DocumentRes.xml';E.SubElement(E.SubElement(doc,N+'Pages'),N+'Page',ID='1',BaseLoc='P.xml')
    page=E.Element(N+'Page');layer=E.SubElement(E.SubElement(page,N+'Content'),N+'Layer',ID='2')
    for ident,x,color,alpha in [(3,0,(255,255,255),255),(4,2,(201,100,50),128),(5,2,(30,180,230),64)]:
        obj=E.SubElement(layer,N+'PathObject',ID=str(ident),Boundary=f'{x} 0 2 4',Stroke='false',Fill='true',Alpha=str(alpha));E.SubElement(obj,N+'FillColor',Value=' '.join(map(str,color)));E.SubElement(obj,N+'AbbreviatedData').text='M 0 0 L 2 0 L 2 4 L 0 4 C'
    E.SubElement(layer,N+'ImageObject',ID='7',ResourceID='6',Boundary='4 0 3 4',CTM='3 0 0 4 0 0',Alpha='128');res=E.Element(N+'Res',BaseLoc='Res');media=E.SubElement(E.SubElement(res,N+'MultiMedias'),N+'MultiMedia',ID='6',Type='Image',Format='PNG');E.SubElement(media,N+'MediaFile').text='rgba.png'
    image=Image.new('RGBA',(3,1));image.putdata([(201,100,50,0),(201,100,50,128),(0,0,255,255)]);encoded=io.BytesIO();image.save(encoded,format='PNG');serialize=lambda e:E.tostring(e,encoding='utf-8',xml_declaration=True)
    composite=out/'composite.ofd';write(composite,{'OFD.xml':serialize(rootxml),'Doc/Document.xml':serialize(doc),'Doc/P.xml':serialize(page),'Doc/DocumentRes.xml':serialize(res),'Doc/Res/rgba.png':encoded.getvalue()})
    call('composite',['render',composite,1,8,4,out/'composite.png','--background','111F2F']);im=png((out/'composite.png').read_bytes())
    def composite_expected(background):
        result=[]
        for y in range(4):
            for x in range(8):
                rgb=list(map(F,background))
                def over(color,alpha):return[fg*alpha+bg*(1-alpha)for fg,bg in zip(color,rgb)]
                if x<2:rgb=[F(255)]*3
                elif x<4:rgb=over((201,100,50),F(128,255));rgb=over((30,180,230),F(64,255))
                elif x==5:rgb=over((201,100,50),F(16384,65025))
                elif x==6:rgb=over((0,0,255),F(128,255))
                result.append(tuple(int(c+F(1,2))for c in rgb))
        return result
    expected=composite_expected(BG)
    assert list(im.get_flattened_data())==expected
    assert parts(composite)==parts(fixture/'composite.ofd')
    call('composite-white',['render',fixture/'composite.ofd',1,8,4,out/'composite-white.png']);assert(out/'composite-white.png').read_bytes()==(fixture/'composite-white-138.png').read_bytes()
    white_expected=composite_expected((255,255,255));assert list(png((out/'composite-white.png').read_bytes()).get_flattened_data())==white_expected
    java_result=None
    if not smoke:
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        source_dir=upstream/'ofdrw-converter/src/main/java/org/ofdrw/converter/canvas';originals=[source_dir/n for n in ['CanvasSurface.java','BufferedImageSurface.java']];classes=out/'java-classes';classes.mkdir();temporary=out/'java-temp';temporary.mkdir()
        command=['/usr/bin/java','-Djava.io.tmpdir='+str(temporary),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',str(classes),*map(str,originals),str(Path(__file__).with_name('BackgroundSurfaceProbe.java'))];p=subprocess.run(command,capture_output=True,timeout=120);(out/'javac.stdout').write_bytes(p.stdout);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temporary),'-cp',str(classes),'BackgroundSurfaceProbe'],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0;raw=json.loads(p.stdout);assert len(raw['RGB'])==32
        count=channels=maximum=0;differences=[]
        for i,(actual,reference)in enumerate(zip(expected,raw['RGB'])):
            if i%8 in[0,1,4,7]:assert actual==tuple(reference)
            ds=[abs(a-b)for a,b in zip(actual,reference)]
            if any(ds):count+=1;channels+=sum(d!=0 for d in ds);maximum=max(maximum,max(ds));differences.append(dict(x=i%8,y=i//8,managed=actual,java=reference))
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temporary),'-cp',str(classes),'BackgroundSurfaceProbe','255','255','255'],capture_output=True,timeout=120);(out/'java-white.stdout').write_bytes(p.stdout);(out/'java-white.stderr').write_bytes(p.stderr);assert p.returncode==0;white=json.loads(p.stdout);white_pixels=white_channels=white_max=0
        for actual,reference in zip(white_expected,white['RGB']):
            ds=[abs(a-b)for a,b in zip(actual,reference)];white_pixels+=any(ds);white_channels+=sum(d!=0 for d in ds);white_max=max(white_max,max(ds))
        java_result=dict(originalSurfaceInitializationAndWhiteInkPassed=True,javaVersion=raw['javaVersion'],strictCompositePixelGatePassed=count==0,differencePixels=count,differenceChannels=channels,max=maximum,differences=differences,old138WhiteNativeRawUnchanged=True,whiteStrictCompositePixelGatePassed=white_pixels==0,whiteDifferencePixels=white_pixels,whiteDifferenceChannels=white_channels,whiteMax=white_max,uniqueJDKInternalRoundingCauseProven=False,scope='Only these original pinned surface classes and pixel-aligned synthetic operations in this JDK, not full AWT/OFD/ICC parity.',sourceFiles=[dict(path=str(f.relative_to(upstream)),sha256=hashlib.sha256(f.read_bytes()).hexdigest())for f in originals]);(out/'java-comparison.json').write_text(json.dumps(java_result,indent=2)+'\n')
    source=root/'samples/documents/positioned-images/form.ofd';source_hash=hashlib.sha256(source.read_bytes()).hexdigest()
    call('chinese',['export-png',source,out/'chinese.zip','--pages','1,2,1','--index-base','sequence','--ppm','4','--background','111F2F']);meta,images=archive(out/'chinese.zip',4,BG);assert[p['PageIndex']for p in meta['Pages']]==[0,1,0]and images[0].tobytes()==images[2].tobytes()
    for x,y,color,a in [(76,21,(255,0,0),255*255),(82,21,(0,255,0),128*255),(76,28,(0,0,255),255*255),(82,28,(255,255,0),0),(22,42,(255,0,0),127*255),(37,42,(0,255,0),128*127),(22,58,(0,0,255),127*255),(37,58,(255,255,0),0),(26,46,(0,0,255),255*255)]:
        expected_rgb=tuple(int(F(fg*a+bg*(65025-a),65025)+F(1,2))for fg,bg in zip(color,BG));assert images[0].getpixel((x*4,y*4))==expected_rgb,(x,y,expected_rgb,images[0].getpixel((x*4,y*4)))
    for degree,transpose in [(90,Image.Transpose.ROTATE_270),(180,Image.Transpose.ROTATE_180),(270,Image.Transpose.ROTATE_90)]:
        target=out/f'chinese-{degree}.zip';call(f'chinese{degree}',['export-png',source,target,'--pages','1,2,1','--index-base','sequence','--ppm','4','--rotation',degree,'--background','111F2F']);_,rotated=archive(target,4,BG)
        assert all(a.transpose(transpose).tobytes()==b.tobytes()for a,b in zip(images,rotated))
    call('repeat',['export-png',source,out/'repeat.zip','--pages','1,2,1','--index-base','sequence','--ppm','4','--background','111F2F']);assert(out/'chinese.zip').read_bytes()==(out/'repeat.zip').read_bytes()
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
    call('edit',['edit-ofd',plan,out/'edited.ofd',source]);call('edited-export',['export-png',out/'edited.ofd',out/'edited.zip','--pages','3,1,3','--index-base','sequence','--ppm','1.5','--rotation','90','--background','111F2F']);_,edited=archive(out/'edited.zip',1.5,BG);assert edited[0].tobytes()==edited[1].tobytes()==edited[2].tobytes()
    call('merge',['merge-ofd',out/'merged.ofd',source,out/'edited.ofd']);call('merged-export',['export-png',out/'merged.ofd',out/'merged.zip','--pages','5,1','--index-base','sequence','--ppm','1','--background','000000']);archive(out/'merged.zip',1,(0,0,0));call('pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf'])
    texts=[''.join((p.extract_text()or'').split())for p in PdfReader(out/'merged.pdf').pages];assert texts==['中文中文中文中文','中文中文中文OFD','中文中文中文中文','中文中文中文OFD','中文中文中文中文'],texts
    assert hashlib.sha256(source.read_bytes()).hexdigest()==source_hash
    # Execute the documented small deliverables and verify their immutable
    # source/input digests without copying fonts or entire OFD archives.
    samples=root/'samples/documents/png-background';replay=json.loads((samples/'replay.json').read_text())
    assert{row['path']for row in replay['inputs']}=={'samples/documents/png-export/physical.ofd','samples/documents/positioned-images/form.ofd'}
    assert{row['path']for row in replay['outputs']}=={'physical.zip','preview.png','chinese-pages.zip','chinese-preview.png'}
    for row in replay['inputs']:
        raw=(root/row['path']).read_bytes();assert len(raw)==row['bytes']and hashlib.sha256(raw).hexdigest()==row['sha256']
    for row in replay['outputs']:
        raw=(samples/row['path']).read_bytes();assert len(raw)==row['bytes']and hashlib.sha256(raw).hexdigest()==row['sha256']
    for label,inputfile,options,ppm,preview in [('physical',physical,['--ppm','2.5'],2.5,'preview.png'),('chinese-pages',source,['--pages','1,2,1','--index-base','sequence','--ppm','4'],4,'chinese-preview.png')]:
        target=out/(label+'-sample.zip');call(label+'-sample',['export-png',inputfile,target,*options,'--background','F2F7FF']);assert target.read_bytes()==(samples/(label+'.zip')).read_bytes();_,ims=archive(target,ppm,(242,247,255))
        with zipfile.ZipFile(target)as z:m=json.loads(z.read('manifest.json'));assert z.read(m['Pages'][0]['EntryName'])==(samples/preview).read_bytes()
        if label=='physical':
            for y in range(11):
                for x in range(26):
                    k=sum(F(16*x+2*sx+1,40)<F('10.2')and F(16*y+2*sy+1,40)<F('4.1')for sy in range(8)for sx in range(8));expected=tuple((fg*k+bg*(64-k)+32)//64 for fg,bg in zip((20,140,220),(242,247,255)));assert ims[0].getpixel((x,y))==expected
        else:assert ims[0].getpixel((37*4,58*4))==(242,247,255)
    # Both public options may be combined in either order, with real stroke ink.
    pen=root/'samples/documents/canvas-pen/canvas.ofd';call('pen-edit',['edit-ofd',plan,out/'pen-edited.ofd',pen]);call('pen0',['render',pen,1,900,720,out/'pen0.png','--background','111F2F','--stroke-boundaries','source']);call('pen90',['render',out/'pen-edited.ofd',1,720,900,out/'pen90.png','--stroke-boundaries','source','--background','111F2F']);assert png((out/'pen0.png').read_bytes()).transpose(Image.Transpose.ROTATE_270).tobytes()==png((out/'pen90.png').read_bytes()).tobytes()
    before=hashlib.sha256((out/'physical.zip').read_bytes()).hexdigest();call('existing',['export-png',physical,out/'physical.zip','--background','111F2F'],1);assert hashlib.sha256((out/'physical.zip').read_bytes()).hexdigest()==before
    for i,options in enumerate([['--background','transparent'],['--background','12345678'],['--background','１２３４５６'],['--background','FFF'],['--background','111F2F','--background','000000']]):
        target=out/f'refuse{i}.zip';call(f'refuse{i}',['export-png',physical,target,*options],1);assert not target.exists()
    bad=parts(source);name=next(n for n in bad if n.endswith('/Page_1/Content.xml'));xml=E.fromstring(bad[name]);E.SubElement(xml,N+'Unsupported');bad[name]=E.tostring(xml,encoding='utf-8',xml_declaration=True);write(out/'late-unsupported.ofd',bad);call('late',['export-png',out/'late-unsupported.ofd',out/'late.zip','--background','111F2F'],1);assert not(out/'late.zip').exists()and not list(out.glob('.ofdrw-png-*.tmp'))
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,originalWhiteArchiveRawIdentical=True,explicitWhiteArchiveRawIdentical=True,original138WhiteCompositeRawIdentical=True,independentFractionPhysicalPixels=expected_count,independentFractionCompositePixels=32,sampleIndependentFractionPhysicalPixels=286,actualREADMESamplesRawReproduced=True,whiteInkAndTransparentRGBAAndLayerAlphaPassed=True,allPNGChunksAndCRCsAndHashesAndDensityChecked=True,chineseTwoPageRealSourceAndFivePageMergePDFPassed=True,allQuarterTurnsAndRepeatedPagesAndRawRepeatArchivePassed=True,sourceAndBackgroundFlagsCombined=True,sourceInputUnchanged=True,lateFailureAndInvalidBackgroundNoOutput=True,javaReference=java_result,javaReferenceInheritedWhenSmoke=smoke,fullVisualAcceptancePassed=False,oldVisualFailuresInheritedNotRerun=True,signatureStatus='NOT_VERIFIED',browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
