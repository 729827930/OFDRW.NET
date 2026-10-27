#!/usr/bin/env python3
"""Published native stroke/clip and pagination-policy acceptance. All fixtures owned/OFL.
Cairo and Splash independently parse real PDF; original Java is test-only reader.
Old small-text gates remain in acceptance_raster.py, unchanged.
"""
import argparse,base64,hashlib,importlib.metadata,json,os,pathlib,platform,shutil,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter,ImageStat
from pypdf import PdfReader
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+name,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False)
empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';assets=pathlib.Path(a.test_assets).resolve()
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';ns={'o':'http://www.ofdspec.org/2016'};uri='{'+ns['o']+'}'
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'checks':[],'pages':[],'scope':'positive nonzero pens, caps/joins/positive dashes; path/text clip Area union and group intersection; managed pagination policies. Not full OFD/complex shaping.'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=90)
 report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
 assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def metric(image,reference,threshold=245,max_mae=2):
 image=image.convert('RGB');reference=reference.convert('RGB');assert image.size==reference.size
 # These fixtures include translucent blue/green whose solid interiors are >128.
 # Use visible-ink245 here; the historical small-text gate stays gray<128 unchanged.
 aa=image.convert('L').point(lambda v:255 if v<threshold else 0);bb=reference.convert('L').point(lambda v:255 if v<threshold else 0)
 inter=sum(v>0 for v in ImageChops.darker(aa,bb).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(aa,bb).get_flattened_data());assert union
 outside=sum(v>0 for v in ImageChops.subtract(aa,bb.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(bb,aa.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
 mae=sum(ImageStat.Stat(ImageChops.difference(image,reference)).mean)/3
 return {'maskGrayThreshold':threshold,'iou':inter/union,'outsideOnePixelFraction':outside/union,'rgbMeanAbsoluteError':mae,'maeGate':max_mae,'passed':inter/union>=.95 and outside/union<.005 and(max_mae is None or mae<max_mae)}
def read(path):
 with zipfile.ZipFile(path)as z:
  doc=ET.fromstring(z.read('Doc_0/Document.xml'));pages=[ET.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in doc.findall('o:Pages/o:Page',ns)]
 return pages
def text(pages):return ''.join(t.text or''for page in pages for t in page.findall('.//o:TextObject/o:TextCode',ns))
def rewrite(source,target,mutate):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   data=z.read(name)
   if name.endswith('/Content.xml'):
    xml=ET.fromstring(data);mutate(xml);data=ET.tostring(xml)
   out.writestr(name,data)
def render(label,count,w=640,h=480):
 run(['convert-pdf',label+'.ofd',label+'.pdf']);pdf=PdfReader(work/(label+'.pdf'),strict=True);assert len(pdf.pages)==count
 run(['/usr/bin/pdftocairo','-scale-to-x',w,'-scale-to-y',h,'-png',label+'.pdf',label+'-cairo'],native=False)
 run(['/usr/bin/pdftoppm','-scale-to-x',w,'-scale-to-y',h,'-png',label+'.pdf',label+'-splash'],native=False)
 for i in range(1,count+1):
  run(['render',label+'.ofd',i,w,h,f'{label}-{i}-native.png']);native=Image.open(work/f'{label}-{i}-native.png');cairo=metric(native,Image.open(work/f'{label}-cairo-{i}.png'));splash=metric(native,Image.open(work/f'{label}-splash-{i}.png'))
  report['pages'].append({'case':label,'page':i,'cairo':cairo,'splashDiagnostic':splash});assert cairo['passed'],report['pages'][-1]
 return pdf
try:
 report['pythonTestTools']={name:importlib.metadata.version(name)for name in ['fonttools','Pillow','pypdf']}
 assert report['pythonTestTools']=={'fonttools':'4.61.1','Pillow':'12.3.0','pypdf':'6.10.0'},'Reaudit changed test-tool versions before use.'
 report['tools']={'pdftocairo':run(['/usr/bin/pdftocairo','-v'],native=False).stderr.strip(),'fonts':'retained renamed Noto CJK OFL subset','pdf':'independent pypdf strict parsing; Type3 outlines/Unicode, not original SFNT embedding'}
 for label in ['native-strokes','native-stroke-clips','native-text-clips','native-dash-budget']:shutil.copyfile(assets/(label+'.ofd'),work/(label+'.ofd'))
 for label,count in [('native-strokes',1),('native-stroke-clips',2),('native-text-clips',1)]:render(label,count)
 # Independently inspect serialized dash operators, including clip form streams.
 pdf=PdfReader(work/'native-strokes.pdf',strict=True);ops=pdf.pages[0].get_contents().operations;dashes=[v for v,op in ops if op==b'd'];assert any(len(v[0])==6 and abs(float(v[1])-12.3)<1e-9 for v in dashes)
 assert all(len(v[0])%2==0 and (not v[0]or 0<=float(v[1])<sum(map(float,v[0])))for v in dashes);report['canonicalDashOperatorsVerified']=True
 # Repeated input IDs, draw parameters and fonts must survive merge and re-export.
 run(['merge-ofd','merged.ofd','native-stroke-clips.ofd','native-text-clips.ofd']);merged=render('merged',3)
 for i,(label,page)in enumerate([('native-stroke-clips',1),('native-stroke-clips',2),('native-text-clips',1)],1):
  assert Image.open(work/f'merged-{i}-native.png').tobytes()==Image.open(work/f'{label}-{page}-native.png').tobytes()
  assert Image.open(work/f'merged-cairo-{i}.png').tobytes()==Image.open(work/f'{label}-cairo-{page}.png').tobytes()
 report['mergeSourcePixelsIdentical']=True
 tt=TTFont(font);cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm;reflows=[];java_files=['native-stroke-clips.ofd','native-text-clips.ofd','merged.ofd']
 source=(root/'samples/Ofdrw.Cli/Assets/layout-sample.txt').read_text().replace('\n',' ')*2;(work/'prose.txt').write_text(source)
 for label,width in [('policy-narrow',70),('policy-wide',120)]:
  run(['layout-text',font,'prose.txt',label+'.ofd',width,100,'--orphans',3,'--widows',3]);pages=read(work/(label+'.ofd'));assert text(pages)==source
  ls=[]
  for index,page in enumerate(pages):
   codes=page.findall('.//o:TextObject',ns);assert len(codes)>=3
   for item in codes:
    code=item.find('o:TextCode',ns);value=code.text or'';size=float(item.attrib['Size']);b=list(map(float,item.attrib['Boundary'].split()));deltas=list(map(float,code.attrib.get('DeltaX','').split()))
    assert len(deltas)==max(0,len(value)-1)and all(abs(v-tt['hmtx'][cmap[ord(c)]][0]*size/upm)<1e-8 for c,v in zip(value,deltas));assert b[1]>=8 and b[1]+b[3]<=92+1e-8;ls.append({'page':index+1,'text':value,'x':b[0]+float(code.attrib.get('X',0)),'baseline':b[1]+float(code.attrib.get('Y',0))})
  run(['convert-pdf',label+'.ofd',label+'.pdf']);pdf=PdfReader(work/(label+'.pdf'),strict=True);assert len(pdf.pages)==len(pages)
  assert ''.join(''.join(p.extract_text().split())for p in pdf.pages)==''.join(source.split())
  origins=[]
  def mul(m,c):
   aa,b,d,e,x,y=m;aaa,bb,dd,ee,xx,yy=c;return[aa*aaa+b*dd,aa*bb+b*ee,d*aaa+e*dd,d*bb+e*ee,x*aaa+y*dd+xx,x*bb+y*ee+yy]
  for index,page in enumerate(pdf.pages):
   cm=[1,0,0,1,0,0];stack=[];tm=[1,0,0,1,0,0];seen=False
   for values,op in page.get_contents().operations:
    if op==b'q':stack.append(cm[:])
    elif op==b'Q':cm=stack.pop()
    elif op==b'cm':cm=mul(list(map(float,values)),cm)
    elif op==b'BT':seen=False
    elif op==b'Tm':tm=list(map(float,values))
    elif op==b'TJ'and not seen:seen=True;origins.append({'page':index+1,'x':(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,'baseline':100-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72})
  assert len(origins)==len(ls);error=max(abs(o[k]-l[k])for o,l in zip(origins,ls)for k in ['x','baseline']);assert error<1e-7 and all(o['page']==l['page']for o,l in zip(origins,ls))
  run(['/usr/bin/pdftocairo','-f',1,'-l',1,'-scale-to-x',width*8,'-scale-to-y',800,'-png',label+'.pdf',label+'-cairo'],native=False)
  run(['render',label+'.ofd',1,width*8,800,label+'-native.png'])
  reference=Image.new('L',(width*64,6400),255);draw=ImageDraw.Draw(reference);pf=ImageFont.truetype(str(font),288,layout_engine=ImageFont.Layout.RAQM)
  for line in ls:
   if line['page']==1:draw.text((line['x']*64,line['baseline']*64),line['text'],font=pf,fill=0,anchor='ls',features=['-kern','-liga','-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk'])
  reference=reference.resize((width*8,800),Image.Resampling.LANCZOS);reference.save(work/(label+'-freetype8x.png'))
  run(['/usr/bin/pdftoppm','-f',1,'-l',1,'-scale-to-x',width*8,'-scale-to-y',800,'-png',label+'.pdf',label+'-splash'],native=False)
  run(['/usr/bin/pdftocairo','-f',1,'-l',1,'-scale-to-x',width*64,'-scale-to-y',6400,'-png',label+'.pdf',label+'-cairo8x'],native=False)
  high=Image.open(work/(label+'-cairo8x-1.png')).resize((width*8,800),Image.Resampling.LANCZOS);high.save(work/(label+'-cairo8x-downsampled.png'))
  pixels={key:metric(image,reference,128,None)for key,image in [('native',Image.open(work/(label+'-native.png'))),('splash',Image.open(work/(label+'-splash-1.png'))),('cairo8x',high),('cairo1xDiagnostic',Image.open(work/(label+'-cairo-1.png')))]}
  assert all(pixels[k]['passed']for k in ['native','splash','cairo8x','cairo1xDiagnostic']),pixels
  reflows.append({'widthMm':width,'pages':len(pages),'lines':len(ls),'allTextPreserved':True,'maximumPdfOriginErrorMm':error,'firstPageFreeType8x':pixels,'lowResolutionCairoNote':'Increment11 visible glyph Forms avoid low-resolution Type3 fractional-origin loss; current1x must pass the same FreeType gate. Historical increment10 below-gate reports remain unchanged.'});java_files.append(label+'.ofd')
 assert reflows[0]['pages']>reflows[1]['pages'];report['paginationReflow']=reflows
 policy='\n'.join(['中文测试 A']*9);assert all(ord(c)in cmap for c in policy if c!='\n');(work/'nine.txt').write_text(policy);run(['layout-text',font,'nine.txt','nine.ofd',70,44,'--orphans',3,'--widows',3]);pages=read(work/'nine.ofd');counts=[len(p.findall('.//o:TextObject',ns))for p in pages];assert counts==[3,3,3],counts;java_files.append('nine.ofd');report['nonGreedyNineLineFragments']=counts
 (work/'together.txt').write_text('中文\n中文\n中文\n\n中文\n中文');run(['layout-text',font,'together.txt','together.ofd',70,44,'--keep-together']);assert[len(p.findall('.//o:TextObject',ns))for p in read(work/'together.ofd')]==[3,2];java_files.append('together.ofd')
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',*[work/f for f in java_files]],native=False);entries=[l.split('\t')for l in r.stdout.splitlines()if l.startswith('OK\t')];assert len(entries)==len(java_files)
 for label,entry in zip(java_files,entries):
  pages=read(work/label);assert int(entry[2])==len(pages)and base64.b64decode(entry[3]).decode().replace('|','')==text(pages)
 report['originalJavaReader']={'stdout':r.stdout,'scope':'exact pages/literal TextObject text/font resource/ImageIO; new clip rendering independently checked with Cairo, not Java AWTMaker'}
 for flags in [['--keep-together'],['--orphans','0'],['--widows','1001'],['--widows'],['--keep-together','--keep-together'],['--unknown']]:
  r=run(['layout-text',font,'nine.txt','bad-policy.ofd',70,44,*flags],1);assert not(work/'bad-policy.ofd').exists()
 r=run(['render','native-dash-budget.ofd',1,100,75,'budget.png'],1);assert not(work/'budget.png').exists()and r.stderr.strip()in['Flattened page segment limit exceeded.','Page drawing work limit exceeded.']
 # Skip empty mask words; this exact formerly budget-refused scene now fits the
 # unchanged budget. Other dense/work/geometry fixtures must still fail explicitly.
 run(['render','native-text-clips.ofd',1,800,600,'dense-mask.png']);report['formerlyRefusedDenseMask800NowAccepted']=True
 for name,mutate in [('zero-dash',lambda x:x.find('.//o:PathObject',ns).set('DashPattern','0 3')),('hairline',lambda x:x.find('.//o:PathObject',ns).set('LineWidth','0')),('unknown-leaf',lambda x:x.find('.//o:AbbreviatedData',ns).set('Future','1'))]:
  rewrite(work/'native-strokes.ofd',work/(name+'.ofd'),mutate);r=run(['render',name+'.ofd',1,800,600,name+'.png'],1);assert 'Unsupported:'in r.stderr and not(work/(name+'.png')).exists()
 (work/'corrupt.ofd').write_bytes(b'bad zip');run(['render','corrupt.ofd',1,100,75,'corrupt.png'],1);assert not(work/'corrupt.png').exists()
 (work/'protected.png').write_bytes(b'protected');run(['render','native-strokes.ofd',1,800,600,'protected.png'],1);assert(work/'protected.png').read_bytes()==b'protected'
 report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'checks':len(report['checks']),'pages':len(report['pages']),'report':str(work/'acceptance.json')}))
