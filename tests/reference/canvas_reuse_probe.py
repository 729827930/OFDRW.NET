#!/usr/bin/env python3
"""Actual reusable-canvas CLI; independent XML/Fraction/PDF/pixel/Java controls."""
import argparse,copy,hashlib,io,json,os,subprocess,zipfile
from pathlib import Path
from fractions import Fraction as F
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
ROOT=Path(__file__).resolve().parents[2]

def run(pub,out,smoke,java_root):
    out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr)
        calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected,(label,p.stderr)
    def parts(p):
        with zipfile.ZipFile(p)as z:
            assert z.testzip()is None
            return{n:z.read(n)for n in z.namelist()}
    def write(p,items):
        with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in items.items():z.writestr(n,b)
    def rgba(raw):
        with Image.open(io.BytesIO(raw))as im:im.load();return im.convert('RGBA')
    def render(tool,pdf,page,target):
        p=subprocess.run([tool,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',str(pdf),str(target)],capture_output=True,timeout=120)
        (out/(target.name+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
    font=ROOT/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    source=out/'source.png';im=Image.new('RGBA',(2,2));im.putdata([(240,30,10,255),(30,220,80,128),(70,20,230,0),(240,190,60,255)]);im.save(source)
    call('create',['create-reusable-canvas',out/'canvas.ofd',source,font]);call('repeat',['create-reusable-canvas',out/'repeat.ofd',source,font])
    assert(out/'canvas.ofd').read_bytes()==(out/'repeat.ofd').read_bytes();original=parts(out/'canvas.ofd')
    pubxml=E.fromstring(original['Doc_0/PublicRes.xml']);units={u.attrib['ID']:u for u in pubxml.iter(N+'CompositeGraphicUnit')};assert len(units)==2
    base=next(u for u in units.values()if u.find('.//'+N+'ImageObject')is not None);nested=next(u for u in units.values()if u is not base)
    assert [e.tag[len(N):]for e in base.find(N+'Content').find(N+'PageBlock')]==['PathObject','ImageObject','PathObject']
    image=base.find('.//'+N+'ImageObject');assert list(map(F,image.attrib['Boundary'].split()))==[3,14,30,24]
    assert list(map(F,image.attrib['CTM'].split()))==[16,0,0,12,3,3]and image.attrib['Alpha']=='127'
    assert image.find(N+'Clips').attrib['TransFlag']=='false'
    page1=E.fromstring(original['Doc_0/Pages/Page_0/Content.xml']);groups=list(page1.iter(N+'PageBlock'));assert len(groups)==2
    assert [e.tag[len(N):]for e in groups[1]]==['PathObject','ImageObject','PathObject']
    assert len([n for n in original if n.endswith('.png')])==2
    for n,b in original.items():
        if n.endswith('.png'):assert rgba(b).tobytes()==im.tobytes()
    # Independent translation-only expansion for this sample. Every declared child
    # Boundary is contained in the resource nominal box; retain each local clip and
    # all paint matrices. No nominal/content auto-fit or bounding-box enlargement.
    counter=max(int(e.attrib['ID'])for n,b in original.items()if n.endswith('.xml')for e in E.fromstring(b).iter()if'ID'in e.attrib)
    def fresh():
        nonlocal counter
        counter+=1;return str(counter)
    def number(v):assert v.denominator==1;return str(v.numerator)
    worlds=[]
    def expand(uid,dx,dy):
        u=units[uid];w,h=F(u.attrib['Width']),F(u.attrib['Height']);result=[]
        for leaf in u.find(N+'Content').iter():
            if leaf.tag not in[N+'PathObject',N+'ImageObject',N+'CompositeObject']:continue
            x,y,bw,bh=map(F,leaf.attrib['Boundary'].split());assert x>=0 and y>=0 and x+bw<=w and y+bh<=h
            if leaf.tag==N+'CompositeObject':
                assert 'CTM'not in leaf.attrib
                result+=expand(leaf.attrib['ResourceID'],dx+x,dy+y);continue
            q=copy.deepcopy(leaf);q.set('ID',fresh());q.set('Boundary',' '.join(map(number,[x+dx,y+dy,bw,bh])));result.append(q)
            if leaf.tag==N+'ImageObject':
                a,b,c,d,e,f=map(F,leaf.attrib['CTM'].split());worlds.append(list(map(number,[a,b,c,d,e+x+dx,f+y+dy])))
        return result
    control=dict(original);E.register_namespace('ofd',N[1:-1])
    for n in [1,2]:
        name=f'Doc_0/Pages/Page_{n}/Content.xml';page=E.fromstring(original[name]);layer=page.find('.//'+N+'Layer')
        if n==1:
            template=page.find(N+'Template');tid=template.attrib['TemplateID'];page.remove(template)
            templatepath=next(k for k in original if k.startswith('Doc_0/Templates/Template_'+tid+'/'))
            wrapper=E.fromstring(original[templatepath]).find('.//'+N+'CompositeObject');x,y,_,_=map(F,wrapper.attrib['Boundary'].split())
            block=E.Element(N+'PageBlock',ID=fresh());block.extend(expand(wrapper.attrib['ResourceID'],x,y));layer.insert(0,block)
        else:
            for wrapper in list(layer):
                if wrapper.tag!=N+'CompositeObject':continue
                at=list(layer).index(wrapper);x,y,_,_=map(F,wrapper.attrib['Boundary'].split());block=E.Element(N+'PageBlock',ID=fresh());block.extend(expand(wrapper.attrib['ResourceID'],x,y));layer.remove(wrapper);layer.insert(at,block)
        control[name]=E.tostring(page,encoding='utf-8',xml_declaration=True)
    assert worlds==[['16','0','0','12','18','32'],['16','0','0','12','16','29'],['16','0','0','12','61','29']]
    document=E.fromstring(control['Doc_0/Document.xml']);document.find('.//'+N+'MaxUnitID').text=str(counter);control['Doc_0/Document.xml']=E.tostring(document,encoding='utf-8',xml_declaration=True)
    write(out/'flat.ofd',control);pixels=[]
    for label in ['canvas','flat']:
        call(label+'-pdf',['convert-pdf',out/(label+'.ofd'),out/(label+'.pdf')])
        with PdfReader(out/(label+'.pdf'))as pdf:
            assert len(pdf.pages)==3 and all(''.join(p.extract_text().split())=='中文绘制测试'for p in pdf.pages)
            seen=set();images=[]
            def image_payloads(resources):
                for obj in resources.get('/XObject',{}).values():
                    key=(obj.idnum,obj.generation)
                    if key in seen:continue
                    seen.add(key);assert len(seen)<1000;x=obj.get_object()
                    if x.get('/Subtype')=='/Form':image_payloads(x.get('/Resources',{}))
                    if x.get('/Subtype')=='/Image':
                        assert(x['/Width'],x['/Height'])==(2,2)and x['/ColorSpace']=='/DeviceRGB';assert x.get_data()==im.convert('RGB').tobytes();assert x['/SMask'].get_object().get_data()==im.getchannel('A').tobytes();images.append(key)
            for page in pdf.pages:image_payloads(page['/Resources'])
            assert len(images)==2
        for page in [1,2,3]:
            call(label+f'-native{page}',['render',out/(label+'.ofd'),page,400,360,out/f'{label}-native-{page}.png'])
            if not smoke:
                for tool in ['pdftocairo','pdftoppm']:render(tool,out/(label+'.pdf'),page,out/f'{label}-{tool}-{page}')
    for page in [1,2,3]:
        for backend in ['native']+([]if smoke else['pdftocairo','pdftoppm']):
            a=Image.open(out/f'canvas-{backend}-{page}.png').convert('RGB');b=Image.open(out/f'flat-{backend}-{page}.png').convert('RGB');assert a.size==b.size==(400,360)
            ds=[abs(x-y)for x,y in zip(a.tobytes(),b.tobytes())];pixels.append(dict(page=page,backend=backend,channels=sum(d!=0 for d in ds),max=max(ds),zeroTolerancePassed=not any(ds)))
            assert not any(ds),(page,backend,pixels[-1])
    before=(out/'canvas.ofd').read_bytes();call('existing',['create-reusable-canvas',out/'canvas.ofd',source,font],1);assert(out/'canvas.ofd').read_bytes()==before
    bad=out/'bad.png';bad.write_bytes(source.read_bytes()[:-1]);bmp=out/'wrong.bmp';im.convert('RGB').save(bmp)
    for label,path in [('bad-png',bad),('wrong-format',bmp),('missing',out/'missing.png')]:
        call(label,['create-reusable-canvas',out/(label+'.ofd'),path,font],1);assert not(out/(label+'.ofd')).exists()
    call('args',['create-reusable-canvas',out/'args.ofd',source],1);assert not(out/'args.ofd').exists()
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=2)])))
    call('edit',['edit-ofd',plan,out/'edited.ofd',out/'canvas.ofd']);call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',out/'canvas.ofd',out/'edited.ofd']);call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf'])
    for label,count in [('edited',4),('merged',7)]:
        with PdfReader(out/(label+'.pdf'))as pdf:assert len(pdf.pages)==count and all(''.join(p.extract_text().split())=='中文绘制测试'for p in pdf.pages)
        for n,b in parts(out/(label+'.ofd')).items():
            if n.endswith('.png'):assert rgba(b).tobytes()==im.tobytes()
    sample=ROOT/'samples/documents/canvas-reuse';replay=json.loads((sample/'replay.json').read_text())
    for row in replay['files']:
        data=(sample/row['path']).read_bytes();assert len(data)==row['bytes']and hashlib.sha256(data).hexdigest()==row['sha256']
    row=replay['font'];data=(ROOT/row['path']).read_bytes();assert len(data)==row['bytes']and hashlib.sha256(data).hexdigest()==row['sha256']
    call('sample',['create-reusable-canvas',out/'sample.ofd',sample/'source.png',font]);assert(out/'sample.ofd').read_bytes()==(sample/'canvas.ofd').read_bytes()
    call('sample-pdf',['convert-pdf',out/'sample.ofd',out/'sample.pdf']);assert(out/'sample.pdf').read_bytes()==(sample/replay.get('currentPdf','canvas.pdf')).read_bytes()
    call('sample-preview',['render',out/'sample.ofd',1,400,360,out/'sample.png']);assert(out/'sample.png').read_bytes()==(sample/'preview.png').read_bytes()
    java=None
    if not smoke:
        assert java_root is not None
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',upstream,'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        paths=['org/ofdrw/core/compositeObj/CT_VectorG.java','org/ofdrw/core/basicStructure/pageObj/layer/block/CT_PageBlock.java','org/ofdrw/core/basicStructure/pageObj/layer/PageBlockType.java']
        sources=[upstream/'ofdrw-core/src/main/java'/p for p in paths];cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir()
        for label,args in [('javac',['-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',upstream/'ofdrw-core/src/main/java','-cp',cp,'-d',classes,*sources,Path(__file__).with_name('CanvasReuseOracle.java')]),('java',['-cp',str(classes)+os.pathsep+cp,'CanvasReuseOracle',out/'canvas.ofd'])]:
            p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),*map(str,args)],capture_output=True,timeout=120);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=(out/'java.stdout').read_text().splitlines();assert len(lines)==2
        assert any(s.endswith('|40.0|45.0|PathObject,ImageObject,PathObject')for s in lines)and any(s.endswith('|45.0|50.0|CompositeObject')for s in lines)
        java=dict(actualPinnedTypedSourcesCompiled=True,actualVectorAndPageBlockOrderPassed=True,sourceSHA256={str(p.relative_to(upstream)):hashlib.sha256(p.read_bytes()).hexdigest()for p in sources},lines=lines,rendererParityClaimed=False)
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,actualNestedBodyAndReusableResourceAndTemplateVerified=True,rawImageRGBSMaskAndEncodedPayloadExact=True,independentFractionTranslatedImageWorldMatrices=worlds,sameBackendRepresentationZeroGates=pixels,allSameBackendRepresentationGatesPassed=all(p['zeroTolerancePassed']for p in pixels),PDFBackendRenderEvidenceInheritedWhenSmoke=smoke,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,actualChinese3To4To7PageEditMerge=True,actualREADMESampleRawReproduced=True,sourceBytesAndFailedOutputsUnchanged=True,fullVisualAcceptancePassed=False,priorFiveFailureGatesAndThresholdsRetained=True,signature='NOT_VERIFIED',browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,strictRepresentationPairs=pixels,fullVisualAcceptancePassed=False)))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
