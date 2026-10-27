#!/usr/bin/env python3
"""Owned/licensed multi-OFD merge, ICC and stroke-clip independent acceptance.
Use an already published apphost. No service, download or dependency installation.
"""
import argparse,base64,copy,hashlib,io,json,os,pathlib,platform,struct,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageCms,ImageChops,ImageDraw,ImageFont,features
from fontTools.ttLib import TTFont
from fontTools.pens.t2CharStringPen import T2CharStringPen
from fontTools.pens.transformPen import TransformPen
from pypdf import PdfReader

p=argparse.ArgumentParser()
for name in ['published','dotnet-root','work-dir','test-assets']:p.add_argument('--'+name,required=True)
p.add_argument('--java-classpath');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);assets=pathlib.Path(a.test_assets).resolve()
cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
empty=work/'empty-path';empty.mkdir();env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
uri='http://www.ofdspec.org/2016';ns={'o':uri};q=lambda name:'{'+uri+'}'+name
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'checks':[],'scope':'strict single-document page/template/resource merge, RGB matrix/TRC JPEG→sRGB, path/text stroke clips; not full layout/ICC/merge/signature parity'}
def run(args,expected=0,native=True):
    cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=90)
    report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
    assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
    with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def save(path,data):
    with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
        for n,b in data.items():z.writestr(n,b)
def change(data,path,fn):
    r=ET.fromstring(data[path]);fn(r);data[path]=ET.tostring(r,encoding='utf-8',xml_declaration=True)
def element(name,text=None,**attrs):
    e=ET.Element(q(name),{k:str(v)for k,v in attrs.items()});e.text=text;return e
def render(pdf,label,count,width=960,height=640):
    run(['/usr/bin/pdftoppm','-scale-to-x',width,'-scale-to-y',height,'-png',pdf,label],native=False)
    return[Image.open(work/f'{label}-{i}.png').convert('RGB')for i in range(1,count+1)]
def masks(actual,expected):
    x=actual.convert('L').point(lambda v:255 if v<128 else 0);y=expected.convert('L').point(lambda v:255 if v<128 else 0)
    inter=sum(v>0 for v in ImageChops.darker(x,y).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(x,y).get_flattened_data());value={'iou':inter/union,'boxes':[x.getbbox(),y.getbbox()]};assert value['iou']>=.95,value;assert max(abs(a-b)for a,b in zip(x.getbbox(),y.getbbox()))<=1,value;return value
try:
    report['oracles']={'Pillow':'12.3.0','LCMS':features.version('littlecms2'),'FontTools':'4.61.1','pypdf':'6.10.0','Poppler':run(['/usr/bin/pdfinfo','-v'],native=False).stderr.strip()}
    import importlib.metadata
    for package,version in [('Pillow','12.3.0'),('fonttools','4.61.1'),('pypdf','6.10.0')]:assert importlib.metadata.version(package)==version
    assert features.version('littlecms2')=='2.19'
    # Licensed renamed derivative, no new external font binary or unverified source.
    derived=TTFont(font,recalcTimestamp=False)
    replacements={1:'Ofdrw Merge CJK',2:'Regular',3:'OfdrwMergeCJK-1.007',4:'Ofdrw Merge CJK Regular',6:'OfdrwMergeCJK-Regular',16:'Ofdrw Merge CJK',17:'Regular'}
    for n in derived['name'].names:
        if n.nameID in replacements:n.string=replacements[n.nameID].encode(n.getEncoding())
    cff=derived['CFF '].cff;top=cff.topDictIndex[0];glyph_set=derived.getGlyphSet()
    for name in top.charset:
        original=top.CharStrings[name];advance,bearing=derived['hmtx'][name]
        pen=T2CharStringPen(round(advance*.8),glyph_set);glyph_set[name].draw(TransformPen(pen,(.8,0,0,1,0,0)))
        top.CharStrings[name]=pen.getCharString(private=original.private,globalSubrs=original.globalSubrs)
        derived['hmtx'][name]=(round(advance*.8),round(bearing*.8))
    cff.fontNames=['OfdrwMergeCJK-Regular'];top.FullName='Ofdrw Merge CJK Regular';top.FamilyName='Ofdrw Merge CJK'
    derived['head'].fontRevision=1.007;other_font=work/'OfdrwMergeCJK-Regular.otf';derived.save(other_font)
    report['licensedFont']={'sourceSha256':hashlib.sha256(font.read_bytes()).hexdigest(),'derivativeSha256':hashlib.sha256(other_font.read_bytes()).hexdigest(),'glyphOutlineAndAdvanceXScale':.8,'license':'retained Adobe copyright/OFL1.1 from fixture; renamed derivative with actual different outlines/metrics generated by this script'}
    # Profile bytes originate in the audited test CMM. Modify all shared TRCs to linear.
    profile=bytearray(ImageCms.ImageCmsProfile(ImageCms.createProfile('sRGB')).tobytes());count=struct.unpack_from('>I',profile,128)[0]
    for i in range(count):
        tag,at,size=struct.unpack_from('>4sII',profile,132+i*12)
        if tag in [b'rTRC',b'gTRC',b'bTRC']:
            assert size==32 and profile[at:at+4]==b'para';struct.pack_into('>HH5i',profile,at+8,3,0,65536,65536,0,0,0)
    chart=Image.new('RGB',(32,16));colors=[(20,60,110),(50,100,200),(180,80,40),(128,128,128)]
    for i,color in enumerate(colors):chart.paste(color,((i%2)*16,(i//2)*8,(i%2+1)*16,(i//2+1)*8))
    plain=work/'plain.jpg';profiled=work/'linear-profile.jpg';chart.save(plain,quality=95,subsampling=0,keep_rgb=True);chart.save(profiled,quality=95,subsampling=0,keep_rgb=True,icc_profile=bytes(profile))
    color_reports=[]
    for label,path in [('plain',plain),('linear-profile',profiled)]:
        run(['decode-jpeg',path,label+'.png']);actual=Image.open(work/(label+'.png')).convert('RGB');source=Image.open(path)
        expected=source.convert('RGB')if label=='plain'else ImageCms.profileToProfile(source,ImageCms.ImageCmsProfile(io.BytesIO(profile)),ImageCms.createProfile('sRGB'),renderingIntent=1,outputMode='RGB')
        diff=list(ImageChops.difference(actual,expected).get_flattened_data());maximum=max(max(v)for v in diff);mean=sum(sum(v)for v in diff)/(32*16*3);assert maximum<=3 and mean<=.6,(label,maximum,mean)
        color_reports.append({'case':label,'maxChannelError':maximum,'meanError':mean})
    assert Image.open(work/'linear-profile.png').getpixel((24,12))[:3]!=(128,128,128);report['icc']=color_reports
    def add_conflicts(path,index):
        data=parts(path);change(data,'OFD.xml',lambda r:setattr(r.find('o:DocBody/o:DocInfo/o:DocID',ns),'text','aaaaaaaaaaaa8aaa8aaaaaaaaaaaaaaa'));doc=ET.fromstring(data['Doc_0/Document.xml']);common=doc.find('o:CommonData',ns);common.find('o:MaxUnitID',ns).text='100'
        common.append(element('DefaultCS','92'));common.append(element('TemplatePage',ID=80,BaseLoc='Templates/T/Content.xml',ZOrder='Background',Name='Same template'))
        if index:
            area=common.find('o:PageArea',ns);area.find('o:PhysicalBox',ns).text='20 30 120 80'
            for name,text in [('ApplicationBox','25 35 100 65'),('ContentBox','30 40 90 55'),('BleedBox','21 31 118 78')]:area.append(element(name,text))
        data['Doc_0/Document.xml']=ET.tostring(doc)
        public=ET.fromstring(data['Doc_0/PublicRes.xml']);params=element('DrawParams');parent=element('DrawParam',ID=90,LineWidth=1);parent.append(element('FillColor',Value='200 30 40'if index else'64'));params.extend([parent,element('DrawParam',ID=91,Relative=90)])
        spaces=element('ColorSpaces');spaces.append(element('ColorSpace',ID=92,Type='RGB'if index else'GRAY',BitsPerComponent=8));public.extend([params,spaces]);data['Doc_0/PublicRes.xml']=ET.tostring(public)
        for number in range(2):
            part=f'Doc_0/Pages/Page_{number}/Content.xml';page=ET.fromstring(data[part]);page.insert(1,element('Template',TemplateID=80,ZOrder='Background'));page.find('o:Content/o:Layer',ns).set('DrawParam','91')
            if number==0:page.insert(2,element('PageRes','../../Scopes/Page.xml'))
            data[part]=ET.tostring(page)
        def scope(name,overlay):
            r=element('Res',BaseLoc='../Res');fonts=element('Fonts');f=element('Font',ID=1,FontName='Same source name',FamilyName=name);f.append(element('FontFile','overlay.otf'));fonts.append(f);r.append(fonts)
            if overlay:
                ps=element('DrawParams');dp=element('DrawParam',ID=90,LineWidth=2);dp.append(element('FillColor',Value='0 0 255'if index else'128'));ps.append(dp);r.append(ps)
            return ET.tostring(r)
        data['Doc_0/Scopes/Page.xml']=scope('Host overlay',True);data['Doc_0/Scopes/Template.xml']=scope('Template scope',False);data['Doc_0/Res/overlay.otf']=(font if index else other_font).read_bytes()
        page=element('Page');page.append(element('PageRes','../../Scopes/Template.xml'));content=element('Content');layer=element('Layer',ID=81,Type='Body',DrawParam=91);text=element('TextObject',ID=82,Boundary='80 35 35 12',Font=1,Size=6);text.append(element('TextCode','世界'if index else'中文',X=0,Y=7,DeltaX=6));layer.append(text);content.append(layer);page.append(content);data['Doc_0/Templates/T/Content.xml']=ET.tostring(page);save(path,data)
    inputs=[]
    for index in range(2):
        directory=work/('a'if index==0 else'b');directory.mkdir();path=directory/'same.ofd';run(['create-image-sample',font if index==0 else other_font,plain if index==0 else profiled,path]);add_conflicts(path,index);inputs.append(path)
    # Real CJK fill+stroke text clipping, independent FreeType outline/dilation reference.
    run(['create-drawing',font,'cjk-clip.ofd']);data=parts(work/'cjk-clip.ofd');pen=element('DrawParam',ID=501,LineWidth=1,Join='Round',Cap='Round')
    def add_pen(r):
        group=r.find('o:DrawParams',ns)
        if group is None:group=element('DrawParams');r.append(group)
        group.append(pen)
    change(data,'Doc_0/PublicRes.xml',add_pen)
    shape=element('Text',Font=1,Size=10,HScale=.75,Stroke='true',Fill='true');shape.append(element('TextCode','中文',X=0,Y=12,DeltaX=7.5));area=element('Area',DrawParam=501);area.append(shape);clip=element('Clip');clip.append(area);clips=element('Clips');clips.append(clip)
    obj=element('PathObject',ID=500,Boundary='75 40 40 30',Stroke='false',Fill='true');obj.append(element('FillColor',Value='0 70 220'));obj.append(element('AbbreviatedData','M 0 0 L 40 0 L 40 30 L 0 30 C'));obj.append(clips)
    change(data,'Doc_0/Pages/Page_0/Content.xml',lambda r:r.find('o:Content/o:Layer',ns).append(obj));change(data,'Doc_0/Document.xml',lambda r:setattr(r.find('o:CommonData/o:MaxUnitID',ns),'text','501'));save(work/'cjk-clip.ofd',data);inputs.append(work/'cjk-clip.ofd')
    originals=[];texts=[];poppler_source=[]
    for i,path in enumerate(inputs):
        pdf=work/f'source-{i}.pdf';run(['convert-pdf',path,pdf]);parsed=PdfReader(pdf,strict=True);texts.extend(p.extract_text().strip()for p in parsed.pages);originals.extend(render(pdf,f'source-{i}',len(parsed.pages)))
        run(['/usr/bin/pdftotext','-layout',pdf,f'source-{i}.txt'],native=False);poppler_source.extend(v.strip()for v in(work/f'source-{i}.txt').read_text().split('\f')if v.strip())
    source_hashes={str(p.relative_to(work)):hashlib.sha256(p.read_bytes()).hexdigest()for p in inputs}
    run(['merge-ofd','merged.ofd',*inputs]);assert source_hashes=={str(p.relative_to(work)):hashlib.sha256(p.read_bytes()).hexdigest()for p in inputs}
    run(['inspect','merged.ofd']);run(['convert-pdf','merged.ofd','merged.pdf']);merged=PdfReader(work/'merged.pdf',strict=True);assert len(merged.pages)==5 and [p.extract_text().strip()for p in merged.pages]==texts
    rendered=render('merged.pdf','merged',5);assert all(a.tobytes()==b.tobytes()for a,b in zip(originals,rendered)),'merged visual pixels changed'
    run(['/usr/bin/pdftotext','-layout','merged.pdf','merged.txt'],native=False);poppler_merged=[v.strip()for v in(work/'merged.txt').read_text().split('\f')if v.strip()];assert poppler_merged==poppler_source
    merged_parts=parts(work/'merged.ofd');doc=ET.fromstring(merged_parts['Doc_0/Document.xml']);assert len(doc.findall('o:Pages/o:Page',ns))==5 and len(doc.findall('o:CommonData/o:TemplatePage',ns))==2
    doc_id=ET.fromstring(merged_parts['OFD.xml']).find('o:DocBody/o:DocInfo/o:DocID',ns).text;assert len(doc_id)==32 and doc_id[12]=='8' and doc_id[16]in'89ab'
    ids=[int(e.attrib['ID'])for name,b in merged_parts.items()if name.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(ids)==len(set(ids))and max(ids)==int(doc.find('o:CommonData/o:MaxUnitID',ns).text)
    binary_hashes=[hashlib.sha256(b).hexdigest()for name,b in merged_parts.items()if name.startswith('Doc_0/Res/')];assert len(binary_hashes)==len(set(binary_hashes))
    source_images=[image for page in merged.pages for image in page.images];assert any(im.image.size==(32,16)for im in source_images)
    report['merge']={'inputs':3,'sameBasenameInputs':2,'pages':5,'templates':2,'sourceZipHashesUnchanged':source_hashes,'allPagePixelsExact':True,'pypdfPopplerEachPreserveSourceText':True,'contentOrderText':texts,'layoutOrderText':poppler_merged,'readingOrderScope':'pypdf content order and Poppler geometric layout order differ; both must match their original source pages','idsUnique':len(ids),'maxUnitId':max(ids),'deduplicatedBinaryParts':len(binary_hashes)}
    # Compare the CJK clip's outer stroke to FreeType glyphs plus a circular pen.
    glyph=Image.new('L',(900,600),0);draw=ImageDraw.Draw(glyph);draw.text((0,384),'中文',font=ImageFont.truetype(str(font),320),fill=255,anchor='ls',features=['-ccmp','-locl','-kern','-liga'])
    glyph=glyph.resize((675,600),Image.Resampling.LANCZOS);dilated=glyph.copy()
    for dy in range(-16,17):
        for dx in range(-16,17):
            if dx*dx+dy*dy<=256:dilated=ImageChops.lighter(dilated,ImageChops.offset(glyph,dx,dy))
    # Left/top clipping of the local clip mask is also bounded by the PathObject Boundary.
    reference=Image.new('L',(3840,2560),255);reference.paste(ImageChops.invert(dilated),(2400,1280));reference=reference.resize((960,640),Image.Resampling.LANCZOS);reference.save(work/'cjk-clip-freetype.png')
    report['cjkStrokeClip']=masks(rendered[-1].crop((600,320,800,470)),reference.crop((600,320,800,470)))
    # Isolate the nonuniform-CTM pen geometry with authored glyph/path fixtures.
    stroke_reports=[]
    for label,kind,shear,large in [('path','path',False,False),('text','text',False,False),('shear','path',True,False),('large-text','text',False,True)]:
        source=assets/f'stroke-{kind}-clip.ofd'
        if shear or large:
            data=parts(source)
            def modify(r):
                area=r.find('.//o:Clips/o:Clip/o:Area',ns)
                if shear:area.set('CTM','2 0 0.5 1 0 0')
                if large:area.find('o:Text',ns).set('Size','20');area.find('o:Text/o:TextCode',ns).set('Y','20')
            change(data,'Doc_0/Pages/Page_0/Content.xml',modify);source=work/(label+'.ofd');save(source,data)
        run(['convert-pdf',source,f'stroke-{label}.pdf']);image=render(f'stroke-{label}.pdf',f'stroke-{label}',1,400,300)[0]
        expected=Image.new('RGB',(400,300),'white')
        for y in range(300):
            for x in range(400):
                hits=0
                for sy in range(4):
                    for sx in range(4):
                        py=(y+(sy+.5)/4)/10;px=((x+(sx+.5)/4)/10-(.5*py if shear else 0))/2
                        if kind=='path':distance=((px-min(15,max(2,px)))**2+(py-5)**2)**.5
                        else:
                            left,right,top,bottom=(2.2,7.2,6,20)if large else(2.1,4.6,3,10)
                            distance=min(px-left,right-px,py-top,bottom-py)if left<=px<=right and top<=py<=bottom else((px-min(right,max(left,px)))**2+(py-min(bottom,max(top,py)))**2)**.5
                        hits+=distance<=.75
                alpha=hits/16;expected.putpixel((x,y),tuple(round(c*alpha+255*(1-alpha))for c in (0,70,220)))
        stroke_reports.append({'kind':label,**masks(image,expected)})
    report['nonuniformStrokeClip']=stroke_reports
    if a.java_classpath:
        cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',work/'merged.ofd'],native=False);line=next(v for v in r.stdout.splitlines()if v.startswith('OK\t')).split('\t');assert line[2]=='5'
        host_text=base64.b64decode(line[3]).decode().replace('|','');assert host_text=='中文绘制测试AV office你好世界'*2+'中文绘制测试AV office'
        assert 'FONTS\t'in r.stdout and len([v for v in r.stdout.splitlines()if v.startswith('IMAGE\t')])>=3
        report['javaReference']={'stdout':r.stdout.strip(),'hostLiteralTextExact':True,'scope':'pinned original reader metadata/host-text/resources/ImageIO; template text checked by independent PDF tools, no Java full-page renderer'}
    # Signed or unsupported semantics and unsafe paths must fail before writing a merged package.
    for label,part,mutate in [('signed','OFD.xml',lambda r:r.find('o:DocBody',ns).append(element('Signatures','Signatures.xml'))),('annotation','Doc_0/Document.xml',lambda r:r.append(element('Annotations','Annots.xml'))),('escape','Doc_0/PublicRes.xml',lambda r:r.set('BaseLoc','../../outside')),('unknown','Doc_0/Pages/Page_0/Content.xml',lambda r:r.append(element('Actions')))]:
        data=parts(inputs[0]);change(data,part,mutate);bad=work/(label+'.ofd');save(bad,data);r=run(['merge-ofd',label+'-result.ofd',inputs[1],bad],1);assert not(work/(label+'-result.ofd')).exists()
        if label in ['signed','annotation','unknown']:assert'Unsupported:'in r.stderr
    (work/'protected.ofd').write_bytes(b'protected');run(['merge-ofd','protected.ofd',*inputs],1);assert(work/'protected.ofd').read_bytes()==b'protected'
    run(['merge-ofd','missing-result.ofd',inputs[0],'absent.ofd'],1);assert not(work/'missing-result.ofd').exists()
    report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'report':str(work/'acceptance.json'),'checks':len(report['checks'])}))
