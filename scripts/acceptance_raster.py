#!/usr/bin/env python3
"""Independent small-text/arc acceptance at unchanged maskIoU>=.95/outside1px<.005.
Published apphost runs in a fresh CWD with empty PATH. FontTools, FreeType, Poppler,
pypdf are audited test-only tools; no install/download or Java product dependency.
Requires fixtures produced by the standalone suite, e.g. scripts/acceptance.py assets.
"""
import argparse,base64,copy,hashlib,importlib.metadata,io,json,math,os,pathlib,platform,subprocess,zipfile
import xml.etree.ElementTree as ET
from fontTools.ttLib import TTFont
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter,ImageStat
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,required=True)
p.add_argument('--retained-dir');p.add_argument('--ttf');p.add_argument('--java-classpath');a=p.parse_args()
root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);assets=pathlib.Path(a.test_assets).resolve();empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli'
env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'threshold':.95,'outsideOnePixelFractionLimit':.005,'checks':[],'pages':[],'scope':'unhinted supported CFF/glyf horizontal text,8x box raster, filled endpoint arcs; no complete OFD raster or complex shaping claim'}
ns={'o':'http://www.ofdspec.org/2016'};uri='{'+ns['o']+'}'
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,text=True,capture_output=True,timeout=90);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r

def metric(image,reference):
 aa=image.convert('L').point(lambda v:255 if v<128 else 0);bb=reference.convert('L').point(lambda v:255 if v<128 else 0);inter=sum(v>0 for v in ImageChops.darker(aa,bb).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(aa,bb).get_flattened_data());assert union
 outside=sum(v>0 for v in ImageChops.subtract(aa,bb.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(bb,aa.filter(ImageFilter.MaxFilter(3))).get_flattened_data());result={'iou':inter/union,'outsideOnePixelFraction':outside/union,'missingMaskPixels':sum(v>0 for v in ImageChops.subtract(bb,aa).get_flattened_data()),'extraMaskPixels':sum(v>0 for v in ImageChops.subtract(aa,bb).get_flattened_data()),'bounds':[aa.getbbox(),bb.getbbox()]};assert result['iou']>=.95 and result['outsideOnePixelFraction']<.005,result;return result

def read(path):
 with zipfile.ZipFile(path)as z:
  doc=ET.fromstring(z.read('Doc_0/Document.xml'));box=list(map(float,doc.find('o:CommonData/o:PageArea/o:PhysicalBox',ns).text.split()));pages=[ET.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in doc.findall('o:Pages/o:Page',ns)];res=ET.fromstring(z.read('Doc_0/PublicRes.xml'));font=res.find('.//o:FontFile',ns);data=z.read('Doc_0/Res/'+font.text)if font is not None else None
 return box,pages,data

def text_oracle(path,label):
 box,pages,data=read(path);assert box[0:2]==[0,0];w,h=round(box[2]*10),round(box[3]*10);font=work/(label+'.font');font.write_bytes(data);tt=TTFont(io.BytesIO(data));cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm;lines=[]
 for index,page in enumerate(pages):
  reference=Image.new('L',(w*8,h*8),255);draw=ImageDraw.Draw(reference)
  for text in page.findall('.//o:TextObject',ns):
   assert 'CTM'not in text.attrib and len(text.findall('o:TextCode',ns))==1
   bounds=list(map(float,text.attrib['Boundary'].split()));code=text.find('o:TextCode',ns);value=code.text or'';size=float(text.attrib['Size']);x=bounds[0]+float(code.attrib.get('X',0));y=bounds[1]+float(code.attrib.get('Y',0));dx=list(map(float,code.attrib.get('DeltaX','').split()));expected=[tt['hmtx'][cmap[ord(ch)]][0]*size/upm for ch in value[:-1]];assert len(dx)==len(expected)and all(abs(x-y)<1e-8 for x,y in zip(dx,expected))
   # Sizes chosen to be exact integral FreeType font sizes at8x; placement includes quarter-pixel phases.
   assert abs(size*80-round(size*80))<1e-8
   pf=ImageFont.truetype(str(font),round(size*80),layout_engine=ImageFont.Layout.RAQM);draw.text((x*80,y*80),value,font=pf,fill=0,anchor='ls',features=['-kern','-liga','-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk']);lines.append({'page':index+1,'text':value,'x':x,'baseline':y})
  reference=reference.resize((w,h),Image.Resampling.LANCZOS);reference.save(work/f'{label}-{index+1}-freetype8x.png')
  if a.retained_dir and label in ['narrow','wide']:
   old_reference=pathlib.Path(a.retained_dir)/f'{label}-{index+1}-freetype8x.png';old_image=Image.open(old_reference).convert('L');assert old_image.size==reference.size and old_image.tobytes()==reference.tobytes()
   report.setdefault('unchangedRetainedReferences',[]).append({'case':label,'page':index+1,'retainedPngSha256':hashlib.sha256(old_reference.read_bytes()).hexdigest(),'grayPixelsSha256':hashlib.sha256(reference.tobytes()).hexdigest()})
  run(['render',path,index+1,w,h,f'{label}-{index+1}-native.png']);native=Image.open(work/f'{label}-{index+1}-native.png');native_metric=metric(native,reference);report['pages'].append({'case':label,'page':index+1,'native':native_metric})
 run(['convert-pdf',path,label+'.pdf']);pdf=PdfReader(work/(label+'.pdf'),strict=True);assert len(pdf.pages)==len(pages)
 # Independent PDF content operator matrices locate each text object; not own reader or pypdf visitor matrices.
 origins=[]
 def mul(m,c):
  aa,b,d,e,x,y=m;aaa,bb,dd,ee,xx,yy=c;return[aa*aaa+b*dd,aa*bb+b*ee,d*aaa+e*dd,d*bb+e*ee,x*aaa+y*dd+xx,x*bb+y*ee+yy]
 for i,page in enumerate(pdf.pages):
  cm=[1,0,0,1,0,0];stack=[];tm=[1,0,0,1,0,0];seen=False
  for v,op in page.get_contents().operations:
   if op==b'q':stack.append(cm[:])
   elif op==b'Q':cm=stack.pop()
   elif op==b'cm':cm=mul(list(map(float,v)),cm)
   elif op==b'BT':seen=False
   elif op==b'Tm':tm=list(map(float,v))
   elif op==b'TJ'and not seen:seen=True;origins.append({'page':i+1,'x':(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,'baseline':box[3]-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72})
  actual=''.join(page.extract_text().split());expected=''.join(''.join(l['text'].split())for l in lines if l['page']==i+1);assert actual==expected,(actual,expected)
 assert len(origins)==len(lines)and all(origin['page']==line['page']for origin,line in zip(origins,lines));maxerror=max(abs(origin[k]-line[k])for origin,line in zip(origins,lines)for k in ['x','baseline']);assert maxerror<1e-7
 report.setdefault('positions',[]).append({'case':label,'lines':len(lines),'maximumOriginErrorMm':maxerror,'fontSha256':hashlib.sha256(data).hexdigest()})
 run(['/usr/bin/pdftoppm','-scale-to-x',w,'-scale-to-y',h,'-png',label+'.pdf',label+'-poppler'],native=False)
 for i in range(1,len(pages)+1):
  ref=Image.open(work/f'{label}-{i}-freetype8x.png');pdf_metric=metric(Image.open(work/f'{label}-poppler-{i}.png'),ref);next(r for r in report['pages']if r['case']==label and r['page']==i)['pdf']=pdf_metric
 return len(pages)
try:
 for n,v in [('fonttools','4.61.1'),('Pillow','12.3.0'),('pypdf','6.10.0')]:assert importlib.metadata.version(n)==v
 for name in ['narrow','wide','phases','arcs','work-limit']:(work/(name+'.ofd')).write_bytes((assets/('raster-'+name+'.ofd')).read_bytes())
 report['oracles']={'FontTools':'4.61.1 MIT','Pillow':'12.3.0 MIT-CMU plus retained FreeType notices','pypdf':'6.10.0 BSD3','Poppler':run(['/usr/bin/pdfinfo','-v'],native=False).stderr.strip(),'FreeType':'unchanged licensed font at8x, optional shaping disabled, Lanczos reference; native remains box average'}
 if a.retained_dir:
  retained=pathlib.Path(a.retained_dir);report['unchangedRetainedInputs']={}
  for name in ['narrow','wide']:
   data=(work/(name+'.ofd')).read_bytes();assert data==(retained/(name+'.ofd')).read_bytes();report['unchangedRetainedInputs'][name]=hashlib.sha256(data).hexdigest()
  report['originalFailure']=json.loads((retained/'eightfold-pixels-report.json').read_text());assert not report['originalFailure']['passed']and report['originalFailure']['threshold']==.95
 assert text_oracle(work/'narrow.ofd','narrow')==5;assert text_oracle(work/'wide.ofd','wide')==3;text_oracle(work/'phases.ofd','phases')
 if a.ttf:
  ttf=pathlib.Path(a.ttf);run(['create-measured',ttf,'ttf-original.ofd','AV officeé']);tt=TTFont(ttf);cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm
  with zipfile.ZipFile(work/'ttf-original.ofd')as z:parts={name:z.read(name)for name in z.namelist()}
  doc=ET.fromstring(parts['Doc_0/Document.xml']);doc.find('o:CommonData/o:PageArea/o:PhysicalBox',ns).text='0 0 100 60';doc.find('o:CommonData/o:MaxUnitID',ns).text='1000';parts['Doc_0/Document.xml']=ET.tostring(doc)
  page=ET.fromstring(parts['Doc_0/Pages/Page_0/Content.xml']);layer=page.find('o:Content/o:Layer',ns);original=copy.deepcopy(layer.find('o:TextObject',ns));layer.clear();layer.set('ID','2')
  for i in range(4):
   text=copy.deepcopy(original);text.attrib.update(ID=str(100+i),Boundary='0 0 100 60',Size='3.75');code=text.find('o:TextCode',ns);code.attrib.update(X=str(4+i*.025),Y=str(10.013+i*10.025),DeltaX=' '.join(str(tt['hmtx'][cmap[ord(c)]][0]*3.75/upm)for c in 'AV officeé'[:-1]));layer.append(text)
  parts['Doc_0/Pages/Page_0/Content.xml']=ET.tostring(page)
  with zipfile.ZipFile(work/'ttf.ofd','w',zipfile.ZIP_DEFLATED)as z:
   for name,data in parts.items():z.writestr(name,data)
  text_oracle(work/'ttf.ofd','ttf')
 # Arc oracle is independent analytic ellipse geometry sampled at8x, not our cubic conversion.
 run(['render','arcs.ofd',1,800,600,'arcs-native.png']);ref=Image.new('L',(800*8,600*8),255);pix=ref.load()
 for center,rx,ry,hole,angle in [((200,200),120,80,None,0),((520,320),120,160,(50,70),0),((200,460),120,60,None,35)]:
  cx,cy=center;radius=max(rx,ry);co=math.cos(math.radians(angle));si=math.sin(math.radians(angle))
  for y in range(max(0,int((cy-radius)*8)),min(600*8,int((cy+radius)*8))):
   for x in range(max(0,int((cx-radius)*8)),min(800*8,int((cx+radius)*8))):
    world_x=(x+.5)/8-cx;world_y=(y+.5)/8-cy;dx=world_x*co+world_y*si;dy=-world_x*si+world_y*co
    if (dx/rx)**2+(dy/ry)**2<1 and (hole is None or (dx/hole[0])**2+(dy/hole[1])**2>=1):pix[x,y]=0
 ref=ref.resize((800,600),Image.Resampling.BOX);ref.save(work/'arcs-analytic.png');native=Image.open(work/'arcs-native.png').convert('L');report['arcs']=metric(native,ref);difference=ImageChops.difference(native,ref);report['arcs']['meanAbsoluteGrayError']=ImageStat.Stat(difference).mean[0];report['arcs']['maximumGrayError']=difference.getextrema()[1];run(['convert-pdf','arcs.ofd','arcs.pdf']);assert len(PdfReader(work/'arcs.pdf',strict=True).pages)==1;run(['/usr/bin/pdftoppm','-scale-to-x',800,'-scale-to-y',600,'-png','arcs.pdf','arcs-poppler'],native=False);report['arcsPdf']=metric(Image.open(work/'arcs-poppler-1.png'),ref)
 if a.java_classpath:
  cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-cp',cp,'ReferenceRead',work/'narrow.ofd',work/'wide.ofd',work/'arcs.ofd'],native=False);entries=[line.split('\t')for line in r.stdout.splitlines()if line.startswith('OK\t')];assert[int(e[2])for e in entries]==[5,3,1]
  for label,entry in zip(['narrow','wide'],entries):
   _,pages,_=read(work/(label+'.ofd'));expected=''.join(t.text or''for page in pages for t in page.findall('.//o:TextCode',ns));assert base64.b64decode(entry[3]).decode().replace('|','')==expected
  report['javaReference']={'stdout':r.stdout,'scope':'pinned original reader exact literal text/pages/resources; not full Java renderer'}
 r=run(['render','work-limit.ofd',1,513,513,'budget.png'],1);assert 'work limit'in r.stderr and not(work/'budget.png').exists()
 (work/'protected.png').write_bytes(b'protected');run(['render','narrow.ofd',1,450,600,'protected.png'],1);assert(work/'protected.png').read_bytes()==b'protected'
 (work/'corrupt.ofd').write_bytes(b'not zip');run(['render','corrupt.ofd',1,450,600,'corrupt.png'],1);assert not(work/'corrupt.png').exists()
 run(['render','narrow.ofd',1,2000,2000,'oversized.png'],1);assert not(work/'oversized.png').exists()
 report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
