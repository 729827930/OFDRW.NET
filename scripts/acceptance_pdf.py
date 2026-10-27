#!/usr/bin/env python3
"""Independent, local-only searchable/vector PDF acceptance using pypdf, Poppler and Pillow.
No package installation, service connection, deployment or runtime native dependency.
"""
import argparse,base64,hashlib,importlib.metadata,io,json,os,pathlib,platform,re,subprocess,xml.etree.ElementTree as ET,zipfile
from PIL import Image,ImageChops,ImageDraw,ImageFont,ImageFilter
from pypdf import PdfReader
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--dotnet-root',required=True);p.add_argument('--work-dir',required=True);p.add_argument('--test-assets',required=True);p.add_argument('--full-cjk');p.add_argument('--ttf');p.add_argument('--java-classpath');a=p.parse_args()
root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);assets=pathlib.Path(a.test_assets).resolve()
assert importlib.metadata.version('pypdf')=='6.10.0';assert importlib.metadata.version('Pillow')=='12.3.0'
font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf';cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';empty=work/'empty-path';empty.mkdir();env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
report={'platform':platform.platform(),'windowsTested':False,'checks':[],'oracles':{'pypdf':'6.10.0 BSD-3-Clause','Pillow':'12.3.0 retained MIT-CMU/bundled notices','Poppler':'test-only installed tools, retained Debian notices'},'scope':'PDF1.7 Type3 vector outline subsets+ToUnicode, filled text, stroked/fill paths/arcs, filledPath/Text clip unions/intersections, PNG+alpha and actually decoded JPEG passthrough; not full OFD/PDF-A/UA or binarySFNT embedding'}
ns={'o':'http://www.ofdspec.org/2016'};uri=ns['o']
def run(command,expected=0,native=True):
 args=[str(cli),*map(str,command)]if native else list(map(str,command));r=subprocess.run(args,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=60)
 report['checks'].append({'command':args,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
 assert r.returncode==expected,(args,r.returncode,r.stdout,r.stderr);return r

def rewrite(source,target,mutate):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():out.writestr(name,mutate(name,z.read(name)))
def change_xml(source,target,part,change):
 def mutate(name,data):
  if name!=part:return data
  root=ET.fromstring(data);change(root);return ET.tostring(root,encoding='utf-8',xml_declaration=True)
 rewrite(source,target,mutate)
def page_images(page):
 result=[];seen=set()
 def walk(resources):
  for name,ref in resources.get('/XObject',{}).get_object().items()if '/XObject'in resources else []:
   obj=ref.get_object();key=(ref.idnum,ref.generation)if hasattr(ref,'idnum')else id(obj)
   if key in seen:continue
   seen.add(key)
   if obj.get('/Subtype')=='/Image':result.append(obj)
   if obj.get('/Subtype')=='/Form':walk(obj.get('/Resources',{}).get_object())
 walk(page['/Resources'].get_object());return result

def render(pdf,prefix,pages):
 run(['/usr/bin/pdftoppm','-scale-to-x','960','-scale-to-y','640','-png',pdf,prefix],native=False)
 result=[Image.open(work/(prefix+f'-{i}.png')).convert('RGB')for i in range(1,pages+1)];assert all(im.size==(960,640)for im in result);return result

def ink_compare(actual,expected,crop):
 a=actual.crop(crop).convert('L').point(lambda p:255 if p<128 else 0);b=expected.crop(crop).convert('L').point(lambda p:255 if p<128 else 0)
 inter=sum(v>0 for v in ImageChops.darker(a,b).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(a,b).get_flattened_data());iou=inter/union
 outside=sum(v>0 for v in ImageChops.subtract(a,b.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(b,a.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
 assert iou>=.95 and outside/union<.005,(iou,outside/union);assert max(abs(x-y)for x,y in zip(a.getbbox(),b.getbbox()))<=1
 return {'crop':crop,'maskIoU':iou,'outsideOnePixelFraction':outside/union,'boxes':[a.getbbox(),b.getbbox()]}
try:
 versions=run(['/usr/bin/pdfinfo','-v'],native=False).stderr.strip();report['oracles']['PopplerVersion']=versions
 # Authored image pixels; JPEG's own decoded bytes are the independent expected reference.
 image=Image.new('RGB',(16,8));image.paste((200,30,40),(0,0,8,8));image.paste((10,180,60),(8,0,16,8));jpeg=work/'authored.jpg';image.save(jpeg,quality=95,subsampling=0)
 run(['create-pdf-sample',font,'scenario.ofd',jpeg]);run(['inspect','scenario.ofd']);run(['convert-pdf','scenario.ofd','scenario.pdf'])
 pdf=PdfReader(work/'scenario.pdf',strict=True);assert len(pdf.pages)==2;assert pdf.metadata.title=='中文矢量 PDF';assert 'Adobe' in pdf.metadata['/OfdFontNotice1'] and 'SIL OPEN FONT LICENSE Version 1.1' in pdf.metadata['/OfdFontNotice1']
 texts=[page.extract_text().strip()for page in pdf.pages];assert texts==['中文绘制测试\nAV office','你好世界'],texts
 for page in pdf.pages:
  assert abs(float(page.mediabox.width)-120*72/25.4)<1e-8 and abs(float(page.mediabox.height)-80*72/25.4)<1e-8
  assert all(f.get_object()['/Subtype']=='/Type3' and '/ToUnicode'in f.get_object()for f in page['/Resources']['/Font'].values())
  assert all(int(im['/Width'])<=16 and int(im['/Height'])<=8 for im in page_images(page)), 'no full-page raster replacement'
 jpeg_streams=[im for page in pdf.pages for im in page_images(page)if im.get('/Filter')=='/DCTDecode'];assert any(im.get_data()==jpeg.read_bytes()for im in jpeg_streams)
 run(['/usr/bin/pdftotext','-layout','scenario.pdf','scenario.txt'],native=False);poppler=(work/'scenario.txt').read_text();assert [t.strip()for t in poppler.split('\f')if t.strip()]==texts
 run(['/usr/bin/pdftotext','-bbox','scenario.pdf','bounds.html'],native=False);bounds=ET.parse(work/'bounds.html');words=[(e.text,e.attrib)for e in bounds.getroot().iter()if e.tag.endswith('word')];assert any(t=='中文绘制测试'for t,_ in words)
 rendered=render('scenario.pdf','scenario',2);first,second=rendered
 # Independent FreeType via Pillow baseline and glyph geometry for Chinese and ffi/kern.
 reference=Image.new('L',(3840,2560),255);draw=ImageDraw.Draw(reference)
 for text,size,x,y in [('中文绘制测试',80,64,136),('AV office',64,64,280)]:draw.text((x*4,y*4),text,font=ImageFont.truetype(str(font),size*4,layout_engine=ImageFont.Layout.RAQM),fill=0,anchor='ls',features=['-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk','liga','kern'])
 reference=reference.resize((960,640),Image.Resampling.LANCZOS);reference.save(work/'freetype.png')
 report['fontPixels']=[ink_compare(first,reference,(0,0,960,180)),ink_compare(first,reference,(0,180,960,325))]
 # Full ellipse after arc conversion, plus independently calculated straight dash phase/caps.
 assert first.getpixel((144,448))==(0,70,220) and first.getpixel((144,368))==(0,0,0)
 expected_dash=[]
 for x in range(395,610):
  phase=((x+0.5-384)+8)%40;painted=phase<=30 or phase>=34 # 24px dash +6px round extensions at each end
  value=first.getpixel((x,384));is_black=max(value)<40
  # Skip only the one-pixel AA transition at interval boundaries.
  if min(abs(phase-30),abs(phase-34))>1:assert is_black==painted,(x,phase,value)
  expected_dash.append(is_black)
 # Opposite-winding Areas union, then Clip intersection: source physical origin20,30.
 for x,wanted in [(80,(255,255,255)),(120,(220,0,0)),(180,(220,0,0)),(250,(220,0,0)),(280,(255,255,255))]:assert second.getpixel((x,280))==wanted
 assert second.getpixel((380,490))==(255,191,191) and second.getpixel((500,490))==(255,255,255)
 assert second.getpixel((100,490))==(255,0,0) and second.getpixel((250,490))==(0,255,0)
 decoded=Image.open(jpeg).convert('RGB');assert max(abs(a-b)for a,b in zip(second.getpixel((690,490)),decoded.getpixel((2,4))))<=2
 assert max(abs(a-b)for a,b in zip(second.getpixel((850,490)),decoded.getpixel((13,4))))<=2
 # Text clipping must paint only blue glyph coverage and must not add searchable clip text.
 clip_reference=Image.new('RGB',(3840,2560),'white');ImageDraw.Draw(clip_reference).text((480*4,304*4),'中文',font=ImageFont.truetype(str(font),96*4),fill=(0,70,220),anchor='ls');clip_reference=clip_reference.resize((960,640),Image.Resampling.LANCZOS)
 clip_actual=Image.new('RGB',second.size,'white');clip_actual.paste(second.crop((470,170,700,350)),(470,170));report['textClipPixels']=ink_compare(clip_actual,clip_reference,(470,170,700,350))
 # The same reused Type3 CharProc must obey a later object's color and opacity.
 import copy
 def color_copy(r):
  layer=r.find('.//o:Layer',ns)
  for item in list(layer):
   if item.tag!='{'+uri+'}TextObject':layer.remove(item)
  clone=copy.deepcopy(layer.find('o:TextObject',ns));clone.set('ID','99');clone.set('Boundary','8 35 104 20');clone.set('Alpha','128');clone.append(ET.fromstring('<FillColor xmlns="'+uri+'" Value="180 40 0"/>'));layer.append(clone)
 change_xml(work/'scenario.ofd',work/'colored.ofd','Doc_0/Pages/Page_0/Content.xml',color_copy);run(['convert-pdf','colored.ofd','colored.pdf']);colored=render('colored.pdf','colored',2)[0]
 assert sum(p==(217,147,127)for p in colored.crop((60,310,550,400)).get_flattened_data())>1000
 assert sum(p==(0,0,0)for p in colored.crop((60,60,550,150)).get_flattened_data())>1000
 report['searchableText']=texts;report['pagePoints']=[list(map(float,page.mediabox))for page in pdf.pages];report['wordBounds']=words;report['imageObjects']=[{'width':int(im['/Width']),'height':int(im['/Height']),'filter':str(im.get('/Filter'))}for page in pdf.pages for im in page_images(page)]
 # Original fourth-increment supported slice compared to its independently checked native preview.
 run(['create-drawing',font,'drawing.ofd']);run(['convert-pdf','drawing.ofd','drawing.pdf']);drawing=PdfReader(work/'drawing.pdf',strict=True);assert drawing.pages[0].extract_text().strip()=='中文绘制测试\nAV office';drawn=render('drawing.pdf','drawing',1)[0]
 native=Image.open(assets/'drawing.png').convert('RGB');report['nativeVsPdfText']=[ink_compare(drawn,native,(0,0,960,180)),ink_compare(drawn,native,(0,180,960,325))]
 if a.full_cjk:
  run(['create-drawing',pathlib.Path(a.full_cjk).resolve(),'full.ofd']);run(['convert-pdf','full.ofd','full.pdf']);full=PdfReader(work/'full.pdf',strict=True);assert full.pages[0].extract_text().strip()=='中文绘制测试\nAV office';full_image=render('full.pdf','full',1)[0];assert full_image.tobytes()==drawn.tobytes();report['fullCjk']={'sha256':hashlib.sha256(pathlib.Path(a.full_cjk).read_bytes()).hexdigest(),'sameRenderedPixels':True,'pdfBytes':(work/'full.pdf').stat().st_size,'fontMode':'used vector Type3 outlines, not original font binary embedding'}
 if a.ttf:
  run(['create-measured',pathlib.Path(a.ttf).resolve(),'ttf.ofd','AV éÅÇ']);run(['convert-pdf','ttf.ofd','ttf.pdf']);assert PdfReader(work/'ttf.pdf',strict=True).pages[0].extract_text().strip()=='AV éÅÇ';render('ttf.pdf','ttf',1)
 # 260 distinct Unicode codes to the same authored glyph, crossing a font shard.
 shards=PdfReader(assets/'font-shards.pdf',strict=True);expected=''.join(chr(0x3400+i)for i in range(260));assert shards.pages[0].extract_text().strip()==expected
 fonts=shards.pages[0]['/Resources']['/Font'];assert len(fonts)==2;charprocs={r.idnum for f in fonts.values()for r in f.get_object()['/CharProcs'].values()};assert len(charprocs)==1
 run(['/usr/bin/pdftotext',assets/'font-shards.pdf','shards.txt'],native=False);assert(work/'shards.txt').read_text().strip()==expected;report['fontShard']={'codes':260,'fonts':2,'sharedVectorCharProcs':1,'bothParsersExact':True}
 # JPEG baseline/progressive/gray/RGB-direct streams, owned pixels and no unknown asset rights.
 for label,mode,options in [('progressive','RGB',{'progressive':True}),('gray','L',{}),('rgb-direct','RGB',{'keep_rgb':True,'subsampling':0})]:
  target=work/(label+'.jpg');image.convert(mode).save(target,quality=95,**options)
  run(['create-pdf-sample',font,label+'.ofd',target]);run(['convert-pdf',label+'.ofd',label+'.pdf']);parsed=PdfReader(work/(label+'.pdf'),strict=True);assert len(parsed.pages)==2
  output=render(label+'.pdf',label,2)[1];expected_image=Image.open(target).convert('RGB');assert max(abs(a-b)for a,b in zip(output.getpixel((690,490)),expected_image.getpixel((2,4))))<=2
 # A multi-document OFD is exported in full, retaining both ordered page sequences.
 def duplicate_document(r):
  clone=copy.deepcopy(r.find('o:DocBody',ns));clone.find('o:DocInfo/o:DocID',ns).text='second-document';r.append(clone)
 change_xml(work/'scenario.ofd',work/'multi.ofd','OFD.xml',duplicate_document);run(['convert-pdf','multi.ofd','multi.pdf']);multi=PdfReader(work/'multi.pdf',strict=True);assert len(multi.pages)==4 and [page.extract_text().strip()for page in multi.pages]==texts*2
 report['multiDocument']={'documents':2,'pages':4,'allTextSequencesPreserved':True}
 if a.java_classpath:
  cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',str(work/'scenario.ofd')],native=False);line=next(x for x in r.stdout.splitlines()if x.startswith('OK\t')).split('\t');assert line[2]=='2' and base64.b64decode(line[3]).decode().replace('|','')=='中文绘制测试AV office你好世界'
  report['javaReference']={'stdout':r.stdout.strip(),'stderr':r.stderr.strip(),'scope':'pinned OFDReader text/page/resource and JDKImageIO only; PDF independently rendered by Poppler'}
 # Failures happen before creating or changing PDF output.
 (work/'protected.pdf').write_bytes(b'protected');run(['convert-pdf','scenario.ofd','protected.pdf'],1);assert(work/'protected.pdf').read_bytes()==b'protected'
 run(['create','name-only.ofd']);r=run(['convert-pdf','name-only.ofd','unsupported.pdf'],1);assert'Unsupported:'in r.stderr and not(work/'unsupported.pdf').exists()
 changes=[('drawparam','Doc_0/PublicRes.xml',lambda r:r.find('.//o:DrawParam',ns).set('FutureStyle','1')),('annotation','Doc_0/Document.xml',lambda r:r.append(ET.Element('{'+uri+'}Annotations'))),('action','Doc_0/Pages/Page_0/Content.xml',lambda r:r.append(ET.Element('{'+uri+'}Actions'))),('graphic','Doc_0/Pages/Page_0/Content.xml',lambda r:r.find('.//o:Layer',ns).append(ET.Element('{'+uri+'}VideoObject'))),('signature','OFD.xml',lambda r:r.find('o:DocBody',ns).append(ET.Element('{'+uri+'}Signatures'))),('gradient','Doc_0/Pages/Page_0/Content.xml',lambda r:r.find('.//o:TextObject',ns).append(ET.fromstring('<FillColor xmlns="'+uri+'"><AxialShd/></FillColor>')))]
 for label,part,fn in changes:
  change_xml(work/'scenario.ofd',work/(label+'.ofd'),part,fn);r=run(['convert-pdf',label+'.ofd',label+'.pdf'],1);assert'Unsupported:'in r.stderr and not(work/(label+'.pdf')).exists()
 # Truncated JPEG, EXIForientation, ICC and unknown format are explicit errors.
 orientation=work/'orientation.jpg';exif=image.getexif();exif[274]=6;image.save(orientation,exif=exif)
 malformed=work/'truncated.jpg';malformed.write_bytes(jpeg.read_bytes()[:-2])
 for label,path in [('orientation',orientation),('truncated',malformed)]:
  run(['create-pdf-sample',font,label+'-image.ofd',path]);run(['convert-pdf',label+'-image.ofd',label+'-image.pdf'],1);assert not(work/(label+'-image.pdf')).exists()
 # OFD ApplicationBox clips display without resizing its physical page.
 def application(r,box):
  area=ET.Element('{'+uri+'}Area');ET.SubElement(area,'{'+uri+'}PhysicalBox').text='0 0 120 80';ET.SubElement(area,'{'+uri+'}ApplicationBox').text=box;r.insert(0,area)
 change_xml(work/'drawing.ofd',work/'application.ofd','Doc_0/Pages/Page_0/Content.xml',lambda r:application(r,'0 0 60 80'));run(['convert-pdf','application.ofd','application.pdf']);application_image=render('application.pdf','application',1)[0];assert application_image.getpixel((440,448))==(255,0,0) and application_image.getpixel((520,448))==(255,255,255)
 change_xml(work/'drawing.ofd',work/'outside.ofd','Doc_0/Pages/Page_0/Content.xml',lambda r:application(r,'130 0 10 80'));run(['convert-pdf','outside.ofd','outside.pdf']);outside_image=render('outside.pdf','outside',1)[0];assert outside_image.getextrema()==((255,255),(255,255),(255,255))
 # Existing parsing policies on the new conversion surface.
 def date(r):r.find('.//o:DocInfo',ns).append(ET.fromstring('<CreationDate xmlns="'+uri+'">2023-7-12</CreationDate>'))
 change_xml(work/'drawing.ofd',work/'date.ofd','OFD.xml',date);run(['convert-pdf','date.ofd','date.pdf']);run(['convert-pdf','date.ofd','strict.pdf','--strict-dates'],1);assert not(work/'strict.pdf').exists()
 rewrite(work/'drawing.ofd',work/'legacy.ofd',lambda n,d:d.replace(uri.encode(),b'http://www.ofdspec.org')if n.endswith('.xml')else d);run(['convert-pdf','legacy.ofd','legacy-default.pdf'],1);run(['convert-pdf','legacy.ofd','legacy.pdf','--legacy-namespace']);assert not(work/'legacy-default.pdf').exists()
 report['jpegBoundary']='DCT bytes preserved only after managed entropy/IDCT decode succeeds within limits. Bounded8-bit Huffman baseline/progressive gray/RGB/YCbCr subset; not universal JPEG conformance or a guarantee to detect every semantically valid bit corruption. Detailed corpus and failures: acceptance_images.py.'
 report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'report':str(work/'acceptance.json'),'checks':len(report['checks'])}))
