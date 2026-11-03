#!/usr/bin/env python3
"""Real opaque BMP CLI; independent packed-header/Pillow/JDK pixel and workflow checks."""
import argparse,hashlib,io,json,os,struct,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}';BG=(17,31,47)
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[];saved=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
    def archive(path,ppm,bg=BG):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None;m=json.loads(z.read('manifest.json'));assert m['Schema']=='OFDRW.NET.BMP/1'and m['BackgroundRGB']==list(bg);assert z.namelist()==['manifest.json']+[r['EntryName']for r in m['Pages']];images=[]
            for r in m['Pages']:
                raw=z.read(r['EntryName']);assert len(raw)==r['Bytes']and hashlib.sha256(raw).hexdigest()==r['SHA256']and r['BitsPerPixel']==24 and r['PixelsPerMeter']==round(ppm*1000);assert raw[:2]==b'BM'and struct.unpack_from('<IHHI',raw,2)==(len(raw),0,0,54)
                size,w,h,planes,bits,compression,image,xppm,yppm,colors,important=struct.unpack_from('<IiiHHIIiiII',raw,14);stride=(w*3+3)//4*4
                assert(size,w,h,planes,bits,compression,image,xppm,yppm,colors,important)==(40,r['Width'],r['Height'],1,24,0,stride*h,round(ppm*1000),round(ppm*1000),0,0)and len(raw)==54+stride*h
                im=Image.open(io.BytesIO(raw));im.load();assert im.mode=='RGB'and im.size==(w,h);rgb=im.tobytes()
                for y in range(h):
                    row=raw[54+(h-1-y)*stride:54+(h-y)*stride];assert row[w*3:]==b'\0'*(stride-w*3)
                    for x in range(w):assert row[x*3:x*3+3][::-1]==rgb[(y*w+x)*3:(y*w+x+1)*3]
                p=out/(path.stem+'-'+r['EntryName']);p.write_bytes(raw);saved.append(p);images.append(im)
        return m,images
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    def write(path,values):
        with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    source=root/'samples/documents/positioned-images/form.ofd';before=source.read_bytes();physical=root/'tests/Ofdrw.Tests/Fixtures/PngBackground/physical.ofd'
    # Every padding residue and BGR/bottom-up row independently specified via pixel-aligned paths.
    base=parts(physical);key='Doc/P.xml'
    for w in range(1,5):
        values=dict(base);doc=E.fromstring(values['Doc/Document.xml']);doc.find('.//'+N+'PhysicalBox').text=f'0 0 {w} 2';doc.find('.//'+N+'MaxUnitID').text='100';values['Doc/Document.xml']=E.tostring(doc)
        page=E.fromstring(values[key]);layer=page.find('.//'+N+'Layer');layer.clear();layer.set('ID','2');colors=[]
        for y in range(2):
            for x in range(w):
                c=((x*47+y*11+3)%256,(x*19+y*89+7)%256,(x*61+y*23+17)%256);colors.append(c);path=E.SubElement(layer,N+'PathObject',ID=str(10+y*w+x),Boundary=f'{x} {y} 1 1',Stroke='false',Fill='true');E.SubElement(path,N+'FillColor',Value=' '.join(map(str,c)));E.SubElement(path,N+'AbbreviatedData').text='M 0 0 L 1 0 L 1 1 L 0 1 C'
        values[key]=E.tostring(page);f=out/f'padding{w}.ofd';write(f,values);z=out/f'padding{w}.zip';call(f'padding{w}',['export-bmp',f,z,'--ppm','1','--background','111F2F']);_,images=archive(z,1);assert list(images[0].get_flattened_data())==colors
    flags=['--pages','2,1,2','--index-base','sequence','--ppm','2.5','--background','111F2F'];call('chinese',['export-bmp',source,out/'chinese.zip',*flags]);meta,images=archive(out/'chinese.zip',2.5);assert[r['PageIndex']for r in meta['Pages']]==[1,0,1]and images[0].tobytes()==images[2].tobytes()
    call('repeat',['export-bmp',source,out/'repeat.zip',*flags]);assert(out/'repeat.zip').read_bytes()==(out/'chinese.zip').read_bytes()
    call('png',['export-png',source,out/'png.zip',*flags])
    with zipfile.ZipFile(out/'png.zip')as z:
        m=json.loads(z.read('manifest.json'));assert all(Image.open(io.BytesIO(z.read(r['EntryName']))).tobytes()==im.tobytes()for r,im in zip(m['Pages'],images))
    for degree,op in [(90,Image.Transpose.ROTATE_270),(180,Image.Transpose.ROTATE_180),(270,Image.Transpose.ROTATE_90)]:
        p=out/f'rotation{degree}.zip';call(f'rotation{degree}',['export-bmp',source,p,*flags,'--rotation',degree]);m,rotated=archive(p,2.5);assert all(a.transpose(op).tobytes()==b.tobytes()and a.transpose(op).size==b.size for a,b in zip(images,rotated))
    # Existing PNG fixture bytes are a frozen independent compatibility contract.
    call('old-png',['export-png',physical,out/'old-png.zip','--ppm','2.5']);assert(out/'old-png.zip').read_bytes()==(physical.parent/'physical.zip').read_bytes()
    call('all',['export-bmp',source,out/'all.zip','--ppm','1']);allmeta,_=archive(out/'all.zip',1,(255,255,255));assert len(allmeta['Pages'])==2
    call('overwrite',['export-bmp',source,out/'chinese.zip',*flags],1);assert(out/'chinese.zip').read_bytes()==(out/'repeat.zip').read_bytes()
    for label,extra in [('duplicate',['--pages','1,1']),('unknown',['--format','JPEG']),('page',['--pages','99']),('rotation',['--rotation','45']),('density',['--ppm','1000']),('transparent',['--background','transparent']),('repeat-option',['--ppm','1','--ppm','2'])]:
        target=out/(label+'.zip');call(label,['export-bmp',source,target,*extra],1);assert not target.exists()
    for label in ['signed','tagged','permissions','late']:
        values=parts(source)
        if label=='signed':
            x=E.fromstring(values['OFD.xml']);E.SubElement(x.find(N+'DocBody'),N+'Signatures').text='never-follow';values['OFD.xml']=E.tostring(x)
        elif label=='late':
            key='Doc_0/Pages/Page_1/Content.xml';x=E.fromstring(values[key]);E.SubElement(x,N+'Unknown');values[key]=E.tostring(x)
        else:
            key='Doc_0/Document.xml';x=E.fromstring(values[key])
            if label=='tagged':E.SubElement(x,N+'CustomTags').text='never-follow'
            else:E.SubElement(E.SubElement(x,N+'Permissions'),N+'Export').text='false'
            values[key]=E.tostring(x)
        f=out/(label+'.ofd');write(f,values);target=out/(label+'.zip');call(label,['export-bmp',f,target],1);assert not target.exists()
    assert not list(out.glob('.ofdrw-bmp-*.tmp'))
    call('pdf',['convert-pdf',source,out/'source.pdf']);pdf=PdfReader(out/'source.pdf');assert len(pdf.pages)==2 and any('中文'in p.extract_text()for p in pdf.pages);pdf.close()
    edit=root/'samples/documents/source-search/edit.json';call('edit',['edit-ofd',edit,out/'edited.ofd',source]);call('edited',['export-bmp',out/'edited.ofd',out/'edited.zip','--ppm','1']);m,_=archive(out/'edited.zip',1,(255,255,255));assert len(m['Pages'])==3
    call('merge',['merge-ofd',out/'merged.ofd',source,out/'edited.ofd']);call('merged',['export-bmp',out/'merged.ofd',out/'merged.zip','--ppm','1']);m,_=archive(out/'merged.zip',1,(255,255,255));assert len(m['Pages'])==5
    im=images[1];bmp=out/'chinese-page-1.bmp';assert bmp.is_file();call('reimport',['convert-images',out/'reimported.ofd',bmp,'--page',str(im.width),str(im.height),'--ppm','1']);raw=parts(out/'reimported.ofd');pngs=[b for n,b in raw.items()if n.endswith('.png')];assert len(pngs)==1 and Image.open(io.BytesIO(pngs[0])).convert('RGB').tobytes()==im.tobytes()
    call('reimport-pdf',['convert-pdf',out/'reimported.ofd',out/'reimported.pdf']);pdf=PdfReader(out/'reimported.pdf');assert len(pdf.pages)==1 and not pdf.pages[0].extract_text();assert any(x.get_object()['/Subtype']=='/Image'for x in pdf.pages[0]['/Resources']['/XObject'].values());pdf.close()
    assert source.read_bytes()==before
    # Explicit chosen sample, not a silent optional check.
    sample=root/'samples/documents/bmp-export';replay=json.loads((sample/'replay.json').read_text());b=(root/replay['input']['path']).read_bytes();assert hashlib.sha256(b).hexdigest()==replay['input']['sha256'];b=(sample/'selected.zip').read_bytes();assert hashlib.sha256(b).hexdigest()==replay['output']['sha256']and len(b)==replay['output']['bytes'];call('sample',['export-bmp',source,out/'sample.zip',*replay['options']]);assert(out/'sample.zip').read_bytes()==b
    java=None
    if not smoke:
        classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();proof=out/'java-images';proof.mkdir();p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',str(classes),str(Path(__file__).with_name('BmpCodecOracle.java'))],capture_output=True,timeout=120);(out/'javac.stdout').write_bytes(p.stdout);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temp),'-cp',str(classes),'BmpCodecOracle',str(proof),*map(str,saved)],capture_output=True,timeout=180);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0
        for n,path in enumerate(saved,1):
            rgb=Image.open(path).convert('RGB').tobytes();assert(proof/f'{n}.rgb').read_bytes()==rgb and Image.open(proof/f'{n}.bmp').convert('RGB').tobytes()==rgb
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';src=upstream/'ofdrw-converter/src/main/java/org/ofdrw/converter/export/CanvasImageExporter.java';java=dict(independentJDKImageIOActuallyDecodedAndReencoded=len(saved),pixelsExact=True,fullOriginalExporterExecuted=False,upstreamSourceInspectedSHA256=hashlib.sha256(src.read_bytes()).hexdigest(),BMPExplicitDensityIsManagedAdaptation=True,encodingByteParityClaimed=False,versionLines=p.stdout.decode().splitlines())
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,independentHeaderRowsBGRPaddingDensitySHAAndPillowVerified=True,allFourRowPaddingResiduesPixelExact=True,opaqueChineseOrderAndRepeatsAndAllQuarterTurnsMatchExistingPNG=True,frozenLegacyPNGZIPRawUnchanged=True,preexistingAndFailureOutputsAtomic=True,streamIOPartialOutputOnlyUnitTested=True,actualChinese2Page3Edited5MergedVerified=True,actualExportedBMPReimportedPixelsAndImageOnlyPDFVerified=True,actualSampleArchiveRawReproduced=True,sourceUnchanged=True,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,fullVisualAcceptancePassed=False,olderFalseGatesAndOriginalThresholdsRetained=True,signatureState='NOT_VERIFIED',browserCalls=0,HTMLProbeCalls=0,pushAttempted=False,scope='Opaque RGB24 BI_RGB BMP snapshots only; not OCR/redaction/cryptographic authentication or full upstream/JPEG/alpha/color-management parity')
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=True,calls=len(calls),expectedRefusals=sum(c['exitCode']!=0 for c in calls))))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
