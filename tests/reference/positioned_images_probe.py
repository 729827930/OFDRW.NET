#!/usr/bin/env python3
"""Pinned ImgRender, original encoded bytes, independent RGBA/PDF and real CLI.
No browser, external resource lookup or signature interpretation.
"""
import argparse,base64,copy,hashlib,json,os,shutil,subprocess,zipfile
from decimal import Decimal as D
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'

def sample_plan(files):
    def image(name,box,alpha=255,**kw):return dict(image=dict(file=str(files[name]),position=dict(zip(['x','y','width','height'],box)),alpha=alpha),**kw)
    normal=dict(style=dict(font=1,size=3,after=0),spans=[dict(text='中文')])
    return dict(page=dict(width=120,height=90,left=10,top=10,right=10,bottom=10),info=dict(docId='positioned-images135',title='中文图片表单',creationDate='2026-11-03'),header=dict(text='中文',font=1,size=3,alignment=0),footer=dict(text='中文',font=1,size=3,alignment=2),paragraphs=[
        copy.deepcopy(normal),image('logo.png',(60,20,40,10)),copy.deepcopy(normal),image('logo.png',(20,40,20,20),127),image('blue.png',(25,45,10,10)),image('photo.jpg',(2,77,40,10)),
        image('blue.png',(0,0,120,90),0,pageBreakBefore=True),dict(style=dict(font=1,size=3,after=0,keepTogether=True),position=dict(x=3,y=3,width=40,height=6),spans=[dict(text='中文')]),image('blue.png',(70,25,30,5)),dict(style=dict(font=1,size=3,after=0),spans=[dict(text='OFD')])])

def create_assets(out):
    logo=Image.new('RGBA',(2,2));logo.putdata([(255,0,0,255),(0,255,0,128),(0,0,255,255),(255,255,0,0)]);logo.save(out/'logo.png')
    Image.new('RGB',(1,1),(0,0,255)).save(out/'blue.png')
    Image.new('RGB',(16,8),(30,140,210)).save(out/'photo.jpg',quality=95,subsampling=0)
    return {name:(out/name).resolve()for name in ['logo.png','blue.png','photo.jpg']}

def run(pub,out,smoke,java_root,upstream):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected))
        assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
        return p
    files=create_assets(out);originals={k:v.read_bytes()for k,v in files.items()};plan=sample_plan(files);source=out/'form.json';source.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n')
    result=json.loads(call('create',['layout-rich',source,out/'form.ofd',font]).stdout);assert result['PageCount']==2
    traces=result['PositionedImages'];assert[(x['Page'],x['Block'],x['Alpha'])for x in traces]==[(1,1,255),(1,3,127),(1,4,255),(1,5,255),(2,7,0),(2,9,255)]
    assert[(x['PixelWidth'],x['PixelHeight'])for x in traces]==[(2,2),(2,2),(1,1),(16,8),(1,1),(1,1)]
    expected=[[(60,20,40,10,255,'logo.png'),(20,40,20,20,127,'logo.png'),(25,45,10,10,255,'blue.png'),(2,77,40,10,255,'photo.jpg')],[(0,0,120,90,0,'blue.png'),(70,25,30,5,255,'blue.png')]]
    def pages(path):
        with zipfile.ZipFile(path)as z:return[E.fromstring(z.read('Doc_0/Pages/Page_'+str(i)+'/Content.xml'))for i in range(2)]
    original=(out/'form.ofd').read_bytes();original_sha=hashlib.sha256(original).hexdigest();page_xml=pages(out/'form.ofd')
    with zipfile.ZipFile(out/'form.ofd')as z:
        assert z.testzip()is None
        res=E.fromstring(z.read('Doc_0/DocumentRes.xml'));bindings={e.attrib['ID']:z.read('Doc_0/Res/'+e.find(N+'MediaFile').text)for e in res.iter(N+'MultiMedia')}
        assert len(bindings)==3 and set(bindings.values())==set(originals.values())
    image_ids=[]
    for page,items in zip(page_xml,expected):
        objects=list(page.iter(N+'ImageObject'));assert len(objects)==len(items)
        for o,(x,y,w,h,alpha,name)in zip(objects,items):
            assert list(map(D,o.attrib['Boundary'].split()))==list(map(D,[x,y,w,h]))
            assert list(map(D,o.attrib['CTM'].split()))==list(map(D,[w,0,0,h,0,0]))
            assert int(o.attrib.get('Alpha','255'))==alpha and bindings[o.attrib['ResourceID']]==originals[name]
            image_ids.append(o.attrib['ResourceID'])
    assert image_ids[0]==image_ids[1]and image_ids[2]==image_ids[4]==image_ids[5]
    assert [o.tag.removeprefix(N)for o in page_xml[0].find(N+'Content').find(N+'Layer')]==['TextObject','TextObject','TextObject','ImageObject','TextObject','ImageObject','ImageObject','ImageObject']
    body=copy.deepcopy(plan);body['paragraphs']=[p for p in body['paragraphs']if'image'not in p];body['paragraphs'][2]['pageBreakBefore']=True
    bp=out/'body-control.json';bp.write_text(json.dumps(body,ensure_ascii=False));call('body-control',['layout-rich',bp,out/'body-control.ofd',font])
    def text_wire(page):
        texts=[]
        for row in page.iter(N+'TextObject'):
            row=copy.deepcopy(row);row.attrib.pop('ID',None);texts.append(E.tostring(row))
        return texts
    assert [text_wire(p)for p in page_xml]==[text_wire(p)for p in pages(out/'body-control.ofd')]
    legacy=copy.deepcopy(plan);legacy['paragraphs']=legacy['paragraphs'][:1];lp=out/'legacy.json';lp.write_text(json.dumps(legacy,ensure_ascii=False));assert set(json.loads(call('legacy',['layout-rich',lp,out/'legacy.ofd',font]).stdout))=={'PageCount','Lines'}
    image_only=dict(page=plan['page'],info=dict(docId='images-only135'),paragraphs=[copy.deepcopy(plan['paragraphs'][1])]);ip=out/'image-only.json';ip.write_text(json.dumps(image_only))
    ir=json.loads(call('image-only',['layout-rich',ip,out/'image-only.ofd']).stdout);assert ir['PageCount']==1 and ir['Lines']==0 and len(ir['PositionedImages'])==1
    with zipfile.ZipFile(out/'image-only.ofd')as z:assert not any(n.endswith(('.otf','.ttf'))for n in z.namelist())
    call('image-only-pdf',['convert-pdf',out/'image-only.ofd',out/'image-only.pdf']);assert not(PdfReader(out/'image-only.pdf').pages[0].extract_text()or'').strip()
    call('missing-explicit-font',['layout-rich',lp,out/'no-font-text.ofd'],1);assert not(out/'no-font-text.ofd').exists()
    old_sample=Path(__file__).resolve().parents[2]/'samples/documents/positioned-paragraph'
    call('old-positioned-paragraph',['layout-rich',old_sample/'form.json',out/'old-positioned.ofd',font]);assert(out/'old-positioned.ofd').read_bytes()==(old_sample/'form.ofd').read_bytes()
    call('pdf',['convert-pdf',out/'form.ofd',out/'form.pdf']);pdf=PdfReader(out/'form.pdf');assert len(pdf.pages)==2
    texts=[''.join((p.extract_text()or'').split())for p in pdf.pages];assert texts==['中文中文中文中文','中文中文中文OFD'],texts
    found=[];seen=set();alphas=[]
    def visit(resources,depth=0):
        assert depth<8
        for value in resources.get('/ExtGState',{}).values():
            o=value.get_object()
            if '/ca'in o:alphas.append(float(o['/ca']))
        for value in resources.get('/XObject',{}).values():
            key=(value.idnum,value.generation)
            if key in seen:continue
            seen.add(key);assert len(seen)<64;o=value.get_object()
            if o.get('/Subtype')=='/Form':visit(o['/Resources'],depth+1)
            elif o.get('/Subtype')=='/Image':
                if o.get('/Filter')=='/DCTDecode':assert o._data==originals['photo.jpg'];found.append('JPEG-original')
                else:
                    w,h=int(o['/Width']),int(o['/Height']);rgb=o.get_data();alpha=o['/SMask'].get_object().get_data()if '/SMask'in o else bytes([255])*(w*h)
                    rgba=bytes(c for i in range(w*h)for c in[*rgb[3*i:3*i+3],alpha[i]])
                    assert rgba==Image.open(files['logo.png'if(w,h)==(2,2)else'blue.png']).convert('RGBA').tobytes();found.append((w,h))
    for p in pdf.pages:visit(p['/Resources'])
    assert sorted(map(str,found))==sorted(map(str,[(2,2),(1,1),'JPEG-original']))and any(abs(a-127/255)<1e-12 for a in alphas)and 0 in alphas
    pdf.close()
    checks=[]
    for page in [1,2]:call('native-'+str(page),['render',out/'form.ofd',page,480,360,out/('native-'+str(page)+'.png')])
    if not smoke:
        for page in [1,2]:
            for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
                target=out/(label+'-'+str(page));p=subprocess.run([shutil.which(tool),'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','480','-scale-to-y','360',str(out/'form.pdf'),str(target)],capture_output=True,timeout=120)
                (out/(label+'-'+str(page)+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
        # Reference is original input RGBA with exact integer pixel/object alpha,
        # not another implementation's output; fixed safe interior sample points.
        def over(rgba,alpha):
            a=rgba[3]*alpha;den=255*255
            return tuple(round((v*a+255*(den-a))/den)for v in rgba[:3])
        controls=[(1,65,22,over((255,0,0,255),255)),(1,85,22,over((0,255,0,128),255)),(1,65,27,(0,0,255)),(1,85,27,(255,255,255)),(1,22,42,over((255,0,0,255),127)),(1,32,42,over((0,255,0,128),127)),(1,22,52,over((0,0,255,255),127)),(1,32,52,(0,0,255)),(2,80,27,(0,0,255)),(2,105,70,(255,255,255))]
        for page,x,y,color in controls:
            actual={}
            for label,name in [('native','native'),('Cairo','Cairo'),('Splash','Splash')]:
                im=Image.open(out/(name+'-'+str(page)+'.png')).convert('RGB');assert im.size==(480,360)
                patch=[im.getpixel((x*4+dx,y*4+dy))for dx in [-1,0,1]for dy in [-1,0,1]];actual[label]=dict(pixel=patch[4],all3x3Exact=all(v==color for v in patch))
            checks.append(dict(page=page,mm=[x,y],expected=color,actual=actual,zeroTolerance=True))
        (out/'pixel-controls.json').write_text(json.dumps(checks,indent=2)+'\n');assert all(v['all3x3Exact']for c in checks for v in c['actual'].values()),checks
        classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-layout','ofdrw-font'])
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(Path(__file__).with_name('PositionedImageOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'PositionedImageOracle',str(out/'form.ofd'),str(files['logo.png'])],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=p.stdout.decode().strip().splitlines();assert len(lines)==3
        for line,alpha in zip(lines,[0,127,255]):
            image=E.fromstring(base64.b64decode(line)).find(N+'ImageObject');assert image is not None
            assert list(map(D,image.attrib['Boundary'].split()))==[2,1,30,4]and list(map(D,image.attrib['CTM'].split()))==[30,0,0,4,0,0]and int(image.attrib['Alpha'])==alpha
    # Every rejected specification must leave no partial output or source mutation.
    def reject(label,edit):
        bad=copy.deepcopy(plan);edit(bad);path=out/(label+'.json');path.write_text(json.dumps(bad,ensure_ascii=False));target=out/(label+'.ofd');call(label,['layout-rich',path,target,font],1);assert not target.exists()
    reject('outside',lambda p:p['paragraphs'][1]['image']['position'].update(x=100))
    reject('tiny',lambda p:p['paragraphs'][1]['image']['position'].update(x=1e-30))
    reject('missing-axis',lambda p:p['paragraphs'][1]['image']['position'].pop('width'))
    reject('alpha-range',lambda p:p['paragraphs'][1]['image'].update(alpha=256))
    reject('null-frame',lambda p:p['paragraphs'][1]['image'].update(position=None))
    reject('mixed-text',lambda p:p['paragraphs'][1].update(spans=[dict(text='中文')]))
    reject('missing-text-style',lambda p:p['paragraphs'][0].pop('style'))
    reject('missing-file',lambda p:p['paragraphs'][1]['image'].update(file=str(out/'missing.png')))
    (out/'bad.png').write_bytes(originals['logo.png'][:-1]+bytes([originals['logo.png'][-1]^1]));reject('bad-crc',lambda p:p['paragraphs'][1]['image'].update(file=str(out/'bad.png')))
    for extension in ['bmp','gif','tiff']:
        Image.new('RGB',(2,2),(20,30,40)).save(out/('unsupported.'+extension));reject('unsupported-'+extension,lambda p,e=extension:p['paragraphs'][1]['image'].update(file=str(out/('unsupported.'+e))))
    many=copy.deepcopy(plan);many['paragraphs']=[copy.deepcopy(plan['paragraphs'][1])for _ in range(257)];manypath=out/'too-many.json';manypath.write_text(json.dumps(many));call('too-many',['layout-rich',manypath,out/'too-many.ofd',font],1);assert not(out/'too-many.ofd').exists()
    call('no-overwrite',['layout-rich',source,out/'form.ofd',font],1);assert(out/'form.ofd').read_bytes()==original
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',out/'form.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf'])
    for page in [1,3]:call('edited-native-'+str(page),['render',out/'edited.ofd',page,360,480,out/('edited-native-'+str(page)+'.png')])
    assert Image.open(out/'edited-native-1.png').tobytes()==Image.open(out/'edited-native-3.png').tobytes()
    # Rotation control maps actual full source raster; no pixel shift or threshold.
    assert Image.open(out/'native-1.png').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(out/'edited-native-1.png').tobytes()
    call('merge',['merge-ofd',out/'merged.ofd',out/'form.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);call('merged-native',['render',out/'merged.ofd',1,480,360,out/'merged-native.png'])
    assert Image.open(out/'native-1.png').tobytes()==Image.open(out/'merged-native.png').tobytes()and len(PdfReader(out/'merged.pdf').pages)==5
    assert all(files[n].read_bytes()==raw for n,raw in originals.items())and hashlib.sha256((out/'form.ofd').read_bytes()).hexdigest()==original_sha
    report=dict(passed=True,actualCleanPublishedCLI=True,scope='PNG/JPEG current-page independent-mm dimensions and alpha8 only; not full Img/Div/API parity',smoke=smoke,calls=calls,pixelControls=checks,originalJavaExecuted=not smoke,bodyOnlyWireIdentical=True,originalEncodedImagesPreserved=True,PDFOriginalJPEGAndRGBAAndObjectAlphaVerified=True,rotationFullRasterExact=True,oldVisualFailuresInheritedNotRerun=True,fullVisualAcceptancePassed=False,browserCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);p.add_argument('--upstream',type=Path,default=Path('/workspace/ofdrw-upstream-reference'));a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root,a.upstream)
