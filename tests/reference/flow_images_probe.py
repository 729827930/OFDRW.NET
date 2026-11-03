#!/usr/bin/env python3
"""Real block-flow images, pinned Java geometry, independent ZIP/PDF/pixel checks."""
import argparse,copy,hashlib,json,os,shutil,subprocess,zipfile
from decimal import Decimal as D
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
        return p.stdout
    red=out/'red.png';Image.new('RGB',(2,1),(220,40,20)).save(red)
    rgba=out/'rgba.png';im=Image.new('RGBA',(2,2));im.putdata([(255,0,0,255),(0,255,0,128),(0,0,255,255),(255,255,0,0)]);im.save(rgba)
    photo=out/'photo.jpg';Image.new('RGB',(16,8),(30,140,210)).save(photo,quality=95,subsampling=0)
    originals={p.name:p.read_bytes()for p in [red,rgba,photo]}
    def block(file,w,h,alignment=0,after=2):return dict(image=dict(file=str(file),flow=dict(width=w,height=h,alignment=alignment,after=after)))
    plan=dict(page=dict(width=120,height=90,left=10,top=10,right=10,bottom=10),info=dict(docId='flow-images140',title='Explicit flow image blocks',creationDate='2026-11-03'),paragraphs=[block(red,20,10),block(rgba,40,15,1),block(photo,30,30,2),block(red,60,30,1,0)])
    def layout(label,p,fonts=[]):
        path=out/(label+'.json');path.write_text(json.dumps(p,ensure_ascii=False,indent=2)+'\n');return json.loads(call(label,['layout-rich',path,out/(label+'.ofd'),*fonts]))
    result=layout('images',plan);assert result['PageCount']==2 and result['Lines']==0
    expect=[(1,10,10,20,10),(1,40,22,40,15),(1,80,39,30,30),(2,30,10,60,30)]
    assert[(r['Page'],*[D(str(r['Content'][k]))for k in ['X','Y','Width','Height']])for r in result['ImageBlocks']]==expect
    def load(path):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None
            return{n:z.read(n)for n in z.namelist()}
    raw=load(out/'images.ofd');res=E.fromstring(raw['Doc_0/DocumentRes.xml']);bindings={x.attrib['ID']:raw['Doc_0/Res/'+x.find(N+'MediaFile').text]for x in res.iter(N+'MultiMedia')};assert len(bindings)==3
    assert set(bindings.values())==set(originals.values())and not any(n.endswith(('.ttf','.otf'))for n in raw)
    all_images=[]
    for p in range(1,3):
        xml=E.fromstring(raw[f'Doc_0/Pages/Page_{p-1}/Content.xml']);objects=list(xml.iter(N+'ImageObject'));want=[v for v in expect if v[0]==p];assert len(objects)==len(want)
        for image,(_,x,y,w,h)in zip(objects,want):
            assert list(map(D,image.attrib['Boundary'].split()))==[x,y,w,h]and list(map(D,image.attrib['CTM'].split()))==[w,0,0,h,0,0];all_images.append(image)
    assert all_images[0].attrib['ResourceID']==all_images[3].attrib['ResourceID']
    layout('repeat',plan);assert(out/'repeat.ofd').read_bytes()==(out/'images.ofd').read_bytes()
    call('pdf',['convert-pdf',out/'images.ofd',out/'images.pdf']);pdf=PdfReader(out/'images.pdf');assert len(pdf.pages)==2
    found=[];seen=set()
    def visit(resources):
        for value in resources.get('/XObject',{}).values():
            key=(value.idnum,value.generation)
            if key in seen:continue
            seen.add(key);o=value.get_object()
            if o.get('/Subtype')=='/Form':visit(o['/Resources'])
            elif o.get('/Subtype')=='/Image':
                if o.get('/Filter')=='/DCTDecode':assert o._data==originals['photo.jpg'];found.append('JPEG original')
                else:
                    wh=(int(o['/Width']),int(o['/Height']));rgb=o.get_data();alpha=o['/SMask'].get_object().get_data()if '/SMask'in o else bytes([255])*(wh[0]*wh[1]);actual=bytes(c for i in range(len(alpha))for c in [*rgb[3*i:3*i+3],alpha[i]])
                    assert actual==Image.open(red if wh==(2,1)else rgba).convert('RGBA').tobytes();found.append(str(wh))
    for p in pdf.pages:
        assert not(p.extract_text()or'').strip();assert abs(float(p.mediabox.width)-120*72/25.4)<1e-8;visit(p['/Resources'])
    assert sorted(found)==sorted(['JPEG original','(2, 1)','(2, 2)']);pdf.close()
    for p in [1,2]:call('native'+str(p),['render',out/'images.ofd',p,480,360,out/f'native{p}.png'])
    pixelchecks=[]
    if not smoke:
        for p in [1,2]:
            for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
                target=out/(label+str(p));q=subprocess.run([shutil.which(tool),'-f',str(p),'-l',str(p),'-singlefile','-png','-scale-to-x','480','-scale-to-y','360',str(out/'images.pdf'),str(target)],capture_output=True,timeout=120);(out/(label+str(p)+'.stderr')).write_bytes(q.stderr);assert q.returncode==0
        for page,x,y,color in [(1,15,15,(220,40,20)),(1,20,25,(255,255,255)),(1,50,25,(255,0,0)),(1,70,25,(127,255,127)),(1,50,33,(0,0,255)),(1,70,33,(255,255,255)),(2,40,20,(220,40,20))]:
            values={}
            for prefix in ['native','Cairo','Splash']:
                im=Image.open(out/f'{prefix}{page}.png').convert('RGB');assert im.size==(480,360);patch=[im.getpixel((x*4+dx,y*4+dy))for dx in [-1,0,1]for dy in [-1,0,1]];values[prefix]=all(v==color for v in patch)
            pixelchecks.append(dict(page=page,mm=[x,y],expected=color,exact3x3=values));assert all(values.values()),pixelchecks[-1]
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-layout','ofdrw-font'])
        q=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(Path(__file__).with_name('FlowImageBlockOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        q=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'FlowImageBlockOracle',str(red)],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(q.stdout);(out/'java.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        java=[tuple(map(D,row.split()))for row in q.stdout.decode().splitlines()];assert java==expect,java
    # Existing decoders/formats are actually exercised, not expanded by this API.
    for fmt in ['BMP','GIF','TIFF']:
        file=out/('small.'+fmt.lower());Image.new('RGB',(2,1),(20,140,210)).save(file,format=fmt)
        layout('format-'+fmt,dict(page=plan['page'],paragraphs=[block(file,20,5,1,0)]));call('pdf-'+fmt,['convert-pdf',out/('format-'+fmt+'.ofd'),out/(fmt+'.pdf')]);call('native-'+fmt,['render',out/('format-'+fmt+'.ofd'),1,480,360,out/(fmt+'.png')]);assert Image.open(out/(fmt+'.png')).getpixel((240,50))==(20,140,210)
    # Two-page Chinese form: margin bands, text, table-independent picture flow.
    cjk=copy.deepcopy(plan);cjk['info']['title']='中文图片块表单';cjk['header']=dict(text='中文',font=1,size=3);cjk['footer']=dict(text='{page}',font=1,size=3)
    cjk['paragraphs']=[dict(style=dict(font=1,size=4,after=2),spans=[dict(text='中文排版。')]),block(rgba,30,12,1,2),dict(style=dict(font=1,size=4,after=0),spans=[dict(text='测试绘制。')]),dict(**block(photo,30,24,2,0),pageBreakBefore=True),dict(style=dict(font=1,size=4,after=0),spans=[dict(text='中文测试。')])]
    cj=layout('chinese',cjk,[font]);assert cj['PageCount']==2 and len(cj['ImageBlocks'])==2
    call('chinese-pdf',['convert-pdf',out/'chinese.ofd',out/'chinese.pdf']);p=PdfReader(out/'chinese.pdf');assert len(p.pages)==2;txt=''.join(''.join((x.extract_text()or'').split())for x in p.pages);assert all(t in txt for t in ['中文排版。','测试绘制。','中文测试。','1','2']);p.close()
    call('chinese-native',['render',out/'chinese.ofd',1,480,360,out/'chinese.png'])
    samples=root/'samples/documents/flow-images';replay=json.loads((samples/'replay.json').read_text())
    for row in replay['inputs']:
        inputraw=(root/row['path']).read_bytes();assert len(inputraw)==row['bytes']and hashlib.sha256(inputraw).hexdigest()==row['sha256']
    for row in replay['files']:
        rawsample=(samples/row['path']).read_bytes();assert len(rawsample)==row['bytes']and hashlib.sha256(rawsample).hexdigest()==row['sha256']
    sampleplan=json.loads((samples/'form.json').read_text())
    for item in sampleplan['paragraphs']:
        if 'image'in item:item['image']['file']=str(root/item['image']['file'])
    layout('sample',sampleplan,[font]);assert(out/'sample.ofd').read_bytes()==(samples/'form.ofd').read_bytes()
    call('sample-pdf',['convert-pdf',out/'sample.ofd',out/'sample.pdf']);assert(out/'sample.pdf').read_bytes()==(samples/'form.pdf').read_bytes()
    call('sample-native',['render',out/'sample.ofd',1,480,360,out/'sample.png']);assert(out/'sample.png').read_bytes()==(samples/'preview.png').read_bytes()
    # Exact old CLI JSON and old source output stay unchanged.
    old=root/'samples/documents/positioned-images';oldplan=json.loads((old/'form.json').read_text());
    for item in oldplan['paragraphs']:
        if 'image'in item:item['image']['file']=str(root/item['image']['file'])
    legacy=layout('legacy',oldplan,[font]);assert(out/'legacy.ofd').read_bytes()==(old/'form.ofd').read_bytes()and 'ImageBlocks'not in legacy
    def reject(label,change):
        p=copy.deepcopy(plan);change(p);path=out/(label+'.json');path.write_text(json.dumps(p));target=out/(label+'.ofd');call(label,['layout-rich',path,target],1);assert not target.exists()
    reject('too-wide',lambda p:p['paragraphs'][0]['image']['flow'].update(width=100.0000001));reject('too-high',lambda p:p['paragraphs'][0]['image']['flow'].update(height=70.0000001));reject('zero-height',lambda p:p['paragraphs'][0]['image']['flow'].update(height=0));reject('invalid-align',lambda p:p['paragraphs'][0]['image']['flow'].update(alignment=3));reject('tiny-after',lambda p:p['paragraphs'][0]['image']['flow'].update(after=1e-30));reject('mixed-position',lambda p:p['paragraphs'][0]['image'].update(position=dict(x=0,y=0,width=20,height=5)));reject('missing-placement',lambda p:p['paragraphs'][0]['image'].pop('flow'));reject('flow-alpha',lambda p:p['paragraphs'][0]['image'].update(alpha=128));reject('mixed-text',lambda p:p['paragraphs'][0].update(spans=[dict(text='discard?')]));reject('missing-height',lambda p:p['paragraphs'][0]['image']['flow'].pop('height'));reject('bad-late-block',lambda p:p['paragraphs'][-1]['image']['flow'].update(width=-1))
    snapshot=(out/'images.ofd').read_bytes();call('no-overwrite',['layout-rich',out/'images.json',out/'images.ofd'],1);assert(out/'images.ofd').read_bytes()==snapshot
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',out/'images.ofd']);call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf'])
    for p in [1,3]:call('edit-native'+str(p),['render',out/'edited.ofd',p,360,480,out/f'edit-native{p}.png'])
    assert Image.open(out/'native1.png').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(out/'edit-native1.png').tobytes()==Image.open(out/'edit-native3.png').tobytes()
    call('merge',['merge-ofd',out/'merged.ofd',out/'images.ofd',out/'edited.ofd']);call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==5
    assert all((out/n).read_bytes()==b for n,b in originals.items())
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,originalPinnedJavaGeometryExecuted=not smoke,exactImagePlacements=expect,rawEncodedResourcesVerified=True,PDFOriginalJPEGAndRGBAVerified=True,pixelControls=pixelchecks,legacyRawBytesAndJSONUnchanged=True,ChineseTwoPagePDFTextVerified=True,editedRotationFullRasterExact=True,fullVisualAcceptancePassed=False,oldVisualFailuresInheritedNotRerun=True,scope='row-exclusive independent explicit dimensions; no float sharing/fit/implicit clipping',browserCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
