#!/usr/bin/env python3
"""Owned styled prose→real OFD→searchable vector PDF→independent font/pixel/Java checks.
No tool installation, user font discovery or product Java dependency. Fresh published apphost only.
"""
import argparse,base64,copy,hashlib,importlib.metadata,io,json,math,os,pathlib,platform,posixpath,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter,ImageStat
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','ttf','java-classpath','retained-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir()
cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';ttf=pathlib.Path(a.ttf).resolve();assets=pathlib.Path(a.test_assets).resolve()
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};ns={'o':'http://www.ofdspec.org/2016'}
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'checks':[],'scope':'unshaped Latin/Han rich paragraph spans, explicit fonts/sizes/RGBA/spacing, measured common baselines/pagination; selected vector glyph Forms+invisible Unicode text; not complete Java layout/fonts/PDF/signing'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=90);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def metric(image,reference,threshold=128,required=True):
 assert image.size==reference.size,(image.size,reference.size)
 aa=image.convert('L').point(lambda v:255 if v<threshold else 0);bb=reference.convert('L').point(lambda v:255 if v<threshold else 0);inter=sum(v>0 for v in ImageChops.darker(aa,bb).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(aa,bb).get_flattened_data());assert union
 outside=sum(v>0 for v in ImageChops.subtract(aa,bb.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(bb,aa.filter(ImageFilter.MaxFilter(3))).get_flattened_data());mae=sum(ImageStat.Stat(ImageChops.difference(image.convert('RGB'),reference.convert('RGB'))).mean)/3
 result={'threshold':threshold,'iou':inter/union,'outsideOnePixelFraction':outside/union,'rgbMeanAbsoluteError':mae};result['passed']=result['iou']>=.95 and result['outsideOnePixelFraction']<.005
 if required:assert result['passed'],result
 return result
def read(path):
 def resolve(base,value):return posixpath.normpath(value.lstrip('/')if value.startswith('/')else posixpath.join(base,value))
 with zipfile.ZipFile(path)as z:
  doc=ET.fromstring(z.read('Doc_0/Document.xml'));pages=[ET.fromstring(z.read(resolve('Doc_0',e.attrib['BaseLoc'])))for e in doc.findall('o:Pages/o:Page',ns)];fonts={}
  for loc in doc.findall('o:CommonData/o:PublicRes',ns)+doc.findall('o:CommonData/o:DocumentRes',ns):
   name=resolve('Doc_0',loc.text);res=ET.fromstring(z.read(name));directory=resolve(posixpath.dirname(name),res.attrib.get('BaseLoc',''))
   for e in res.findall('.//o:Font',ns):fonts[e.attrib['ID']]=z.read(resolve(directory,e.find('o:FontFile',ns).text))
 return pages,fonts
def prose(width):
 spans=[{'text':'这是一段用于验证自动排版的中文。','size':6,'color':[120,0,0]}, {'text':'程序根据字体的实际宽度决定换行，并在页面剩余高度不足时继续到下一页。'}, {'text':'AV office ABC','font':2,'size':5,'letterSpacing':.2,'color':[0,50,180,191]}, {'text':'改变纸张宽度以后，行数和页数应该随之变化，文字不能丢失。','size':3.5,'color':[0,90,0]}]
 return {'page':{'width':width,'height':100,'left':8,'top':8,'right':8,'bottom':8},'paragraphs':[{'style':{'font':1,'firstLineIndent':6,'orphanLines':2,'widowLines':2},'spans':copy.deepcopy(spans)}for _ in range(8)]}
def audit(label,data):
 pages,fonts=read(work/(label+'.ofd'));assert sorted(hashlib.sha256(v).hexdigest()for v in fonts.values())==sorted(hashlib.sha256(p.read_bytes()).hexdigest()for p in [font,ttf]);tables={fid:TTFont(io.BytesIO(b))for fid,b in fonts.items()};font_paths={}
 for fid,b in fonts.items():font_paths[fid]=work/f'{label}-font-{fid}.bin';font_paths[fid].write_bytes(b)
 expected=[(ch,str(s.get('font',paragraph['style']['font'])),s.get('size',4.5),s.get('color',[0,0,0,255]),s.get('letterSpacing',0))for paragraph in data['paragraphs']for s in paragraph['spans']for ch in s['text']];actual=[];positions=[];groups={}
 for i,page in enumerate(pages):
  for node in page.findall('.//o:TextObject',ns):
   fid=node.attrib['Font'];size=float(node.attrib['Size']);b=list(map(float,node.attrib['Boundary'].split()));code=node.find('o:TextCode',ns);value=code.text or'';x=b[0]+float(code.attrib.get('X',0));baseline=b[1]+float(code.attrib.get('Y',0));c=node.find('o:FillColor',ns);color=list(map(int,c.attrib['Value'].split()))+[int(c.attrib.get('Alpha',255))]if c is not None else[0,0,0,255]
   assert b[0]>=8 and b[1]>=8 and b[1]+b[3]<=92+1e-8;positions.append({'page':i+1,'x':x,'baseline':baseline});key=(i,b[1],b[3]);groups.setdefault(key,[]).append(baseline)
   tt=tables[fid];upm=tt['head'].unitsPerEm;cmap=tt.getBestCmap();dx=list(map(float,code.attrib.get('DeltaX','').split()));assert len(dx)==max(0,len(value)-1)
   for j,ch in enumerate(value):
    e=expected[len(actual)];wanted_color=e[3]+([255]if len(e[3])==3 else[]);assert(ch,fid,size,color)==(e[0],e[1],e[2],wanted_color),(ch,fid,size,color,e);actual.append(e)
    if j<len(dx):assert abs(dx[j]-(tt['hmtx'][cmap[ord(ch)]][0]*size/upm+e[4]))<1e-8
 assert actual==expected;assert all(max(bs)-min(bs)<1e-9 for bs in groups.values());run(['convert-pdf',label+'.ofd',label+'.pdf']);pdf=PdfReader(work/(label+'.pdf'),strict=True);assert len(pdf.pages)==len(pages);assert''.join(''.join(p.extract_text().split())for p in pdf.pages)==''.join(e[0]for e in expected if not e[0].isspace())
 # Independently parsed graphics/text operators include Form save/restore operations.
 origins=[]
 def mul(m,c):
  aa,b,d,e,x,y=m;aaa,bb,dd,ee,xx,yy=c;return[aa*aaa+b*dd,aa*bb+b*ee,d*aaa+e*dd,d*bb+e*ee,x*aaa+y*dd+xx,x*bb+y*ee+yy]
 forms=set()
 for i,page in enumerate(pdf.pages):
  cm=[1,0,0,1,0,0];stack=[];tm=[1,0,0,1,0,0];seen=False;mode=0
  for v,op in page.get_contents().operations:
   if op==b'q':stack.append(cm[:])
   elif op==b'Q':cm=stack.pop()
   elif op==b'cm':cm=mul(list(map(float,v)),cm)
   elif op==b'Do':forms.add(str(v[0]));assert page['/Resources']['/XObject'][v[0]].get_object()['/Subtype']=='/Form'
   elif op==b'BT':seen=False
   elif op==b'Tm':tm=list(map(float,v))
   elif op==b'Tr':mode=int(v[0])
   elif op==b'TJ'and not seen:
    assert mode==3;seen=True;origins.append({'page':i+1,'x':(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,'baseline':100-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72})
 assert forms and len(origins)==len(positions);error=max(abs(x[k]-y[k])for x,y in zip(origins,positions)for k in['x','baseline']);assert error<1e-7 and all(x['page']==y['page']for x,y in zip(origins,positions))
 # Independent per-scalar FreeType at8x, actual serialized delta/alpha; no product outline code.
 width=data['page']['width'];reference=Image.new('RGB',(width*64,6400),'white');cache={}
 for node in pages[0].findall('.//o:TextObject',ns):
  fid=node.attrib['Font'];size=float(node.attrib['Size']);b=list(map(float,node.attrib['Boundary'].split()));code=node.find('o:TextCode',ns);x=b[0]+float(code.attrib['X']);baseline=b[1]+float(code.attrib['Y']);dx=list(map(float,code.attrib.get('DeltaX','').split()));c=node.find('o:FillColor',ns);rgb=tuple(map(int,c.attrib['Value'].split()))if c is not None else(0,0,0);alpha=int(c.attrib.get('Alpha',255))if c is not None else 255
  if(fid,size)not in cache:cache[(fid,size)]=ImageFont.truetype(str(font_paths[fid]),round(size*64),layout_engine=ImageFont.Layout.BASIC)
  for j,ch in enumerate(code.text or''):
   pf=cache[(fid,size)];box=pf.getbbox(ch,anchor='ls');left=math.floor(x*64+box[0])-2;top=math.floor(baseline*64+box[1])-2;right=math.ceil(x*64+box[2])+2;bottom=math.ceil(baseline*64+box[3])+2
   mask=Image.new('L',(right-left,bottom-top),0);ImageDraw.Draw(mask).text((x*64-left,baseline*64-top),ch,font=pf,fill=alpha,anchor='ls');reference.paste(rgb,(left,top,right,bottom),mask)
   if j<len(dx):x+=dx[j]
 reference=reference.resize((width*8,800),Image.Resampling.LANCZOS);reference.save(work/(label+'-freetype8x.png'));run(['render',label+'.ofd',1,width*8,800,label+'-native.png'])
 pixels={'native':metric(Image.open(work/(label+'-native.png')),reference)}
 for tool,key in[('pdftocairo','cairo'),('pdftoppm','splash')]:
  run(['/usr/bin/'+tool,'-f',1,'-l',1,'-scale-to-x',width*8,'-scale-to-y',800,'-png',label+'.pdf',label+'-'+key],native=False);pixels[key]=metric(Image.open(work/(label+'-'+key+'-1.png')),reference,required=key!='splash')
 return {'pages':len(pages),'lines':len(groups),'textObjects':len(positions),'glyphs':len(expected),'fontHashes':{fid:hashlib.sha256(b).hexdigest()for fid,b in fonts.items()},'commonBaselines':True,'allSourceStyleAndLetterSpacingVerified':True,'maximumPdfOriginErrorMm':error,'sharedForms':len(forms),'pixels':pixels}
try:
 versions={n:importlib.metadata.version(n)for n in ['fonttools','Pillow','pypdf']};assert versions=={'fonttools':'4.61.1','Pillow':'12.3.0','pypdf':'6.10.0'};report['testTools']=versions;cases=[]
 for label,width in[('rich-narrow',70),('rich-wide',120)]:
  data=prose(width);(work/(label+'.json')).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');run(['layout-rich',label+'.json',label+'.ofd',font,ttf]);cases.append(audit(label,data))
 assert cases[0]['pages']>cases[1]['pages']and cases[0]['lines']>cases[1]['lines'];report['rich']=cases
 # Old inputs and FreeType pixels are retained byte-for-byte: now Cairo1x must also pass all8.
 report['oldEightCairo1x']=[];retained=pathlib.Path(a.retained_dir)
 for label,count in[('narrow',5),('wide',3)]:
  width,height=Image.open(retained/f'{label}-1-freetype8x.png').size
  (work/('old-'+label+'.ofd')).write_bytes((retained/(label+'.ofd')).read_bytes());run(['convert-pdf','old-'+label+'.ofd','old-'+label+'.pdf']);run(['/usr/bin/pdftocairo','-scale-to-x',width,'-scale-to-y',height,'-png','old-'+label+'.pdf','old-'+label+'-cairo'],native=False)
  for i in range(1,count+1):
   ref=retained/f'{label}-{i}-freetype8x.png';report['oldEightCairo1x'].append({'case':label,'page':i,'retainedReferenceSha256':hashlib.sha256(ref.read_bytes()).hexdigest(),**metric(Image.open(work/f'old-{label}-cairo-{i}.png'),Image.open(ref))})
 source=assets/'native-text-clips.ofd';run(['render',source,1,800,600,'optimized-mask.png']);run(['convert-pdf',source,'optimized-mask.pdf']);run(['/usr/bin/pdftocairo','-scale-to-x',800,'-scale-to-y',600,'-png','optimized-mask.pdf','optimized-mask-cairo'],native=False);report['optimized800Mask']=metric(Image.open(work/'optimized-mask.png'),Image.open(work/'optimized-mask-cairo-1.png'),245)
 # All resource/Unicode references survive a real merge; no full-page raster output.
 run(['merge-ofd','merged-rich.ofd','rich-narrow.ofd','rich-wide.ofd']);run(['convert-pdf','merged-rich.ofd','merged-rich.pdf']);pdf=PdfReader(work/'merged-rich.pdf',strict=True);assert len(pdf.pages)==sum(c['pages']for c in cases)
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',work/'rich-narrow.ofd',work/'rich-wide.ofd',work/'merged-rich.ofd'],native=False);entries=[l.split('\t')for l in r.stdout.splitlines()if l.startswith('OK\t')];assert[int(e[2])for e in entries]==[cases[0]['pages'],cases[1]['pages'],sum(c['pages']for c in cases)]
 for label,entry in zip(['rich-narrow','rich-wide','merged-rich'],entries):pages,_=read(work/(label+'.ofd'));assert base64.b64decode(entry[3]).decode().replace('|','')==''.join(t.text or''for p in pages for t in p.findall('.//o:TextObject/o:TextCode',ns))
 report['javaReference']={'stdout':r.stdout,'scope':'pinned original reader exact text/pages/font resources; not Java page rendering'}
 bad=[{'paragraphs':[]},{'page':{'width':70,'height':100},'paragraphs':[{'style':{'font':1},'spans':[{'text':'A','bold':True}]}]}, {'paragraphs':[{'style':{'font':1},'spans':[{'text':'A','color':[1,2,3,256]}]}]}, {'paragraphs':[{'style':{'font':1},'spans':[{'text':'A','font':3}]}]}, {'paragraphs':[{'style':{'font':1},'spans':[{'text':'A\u0301'}]}]}]
 for i,data in enumerate(bad):(work/'bad.json').write_text(json.dumps(data));run(['layout-rich','bad.json','bad.ofd',font,ttf],1);assert not(work/'bad.ofd').exists()
 (work/'bad.json').write_text('{"paragraphs":[],"paragraphs":[]}');run(['layout-rich','bad.json','bad.ofd',font],1);assert not(work/'bad.ofd').exists()
 (work/'protected.ofd').write_bytes(b'protected');run(['layout-rich','rich-narrow.json','protected.ofd',font,ttf],1);assert(work/'protected.ofd').read_bytes()==b'protected'
 r=run(['render',assets/'raster-work-limit.ofd',1,513,513,'work-limit.png'],1);assert 'work limit'in r.stderr and not(work/'work-limit.png').exists()
 report['functionalChecksPassed']=True;report['unresolvedVisualDiagnostics']=[{'case':label,'renderer':'Splash1x','metric':case['pixels']['splash']}for label,case in zip(['rich-narrow','rich-wide'],cases)if not case['pixels']['splash']['passed']];report['passed']=not report['unresolvedVisualDiagnostics']
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'functionalChecksPassed':report['functionalChecksPassed'],'checks':len(report['checks']),'unresolvedVisualDiagnostics':report['unresolvedVisualDiagnostics'],'report':str(work/'acceptance.json')}))
if not report['passed']:raise SystemExit(1)
