#!/usr/bin/env python3
"""Offline independent source/PNG/PDF pixels and actual published image-page CLI."""
import argparse,hashlib,io,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image,ImageDraw,ImageFont
from pypdf import PdfReader
from pypdf.generic import ContentStream

def run(published,output,legacy=None):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    fontpath=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0,cli=None):
        r=subprocess.run([str((cli or published)/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr)
        calls.append(dict(label=label,args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr
        return r
    # Self-generated licensed CJK scan, not OCR or searchable source text.
    image=Image.new('RGB',(240,160),'white');draw=ImageDraw.Draw(image);font=ImageFont.truetype(str(fontpath),28)
    draw.text((18,24),'中文测试',fill='black',font=font);draw.rectangle((20,95,70,130),fill=(20,100,200))
    image.save(output/'scan.bmp');image.save(output/'scan.tif',compression='tiff_lzw');image.save(output/'control.png');image.save(output/'control.jpg',quality=90)
    palette=Image.new('P',(240,160),0);palette.putpalette([255,255,255,0,0,0,20,100,200]+[0]*759)
    mask=image.convert('L');palette.paste(1,(0,0),mask.point(lambda x:255 if x<128 else 0));ImageDraw.Draw(palette).rectangle((20,95,70,130),fill=2)
    palette.save(output/'scan.gif',transparency=0,optimize=False,interlace=True)
    paths=[output/('scan'+ext)for ext in['.bmp','.gif','.tif']];expected=[Image.open(p).convert('RGBA')for p in paths]
    args=['convert-images',output/'pages.ofd',*paths,'--page',120,80,'--ppm',2];report=json.loads(call('convert',args).stdout)
    assert report['PageCount']==3 and report['TranscodedBytes']>0 and[page['InputFormat']for page in report['Pages']]==['BMP','GIF','TIFF']
    ns='{http://www.ofdspec.org/2016}';resources=[]
    with zipfile.ZipFile(output/'pages.ofd')as z:
        assert z.testzip()is None
        for name in z.namelist():
            if name.endswith('Res.xml'):
                root=E.fromstring(z.read(name));base=root.get('BaseLoc','');parent=Path(name).parent
                for mm in root.iter(ns+'MultiMedia'):
                    assert mm.get('Format')=='PNG';ref=mm.find(ns+'MediaFile').text;resources.append(z.read(str(parent/base/ref)))
        assert len(resources)==3
        for p,raw,original in zip(report['Pages'],resources,expected):
            decoded=Image.open(io.BytesIO(raw)).convert('RGBA');assert decoded.size==original.size and decoded.tobytes()==original.tobytes()
        for i,p in enumerate(report['Pages']):
            assert p['EncodedSHA256']==hashlib.sha256(resources[i]).hexdigest().upper() and p['InputEncodedSHA256']==hashlib.sha256(paths[i].read_bytes()).hexdigest().upper()
    call('pdf',['convert-pdf',output/'pages.ofd',output/'pages.pdf'])
    with PdfReader(output/'pages.pdf')as pdf:
        assert len(pdf.pages)==3
        for i,page in enumerate(pdf.pages):
            assert not(page.extract_text()or'').strip();objects=page['/Resources']['/XObject'].get_object();used=[args[0]for args,operator in page.get_contents().operations if operator==b'Do'];assert len(used)==1
            images=[objects[name].get_object()for name in used]
            if images[0].get('/Subtype')=='/Form':
                form=images[0];assert list(form['/BBox'])==[0,0,1,1]and form['/Group']['/S']=='/Transparency'
                used=[args[0]for args,operator in ContentStream(form,pdf).operations if operator==b'Do'];assert len(used)==1
                images=[form['/Resources']['/XObject'][used[0]].get_object()]
            assert images[0].get('/Subtype')=='/Image'
            img=images[0];assert(img['/Width'],img['/Height'])==(240,160);assert img.get_data()==expected[i].convert('RGB').tobytes()
            alpha=expected[i].getchannel('A').tobytes()
            if '/SMask'in img:assert img['/SMask'].get_object().get_data()==alpha
            else:assert set(alpha)=={255}
    for i,original in enumerate(expected,1):
        call('native'+str(i),['render',output/'pages.ofd',i,240,160,output/('page'+str(i)+'.png')]);actual=Image.open(output/('page'+str(i)+'.png')).convert('RGB');white=Image.new('RGBA',original.size,'white');white.alpha_composite(original);assert actual.size==(240,160)and actual.tobytes()==white.convert('RGB').tobytes()
    call('cjk',['create-container-sample',fontpath,output/'text.ofd'])
    call('merge',['merge-ofd',output/'merged.ofd',output/'text.ofd',output/'pages.ofd'])
    (output/'edit.json').write_text(json.dumps(dict(operations=[dict(action='duplicate',page=3,before=6),dict(action='rotate',page=6,degrees=90)],modificationDate='2026-11-02')))
    call('edit',['edit-ofd',output/'edit.json',output/'edited.ofd',output/'merged.ofd'])
    call('edited-pdf',['convert-pdf',output/'edited.ofd',output/'edited.pdf'])
    with PdfReader(output/'edited.pdf')as pdf:
        assert len(pdf.pages)==6;assert[(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages]==['中文测试','中文','','','','']
    # Actual CLI preflight failures preserve existing destinations and produce no output.
    before=hashlib.sha256((output/'pages.ofd').read_bytes()).hexdigest();call('overwrite',args,1);assert hashlib.sha256((output/'pages.ofd').read_bytes()).hexdigest()==before
    (output/'bad.gif').write_bytes((output/'scan.gif').read_bytes()[:-2]);call('damaged',['convert-images',output/'bad.ofd',paths[0],output/'bad.gif'],1);assert not(output/'bad.ofd').exists()
    image.save(output/'multi.tif',save_all=True,append_images=[image]);call('multipage',['convert-images',output/'multi.ofd',output/'multi.tif'],1);assert not(output/'multi.ofd').exists()
    palette.save(output/'animated.gif',save_all=True,append_images=[palette.transpose(Image.Transpose.FLIP_LEFT_RIGHT)],optimize=False);call('animated',['convert-images',output/'anim.ofd',output/'animated.gif'],1);assert not(output/'anim.ofd').exists()
    legacy_checked=False
    if legacy:
        for label,ext in [('png','.png'),('jpeg','.jpg')]:
            input=output/('control'+ext);common=[input,'--page',120,80,'--ppm',2]
            a=call('legacy-old-'+label,['convert-images',output/('old-'+label+'.ofd'),*common],cli=legacy)
            b=call('legacy-new-'+label,['convert-images',output/('new-'+label+'.ofd'),*common])
            assert a.stdout==b.stdout and(output/('old-'+label+'.ofd')).read_bytes()==(output/('new-'+label+'.ofd')).read_bytes()
        legacy_checked=True
    assert not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    value=dict(passed=True,actualPublishedCLI=True,independentSourceDecoder='Pillow '+Image.__version__,independentPDFReader='pypdf',normalizedResourcePixelsRGBAExact=True,originalSourceHashesAndStoredResourceHashesExact=True,PDFDecodedRGBAndAlphaExact=True,nativeOpaqueOrBinaryAlphaPixelsExact=True,actualChineseScanPages=3,scanTextNotOCR=True,combinedChineseVectorAndImageEditedPages=6,legacyOldPublicationRawOFDAndJSONExact=legacy_checked,failuresAtomicAndNoOverwrite=True,HTMLProbeCalls=0,browserCalls=0,originalVisualGatesChanged=False,fullVisualAcceptancePassed=False,calls=calls)
    (output/'report.json').write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in value.items()if k!='calls'}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--legacy',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.legacy.resolve()if a.legacy else None)
