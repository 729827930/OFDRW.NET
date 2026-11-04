#!/usr/bin/env python3
"""Actual mixed PNG crop canvas; independent Pillow/XML/PDF/native/Java controls."""
import argparse,base64,copy,hashlib,io,json,os,shutil,subprocess,zipfile
from pathlib import Path
from fractions import Fraction as F
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    def write(path,values):
        with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    def rgba(raw):im=Image.open(io.BytesIO(raw));im.load();return im.convert('RGBA')
    def ppm(label,pdf,page,target):
        p=subprocess.run([shutil.which(label),'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',str(pdf),str(target)],capture_output=True,timeout=120);(out/(target.name+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
    source=out/'source.png';im=Image.new('RGBA',(6,4));im.putdata([(i*17%256,(240-i*11)%256,i*37%256,[0,128,255][i%3])for i in range(24)]);im.save(source);source_bytes=source.read_bytes();crop=im.crop((1,1,4,3))
    plan=dict(source=dict(x=1,y=1,width=3,height=2),destination=dict(x=4,y=4,width=24,height=20),transform=dict(a=1,b=.25,c=.5,d=1,e=5,f=4),alpha=.5,clip=dict(x=2,y=2,width=40,height=32));p=out/'plan.json';p.write_text(json.dumps(plan,indent=2)+'\n')
    call('create',['create-image-canvas',out/'canvas.ofd',source,p,font]);call('repeat',['create-image-canvas',out/'repeat.ofd',source,p,font]);assert(out/'canvas.ofd').read_bytes()==(out/'repeat.ofd').read_bytes();original=parts(out/'canvas.ofd');page=E.fromstring(original['Doc_0/Pages/Page_0/Content.xml']);block=page.find('.//'+N+'PageBlock');assert[e.tag[len(N):]for e in block]==['PathObject','ImageObject','PathObject','ImageObject'];images=block.findall(N+'ImageObject');template_path=next(n for n in original if '/Templates/'in n and n.endswith('.xml'));template=E.fromstring(original[template_path]);images+=template.findall('.//'+N+'ImageObject');assert len(images)==3
    expected_matrices=[[24,6,10,20,11,9],[12,0,0,10,50,35],[48,0,0,30,8,6]];expected_alpha=[127,255,191];res=E.fromstring(original['Doc_0/DocumentRes.xml']);media={e.attrib['ID']:'Doc_0/Res/'+e.find(N+'MediaFile').text for e in res.iter(N+'MultiMedia')};control=dict(original)
    for n,(e,m,a)in enumerate(zip(images,expected_matrices,expected_alpha)):
        assert list(map(float,e.attrib['Boundary'].split()))==[10,15,80,60]and list(map(float,e.attrib['CTM'].split()))==m and int(e.attrib['Alpha'])==a
        wanted=im if n==1 else crop;name=media[e.attrib['ResourceID']];assert rgba(original[name]).size==wanted.size and rgba(original[name]).tobytes()==wanted.tobytes();buf=io.BytesIO();wanted.save(buf,format='PNG');control[name]=buf.getvalue()
    clip=images[0].find(N+'Clips');assert clip.attrib['TransFlag']=='false';tokens=clip.find('.//'+N+'AbbreviatedData').text.split();actual=[float(v)for v in tokens if v not in ['M','S','L','C']];points=[(2,2),(42,2),(42,34),(2,34)];expected=[]
    for x,y in points:expected.extend([float(F(x)+F(y,2)+5),float(F(x,4)+F(y)+4)])
    assert actual==expected and images[1].find(N+'Clips')is None and images[2].find(N+'Clips')is not None
    write(out/'control.ofd',control)
    for label,path in [('source',out/'canvas.ofd'),('control',out/'control.ofd')]:
        call(label+'-pdf',['convert-pdf',path,out/(label+'.pdf')]);pdf=PdfReader(out/(label+'.pdf'));assert len(pdf.pages)==2 and all('中文绘制测试'==''.join(pg.extract_text().split())for pg in pdf.pages)
        payloads=set()
        def embedded(resources,depth=0):
            assert depth<=8
            for item in resources.get('/XObject',{}).values():
                obj=item.get_object()
                if obj['/Subtype']=='/Form':yield from embedded(obj.get('/Resources',{}),depth+1)
                elif obj['/Subtype']=='/Image':yield obj
        for pg in pdf.pages:
            for obj in embedded(pg['/Resources']):
                wh=(int(obj['/Width']),int(obj['/Height']));assert obj['/ColorSpace']=='/DeviceRGB';rgb=obj.get_data();alpha=obj['/SMask'].get_object().get_data()if'/SMask'in obj else b'\xff'*(wh[0]*wh[1]);raw=b''.join(rgb[i:i+3]+alpha[i//3:i//3+1]for i in range(0,len(rgb),3));wanted=im if wh==(6,4)else crop;assert wh==wanted.size and raw==wanted.tobytes();payloads.add(wh)
        assert payloads=={(6,4),(3,2)};pdf.close()
        for number in [1,2]:call(label+'-native'+str(number),['render',path,number,400,360,out/f'{label}-native{number}.png'])
    pixel_gates=[]
    for number in [1,2]:assert Image.open(out/f'source-native{number}.png').tobytes()==Image.open(out/f'control-native{number}.png').tobytes()
    if not smoke:
        for tool in ['pdftocairo','pdftoppm']:
            assert shutil.which(tool)
            for number in [1,2]:
                for label in ['source','control']:ppm(tool,out/(label+'.pdf'),number,out/f'{label}-{tool}-{number}')
                actual=Image.open(out/f'source-{tool}-{number}.png').convert('RGB');other=Image.open(out/f'control-{tool}-{number}.png').convert('RGB');assert actual.size==other.size and actual.tobytes()==other.tobytes()
                native=Image.open(out/f'source-native{number}.png').convert('RGB');a=actual.tobytes();b=native.tobytes();equal=actual.size==native.size;ds=[abs(x-y)for x,y in zip(a,b)]if equal else[];pixel_gates.append(dict(backend=tool,page=number,expectedSize=[400,360],actualSize=list(actual.size),originalZeroTolerancePassed=equal and not any(ds),differenceChannels=sum(d!=0 for d in ds)if equal else None,max=max(ds,default=0)if equal else None,rootCauseFullyEstablished=False))
    # All geometry DTO members actually bind; no silent zero defaults or unused fields.
    for label,value in [('out-crop',dict(source=dict(x=5,y=3,width=2,height=2))),('zero-crop',dict(source=dict(x=0,y=0,width=0,height=1))),('bad-alpha',dict(alpha=2)),('singular',dict(transform=dict(a=0,b=0,c=0,d=0,e=0,f=0))),('missing-dest',dict(destination=dict(width=4,height=5))),('missing-matrix',dict(transform=dict(a=1,d=1))),('unknown',dict(sourcePixels=1)),('null-alpha',dict(alpha=None)),('clip-overflow',dict(clip=dict(x=0,y=0,width=1000001,height=1)))]:
        f=out/(label+'.json');f.write_text(json.dumps(value));target=out/(label+'.ofd');call(label,['create-image-canvas',target,source,f,font],1);assert not target.exists()
    dup=out/'duplicate.json';dup.write_text('{"alpha":1,"alpha":0}');call('duplicate',['create-image-canvas',out/'duplicate.ofd',source,dup,font],1);assert not(out/'duplicate.ofd').exists()
    bad=out/'bad.png';bad.write_bytes(source_bytes[:-1]);call('bad-png',['create-image-canvas',out/'bad.ofd',bad,p,font],1);assert not(out/'bad.ofd').exists()
    bmp=out/'wrong.bmp';im.convert('RGB').save(bmp);call('wrong-format',['create-image-canvas',out/'wrong.ofd',bmp,p,font],1);assert not(out/'wrong.ofd').exists()
    original_zip=(out/'canvas.ofd').read_bytes();call('existing',['create-image-canvas',out/'canvas.ofd',source,p,font],1);assert(out/'canvas.ofd').read_bytes()==original_zip
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=2)])));call('edit',['edit-ofd',edit,out/'edited.ofd',out/'canvas.ofd']);call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);assert len(PdfReader(out/'edited.pdf').pages)==3;call('merge',['merge-ofd',out/'merged.ofd',out/'canvas.ofd',out/'edited.ofd']);call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);pdf=PdfReader(out/'merged.pdf');assert len(pdf.pages)==5 and all('中文绘制测试'==''.join(pg.extract_text().split())for pg in pdf.pages);pdf.close()
    for f in ['edited.ofd','merged.ofd']:
        values=parts(out/f)
        for name,raw in values.items():
            if name.endswith('.png'):assert rgba(raw).tobytes()in[crop.tobytes(),im.tobytes()]
    assert source.read_bytes()==source_bytes and parts(out/'canvas.ofd')==original
    sample=root/'samples/documents/canvas-images';replay=json.loads((sample/'replay.json').read_text())
    for row in replay['files']:
        b=(sample/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    row=replay['font'];b=(root/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    call('sample',['create-image-canvas',out/'sample.ofd',sample/'source.png',sample/'plan.json',font]);assert(out/'sample.ofd').read_bytes()==(sample/'canvas.ofd').read_bytes()
    call('sample-pdf',['convert-pdf',out/'sample.ofd',out/'sample.pdf']);assert(out/'sample.pdf').read_bytes()==(sample/replay.get('currentPdf','canvas.pdf')).read_bytes()
    call('sample-preview',['render',out/'sample.ofd',1,400,360,out/'sample.png']);assert(out/'sample.png').read_bytes()==(sample/'preview.png').read_bytes()
    java=None
    if not smoke:
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-layout','ofdrw-font']);orig=[upstream/'ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/DrawContext.java',upstream/'ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/CanvasState.java',upstream/'ofdrw-layout/src/main/java/org/ofdrw/layout/engine/ResManager.java']
        cmd=['/usr/bin/java','-Djava.io.tmpdir='+str(temp),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),*map(str,orig),str(Path(__file__).with_name('CanvasImageOracle.java'))];proc=subprocess.run(cmd,capture_output=True,timeout=120);(out/'javac.stdout').write_bytes(proc.stdout);(out/'javac.stderr').write_bytes(proc.stderr);assert proc.returncode==0,proc.stderr
        results={}
        opaque=out/'opaque.png';im.convert('RGB').save(opaque)
        for label,img in [('rgba',source),('opaque',opaque)]:
            dest=out/('java-'+label);dest.mkdir();proc=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temp),'-cp',str(classes)+os.pathsep+cp,'CanvasImageOracle',str(out/'canvas.ofd'),str(img),str(dest)],capture_output=True,timeout=120);(out/('java-'+label+'.stdout')).write_bytes(proc.stdout);(out/('java-'+label+'.stderr')).write_bytes(proc.stderr);assert proc.returncode==0,proc.stderr
            block=E.fromstring(base64.b64decode(proc.stdout));items=block.findall(N+'ImageObject');assert len(items)==2 and all(list(map(float,e.attrib['CTM'].split()))==m for e,m in zip(items,expected_matrices[:2]));alpha=[int(e.attrib.get('Alpha','255'))for e in items];got=rgba((dest/'image-0.png').read_bytes());wanted=im.crop((1,1,4,3))if label=='rgba'else im.convert('RGB').convert('RGBA').crop((1,1,4,3));assert got.size==wanted.size;ds=[abs(a-b)for a,b in zip(got.tobytes(),wanted.tobytes())];visible=sum(got.getpixel((x,y))[k]*got.getpixel((x,y))[3]!=wanted.getpixel((x,y))[k]*wanted.getpixel((x,y))[3]for y in range(2)for x in range(3)for k in range(3));details=[dict(x=x,y=y,managed=list(wanted.getpixel((x,y))),java=list(got.getpixel((x,y))))for y in range(2)for x in range(3)if wanted.getpixel((x,y))!=got.getpixel((x,y))];hidden=sum(got.getpixel((x,y))[k]!=wanted.getpixel((x,y))[k]for y in range(2)for x in range(3)for k in range(3)if wanted.getpixel((x,y))[3]==0);results[label]=dict(differences=details,hiddenRGBDifferenceChannels=hidden,rawRGBAZeroGatePassed=not any(ds),differenceChannels=sum(d!=0 for d in ds),max=max(ds,default=0),premultipliedRGBDifferenceChannels=visible,alpha=alpha,alphaStateGatePassed=alpha==[127,255])
            assert alpha==[127,255]
            if label=='opaque':assert not any(ds)
        java=dict(actualPinnedDrawContextCanvasStateResManagerCompiled=True,actualCroppedOverloadExecutedAtPPM1=True,sourceFiles=[dict(path=str(p.relative_to(upstream)),sha256=hashlib.sha256(p.read_bytes()).hexdigest())for p in orig],results=results,unitParityOutsidePPM1Claimed=False,originalClipWireAndFullRendererParityClaimed=False,uniqueJDKRoundingCauseProven=False)
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,actualGeometryDTOsAndCropFieldsBound=True,independentPillowRGBAAndRawPDFRGBSMaskExact=True,independentAffineAndClipVertexAndAlphaAndOrderChecksPassed=True,sameBackendIndependentPillowPayloadControlPixelPairsPassed=True,sameBackendPixelPairScope=['native']if smoke else['native','pdftocairo','pdftoppm'],PDFBackendRenderEvidenceInheritedWhenSmoke=smoke,actualChinese2PageTemplate3PageEdit5PageMergeVerified=True,sourceAndFailedOutputUnchanged=True,actualREADMESampleRawReproduced=True,fullVisualAcceptancePassed=False,newCrossBackendZeroGates=pixel_gates,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,olderFailuresAndThresholdsRetained=True,signatureState='NOT_VERIFIED',HTMLProbeCalls=0,browserCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=True,calls=len(calls),expectedRefusals=sum(c['exitCode']!=0 for c in calls))))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
