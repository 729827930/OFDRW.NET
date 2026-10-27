#!/usr/bin/env python3
"""Actual automatic flow: licensed Chinese prose→pages→Java/PDF/FreeType verification.
Independent FontTools metrics and PDF operators/geometry, not a reader/writer-only round trip.
"""
import argparse,base64,hashlib,importlib.metadata,json,os,pathlib,platform,subprocess,zipfile
import xml.etree.ElementTree as ET
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import BoundsPen
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter
from pypdf import PdfReader

p=argparse.ArgumentParser()
for name in ['published','dotnet-root','work-dir']:p.add_argument('--'+name,required=True)
p.add_argument('--java-classpath');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent
work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir()
cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
ns={'o':'http://www.ofdspec.org/2016'};report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'checks':[],'scope':'automatic single-column unshaped Latin/Han paragraphs, aspect-fit images, unsplit basic table rows/repeated first header; not complete Java layout/UAX14/complex shaping'}
def run(args,expected=0,native=True):
    cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=90)
    report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
    assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
tt=TTFont(font);cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm;glyph_set=tt.getGlyphSet();bounds={}
def glyph_bounds(cp):
    if cp not in bounds:
        pen=BoundsPen(glyph_set);glyph_set[cmap[cp]].draw(pen);bounds[cp]=pen.bounds
    return bounds[cp]
def read_ofd(path):
    with zipfile.ZipFile(path)as z:
        doc=ET.fromstring(z.read('Doc_0/Document.xml'));pages=[ET.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in doc.findall('o:Pages/o:Page',ns)]
        font_bytes=z.read('Doc_0/Res/font-1.otf');assert font_bytes==font.read_bytes()
    return pages
def lines(pages):
    result=[]
    for index,page in enumerate(pages):
        for text in page.findall('.//o:Content/o:Layer/o:TextObject',ns):
            b=list(map(float,text.attrib['Boundary'].split()));size=float(text.attrib['Size']);code=text.find('o:TextCode',ns);value=code.text or''
            x=b[0]+float(code.attrib.get('X',0));baseline=b[1]+float(code.attrib.get('Y',0));adv=[tt['hmtx'][cmap[ord(ch)]][0]*size/upm for ch in value]
            dx=list(map(float,code.attrib.get('DeltaX','').split()));assert len(dx)==max(0,len(value)-1)and all(abs(a-b)<1e-9 for a,b in zip(dx,adv[:-1]))
            cursor=x
            for ch,advance in zip(value,adv):
                box=glyph_bounds(ord(ch))
                if box:
                    assert cursor+box[0]*size/upm>=b[0]-1e-8 and cursor+box[2]*size/upm<=b[0]+b[2]+1e-8
                    assert baseline-box[3]*size/upm>=b[1]-1e-8 and baseline-box[1]*size/upm<=b[1]+b[3]+1e-8
                cursor+=advance
            result.append({'page':index+1,'text':value,'x':x,'top':b[1],'baseline':baseline,'height':b[3],'width':b[2],'size':size,'advance':sum(adv)})
    return result
def pdf_positions(pdf,expected,page_height):
    observed=[];origins=[]
    for i,page in enumerate(pdf.pages):
        def visit(text,cm,tm,font_dict,font_size):
            if not text.strip():return
            observed.append({'page':i+1,'text':text.strip(),'x':(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,'baseline':page_height-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72})
        page.extract_text(visitor_text=visit)
    assert len(observed)==len(expected),(len(observed),len(expected))
    # Visitor callbacks can report an identity/stale tm for adjacent same-font cells.
    # Independently parsed PDF operators provide the actual graphics/text matrices.
    def multiply(m,c):
        a,b,d,e,x,y=m;aa,bb,dd,ee,xx,yy=c
        return[a*aa+b*dd,a*bb+b*ee,d*aa+e*dd,d*bb+e*ee,x*aa+y*dd+xx,x*bb+y*ee+yy]
    for i,page in enumerate(pdf.pages):
        cm=[1,0,0,1,0,0];stack=[];tm=[1,0,0,1,0,0];seen=False
        for operands,operator in page.get_contents().operations:
            if operator==b'q':stack.append(cm[:])
            elif operator==b'Q':cm=stack.pop()
            elif operator==b'cm':cm=multiply(list(map(float,operands)),cm)
            elif operator==b'BT':seen=False
            elif operator==b'Tm':tm=list(map(float,operands))
            elif operator==b'TJ'and not seen:
                seen=True;origins.append({'page':i+1,'x':(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,'baseline':page_height-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72})
    assert len(origins)==len(expected);maximum=0
    for actual,origin,line in zip(observed,origins,expected):
        assert actual['text']==line['text'].strip()and actual['page']==line['page'],(actual,line)
        assert origin['page']==line['page'];maximum=max(maximum,abs(origin['x']-line['x']),abs(origin['baseline']-line['baseline']))
    assert maximum<1e-7,maximum;return{'lines':len(observed),'maximumBaselineOrXErrorMm':maximum}
try:
    for name,version in [('fonttools','4.61.1'),('Pillow','12.3.0'),('pypdf','6.10.0')]:assert importlib.metadata.version(name)==version
    report['oracles']={'FontTools':'4.61.1 MIT','Pillow':'12.3.0 retained licenses, FreeType/RAQM test only','pypdf':'6.10.0 BSD3','Poppler':run(['/usr/bin/pdfinfo','-v'],native=False).stderr.strip()}
    run(['create-layout-sample',font,'layout.ofd']);run(['inspect','layout.ofd']);pages=read_ofd(work/'layout.ofd');actual=lines(pages);assert len(pages)>=4
    for page in pages:
        assert page.find('o:Area/o:ApplicationBox',ns).text=='0 0 120 100'and page.find('o:Area/o:ContentBox',ns).text=='8 8 104 84'
    assert all(l['x']>=8-1e-8 and l['top']>=8-1e-8 and l['baseline']<=92+1e-8 for l in actual)
    run(['convert-pdf','layout.ofd','layout.pdf']);pdf=PdfReader(work/'layout.pdf',strict=True);assert len(pdf.pages)==len(pages)
    report['pdfPositions']=pdf_positions(pdf,actual,100)
    for page in pdf.pages:assert abs(float(page.mediabox.width)-120*72/25.4)<1e-8 and abs(float(page.mediabox.height)-100*72/25.4)<1e-8
    images=[(i+1,e)for i,p in enumerate(pages)for e in p.findall('.//o:ImageObject',ns)];assert len(images)==1
    image_box=list(map(float,images[0][1].attrib['Boundary'].split()));assert image_box[2:]==[60,30]
    header_pages=[l['page']for l in actual if l['text']=='编号'];assert len(header_pages)>=2 and len(set(header_pages))==len(header_pages)
    assert [l['text']for l in actual if l['text'].isdigit()]==[str(i)for i in range(1,13)]
    report['sample']={'pages':len(pages),'textLines':len(actual),'tableHeaderPages':header_pages,'all12DataRowsOnce':True,'imagePage':images[0][0],'imageBoundary':image_box,'fontSha256':hashlib.sha256(font.read_bytes()).hexdigest()}
    run(['/usr/bin/pdftoppm','-scale-to-x',960,'-scale-to-y',800,'-png','layout.pdf','layout'],native=False)
    # First page is measured flowing text. Independent FreeType reference with all optional shaping disabled.
    scale=8;reference=Image.new('L',(960*scale,800*scale),255);draw=ImageDraw.Draw(reference)
    for line in actual:
        if line['page']==1:draw.text((line['x']*8*scale,line['baseline']*8*scale),line['text'],font=ImageFont.truetype(str(font),round(line['size']*8*scale),layout_engine=ImageFont.Layout.RAQM),fill=0,anchor='ls',features=['-kern','-liga','-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk'])
    reference=reference.resize((960,800),Image.Resampling.LANCZOS);reference.save(work/'layout-freetype.png');rendered=Image.open(work/'layout-1.png').convert('L')
    aa=rendered.point(lambda p:255 if p<128 else 0);bb=reference.point(lambda p:255 if p<128 else 0);intersection=sum(v>0 for v in ImageChops.darker(aa,bb).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(aa,bb).get_flattened_data());iou=intersection/union
    outside=sum(v>0 for v in ImageChops.subtract(aa,bb.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(bb,aa.filter(ImageFilter.MaxFilter(3))).get_flattened_data());assert iou>=.95 and outside/union<.005,(iou,outside/union)
    report['freeTypePixels']={'maskIoU':iou,'outsideOnePixelFraction':outside/union,'scale':scale,'boxes':[aa.getbbox(),bb.getbbox()]}
    # Real CLI reflow of the same prose; source reconstruction and exact per-font deltas independently checked.
    source=(root/'samples/Ofdrw.Cli/Assets/layout-sample.txt').read_text().replace('\n',' ')*2;(work/'prose.txt').write_text(source)
    reflows=[]
    for label,width in [('narrow',70),('wide',120)]:
        run(['layout-text',font,'prose.txt',label+'.ofd',width,100]);flow_pages=read_ofd(work/(label+'.ofd'));ls=lines(flow_pages);assert''.join(l['text']for l in ls)==source
        assert all(l['x']>=8-1e-8 and l['top']+l['height']<=92+1e-8 for l in ls)
        expected_height=max(4.5*1.2,(tt['hhea'].ascent-tt['hhea'].descent+max(0,tt['hhea'].lineGap))*4.5/upm);assert all(abs(l['height']-expected_height)<1e-9 for l in ls)
        for page_index in range(1,len(flow_pages)+1):
            pl=[l for l in ls if l['page']==page_index];assert all(abs(b['top']-a['top']-expected_height)<1e-8 for a,b in zip(pl,pl[1:]))
        run(['convert-pdf',label+'.ofd',label+'.pdf']);parsed=PdfReader(work/(label+'.pdf'),strict=True);pdf_positions(parsed,ls,100)
        reflows.append({'widthMm':width,'pages':len(flow_pages),'lines':len(ls),'allSourceCharactersInOrder':True,'lineHeightMm':expected_height})
    assert reflows[0]['pages']>reflows[1]['pages']and reflows[0]['lines']>reflows[1]['lines'];report['reflow']=reflows
    if a.java_classpath:
        cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',work/'layout.ofd'],native=False);entry=next(v for v in r.stdout.splitlines()if v.startswith('OK\t')).split('\t');assert int(entry[2])==len(pages)
        assert base64.b64decode(entry[3]).decode().replace('|','')==''.join(l['text']for l in actual);assert'IMAGE\t2\t1\t'in r.stdout and'FONTS\t1'in r.stdout
        report['javaReference']={'stdout':r.stdout.strip(),'scope':'pinned original reader exact literal source lines/page/font/ImageIO; no Java page renderer'}
    # Input failures remain concise, without partial output or clobbered originals.
    for label,text in [('emoji','😀'),('mark','A\u0301'),('kana','ｶﾞ'),('hangul','ﾡﾾ')]:
        (work/(label+'.txt')).write_text(text);r=run(['layout-text',font,label+'.txt',label+'.ofd'],1);assert'Unsupported:'in r.stderr and not(work/(label+'.ofd')).exists()
    (work/'invalid.txt').write_bytes(b'\xff');run(['layout-text',font,'invalid.txt','invalid.ofd'],1);assert not(work/'invalid.ofd').exists()
    (work/'protected.ofd').write_bytes(b'protected');run(['layout-text',font,'prose.txt','protected.ofd'],1);assert(work/'protected.ofd').read_bytes()==b'protected'
    run(['layout-text',font,'prose.txt','unfit.ofd',17,17],1);assert not(work/'unfit.ofd').exists()
    report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
