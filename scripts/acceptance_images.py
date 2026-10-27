#!/usr/bin/env python3
"""Published managed JPEG, CJK HScale, page-hint and clipping acceptance.
Only authored pixels and the repository's licensed OFL font are used. Pillow,
FreeType, pypdf and Poppler are independent test oracles, never runtime dependencies.
"""
import argparse, copy, hashlib, importlib.metadata, json, os, pathlib, platform, subprocess
import xml.etree.ElementTree as ET
import zipfile
from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageFilter
from pypdf import PdfReader

p=argparse.ArgumentParser()
for name in ['published','dotnet-root','work-dir','test-assets']:p.add_argument('--'+name,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False)
assets=pathlib.Path(a.test_assets).resolve();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli'
font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
empty=work/'empty-path';empty.mkdir()
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
ns={'o':'http://www.ofdspec.org/2016'};uri=ns['o']
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'checks':[],
        'scope':'bounded8-bit Huffman DCT JPEG decoding, original DCT PDF passthrough after decode, HScale, ApplicationBox and inside ContentBox/ArtBox+BleedBox; not universal JPEG/print/font conformance'}

def run(args,expected=0,native=True):
    cmd=[str(cli),*map(str,args)]if native else list(map(str,args))
    r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=60)
    report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
    assert r.returncode==expected,(cmd,r.returncode,r.stdout,r.stderr)
    assert 'Unhandled exception'not in r.stderr
    return r

def rewrite(source,target,part,change):
    with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
        for name in z.namelist():
            data=z.read(name)
            if name==part:
                element=ET.fromstring(data);change(element);data=ET.tostring(element,encoding='utf-8',xml_declaration=True)
            out.writestr(name,data)

def compare_ink(actual,expected,crop):
    a=actual.crop(crop).convert('L').point(lambda v:255 if v<128 else 0)
    b=expected.crop(crop).convert('L').point(lambda v:255 if v<128 else 0)
    intersection=sum(v>0 for v in ImageChops.darker(a,b).get_flattened_data())
    union=sum(v>0 for v in ImageChops.lighter(a,b).get_flattened_data())
    outside=sum(v>0 for v in ImageChops.subtract(a,b.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
    outside+=sum(v>0 for v in ImageChops.subtract(b,a.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
    value={'crop':crop,'maskIoU':intersection/union,'outsideOnePixelFraction':outside/union,'boxes':[a.getbbox(),b.getbbox()]}
    assert value['maskIoU']>=.95 and value['outsideOnePixelFraction']<.005,value
    assert max(abs(x-y)for x,y in zip(a.getbbox(),b.getbbox()))<=1,value
    return value

try:
    for package,version in [('Pillow','12.3.0'),('pypdf','6.10.0')]:assert importlib.metadata.version(package)==version
    report['oracles']={'Pillow':'12.3.0 MIT-CMU plus retained bundled notices','pypdf':'6.10.0 BSD-3-Clause','Poppler':run(['/usr/bin/pdfinfo','-v'],native=False).stderr.strip()}
    corpus=work/'corpus';corpus.mkdir();comparisons=[]
    modes=[('420','RGB',{'subsampling':2}),('422','RGB',{'subsampling':1}),('444','RGB',{'subsampling':0}),
           ('gray','L',{}),('progressive420','RGB',{'subsampling':2,'progressive':True}),
           ('progressive444','RGB',{'subsampling':0,'progressive':True}),('restart','RGB',{'subsampling':2,'restart_marker_blocks':1}),
           ('rgb','RGB',{'subsampling':0,'keep_rgb':True})]
    for width,height in [(1,1),(2,2),(1,17),(3,7),(8,8),(9,5),(17,16),(31,23),(47,35)]:
        owned=Image.new('RGB',(width,height));owned.putdata([((x*29+y*7)%256,(x*3+y*19)%256,(x*13+y*23)%256)for y in range(height)for x in range(width)])
        results={}
        for label,mode,options in modes:
            stem=f'{width}x{height}-{label}';jpeg=corpus/(stem+'.jpg');png=corpus/(stem+'.png')
            owned.convert(mode).save(jpeg,quality=91,**options);run(['decode-jpeg',jpeg,png])
            actual=Image.open(png).convert('RGB');expected=Image.open(jpeg).convert('RGB')
            assert actual.size==expected.size==(width,height)
            diff=list(ImageChops.difference(actual,expected).get_flattened_data());maximum=max(max(pixel)for pixel in diff);mean=sum(sum(pixel)for pixel in diff)/(width*height*3)
            comparisons.append({'case':stem,'maxChannelError':maximum,'meanChannelError':mean})
            assert maximum<=4 and mean<=.6,comparisons[-1]
            results[label]=actual.tobytes()
        assert results['420']==results['progressive420']==results['restart']
        assert results['444']==results['progressive444']
    report['jpegCorpus']={'cases':len(comparisons),'maxChannelError':max(c['maxChannelError']for c in comparisons),'maximumMeanChannelError':max(c['meanChannelError']for c in comparisons),'baselineProgressiveRestartEquivalent':True,'comparisons':comparisons}
    jpeg=work/'authored.jpg';source=Image.new('RGB',(32,16));source.paste((200,30,40),(0,0,16,16));source.paste((10,180,60),(16,0,32,16));source.save(jpeg,quality=95,subsampling=0,progressive=True)
    run(['create-image-sample',font,jpeg,'image-sample.ofd']);run(['inspect','image-sample.ofd']);run(['convert-pdf','image-sample.ofd','image-sample.pdf'])
    for page in [1,2]:run(['render','image-sample.ofd',page,960,640,f'native-{page}.png'])
    pdf=PdfReader(work/'image-sample.pdf',strict=True);texts=[p.extract_text().strip()for p in pdf.pages]
    assert texts==['中文绘制测试\nAV office','你好世界']and len(pdf.pages)==2,texts
    run(['/usr/bin/pdftotext','-layout','image-sample.pdf','image-sample.txt'],native=False)
    assert [v.strip()for v in(work/'image-sample.txt').read_text().split('\f')if v.strip()]==texts
    run(['/usr/bin/pdftoppm','-scale-to-x','960','-scale-to-y','640','-png','image-sample.pdf','image-sample'],native=False)
    images=[Image.open(work/f'image-sample-{i}.png').convert('RGB')for i in [1,2]]
    for page,art,bleed in zip(pdf.pages,[(4,4,116,76),(10,15,100,70)],[(1,1,119,79)]*2):
        assert max(abs(v*72/25.4-float(actual))for v,actual in zip(art,page.artbox))<1e-8
        assert max(abs(v*72/25.4-float(actual))for v,actual in zip(bleed,page.bleedbox))<1e-8
        assert abs(float(page.mediabox.width)-120*72/25.4)<1e-8
        assert abs(float(page.mediabox.height)-80*72/25.4)<1e-8
        assert '/OfdPageArea'in page and all(f.get_object()['/Subtype']=='/Type3'for f in page['/Resources']['/Font'].values())
    assert b'75 Tz'in pdf.pages[0].get_contents().get_data()and b'120 Tz'in pdf.pages[0].get_contents().get_data()and b'60 Tz'in pdf.pages[1].get_contents().get_data()
    reference=Image.new('L',(3840,2560),255)
    for text,size,baseline,scale in [('中文绘制测试',80,136,.75),('AV office',64,280,1.2)]:
        row=Image.new('L',(3500,1500),255)
        ImageDraw.Draw(row).text((0,baseline*4),text,font=ImageFont.truetype(str(font),size*4,layout_engine=ImageFont.Layout.RAQM),fill=0,anchor='ls',features=['-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk','liga','kern'])
        row=row.resize((round(row.width*scale),row.height),Image.Resampling.LANCZOS)
        layer=Image.new('L',reference.size,255);layer.paste(row,(64*4,0));reference=ImageChops.darker(reference,layer)
    reference=reference.resize((960,640),Image.Resampling.LANCZOS);reference.save(work/'freetype-hscale.png')
    report['hscaleFreeType']=[compare_ink(images[0],reference,crop)for crop in [(0,0,960,180),(0,180,960,325)]]
    native=Image.open(work/'native-1.png');report['nativePdfText']=[compare_ink(images[0],native,crop)for crop in [(0,0,960,180),(0,180,960,325)]]
    for target in [images[0],Image.open(work/'native-1.png').convert('RGB')]:
        decoded=Image.open(jpeg).convert('RGB')
        for pos,pixel in [((120,450),(4,8)),((400,450),(26,8))]:assert max(abs(a-b)for a,b in zip(target.getpixel(pos),decoded.getpixel(pixel)))<=2
    # Second page has nonzero physical origin, ApplicationBox and image-local clip+alpha.
    for target in [images[1],Image.open(work/'native-2.png').convert('RGB')]:
        assert target.getpixel((30,330))==(255,255,255)and target.getpixel((350,330))==(255,255,255)
        assert max(abs(a-b)for a,b in zip(target.getpixel((60,330)),(214,86,93)))<=2
    report['pages']={'text':texts,'artBoxes':[list(map(float,p.artbox))for p in pdf.pages],'bleedBoxes':[list(map(float,p.bleedbox))for p in pdf.pages],'nonzeroPhysicalOriginApplicationClipAlpha':'passed'}
    def duplicate(r):
        body=copy.deepcopy(r.find('o:DocBody',ns));body.find('o:DocInfo/o:DocID',ns).text='second-document';r.append(body)
    rewrite(work/'image-sample.ofd',work/'multi.ofd','OFD.xml',duplicate);run(['convert-pdf','multi.ofd','multi.pdf'])
    multi=PdfReader(work/'multi.pdf',strict=True);assert len(multi.pages)==4 and [p.extract_text().strip()for p in multi.pages]==texts*2
    report['multiDocument']={'documents':2,'pages':4,'textOrderExact':True}
    # Known entropy-corrupt source retains valid marker/table structure; use the real pipeline.
    bad=(assets/'authored-jpeg.jpg').read_bytes();at=2
    while bad[at+1]!=218:at+=2+int.from_bytes(bad[at+2:at+4],'big')
    entropy=at+2+int.from_bytes(bad[at+2:at+4],'big')
    variants={'huffman':bad[:entropy]+bytes([128])+bad[entropy+1:],'padding':bad[:entropy]+bytes([0])+bad[entropy+1:],'restart':(assets/'corrupt-entropy.jpg').read_bytes()}
    for label,data in variants.items():
        path=work/(label+'.jpg');path.write_bytes(data)
        run(['decode-jpeg',path,label+'.png'],1);assert not(work/(label+'.png')).exists()
        run(['create-image-sample',font,path,label+'.ofd'])
        run(['convert-pdf',label+'.ofd',label+'.pdf'],1);assert not(work/(label+'.pdf')).exists()
        run(['render',label+'.ofd',1,960,640,label+'-preview.png'],1);assert not(work/(label+'-preview.png')).exists()
    for op,input_name,target in [('decode-jpeg','authored.jpg','protected.png'),('convert-pdf','image-sample.ofd','protected.pdf')]:
        (work/target).write_bytes(b'protected');run([op,input_name,target],1);assert(work/target).read_bytes()==b'protected'
    for label,box in [('outside','121 0 1 10'),('epsilon-right','120.00000005 0 0.00000001 10'),('rounded-empty','10 10 0.0000000000000001 1')]:
        rewrite(work/'image-sample.ofd',work/(label+'.ofd'),'Doc_0/Pages/Page_0/Content.xml',lambda r:r.find('o:Area/o:ContentBox',ns).__setattr__('text',box))
        r=run(['convert-pdf',label+'.ofd',label+'.pdf'],1);assert 'Unsupported:'in r.stderr and not(work/(label+'.pdf')).exists()
    report['sourceFontSha256']=hashlib.sha256(font.read_bytes()).hexdigest();report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'report':str(work/'acceptance.json'),'checks':len(report['checks'])}))
