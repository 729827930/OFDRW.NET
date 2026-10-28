#!/usr/bin/env python3
"""Owned CJK text replacement: published CLI, exact Unicode/metrics, independent
FreeType/Poppler/Java, strict failures and optional licensed public sample export.
"""
import argparse,base64,hashlib,io,json,os,pathlib,re,shutil,subprocess,zipfile,platform
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};ns={'o':'http://www.ofdspec.org/2016'};q='{'+ns['o']+'}';report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'scope':'single plain embedded-font Latin/Han TextCode replacement with remeasured advances and conservative fit; no shaping/fallback/reflow/redaction/signing/full parity'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def plan(ops,name='edited',source='source.ofd',expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','metadata':{'title':'OFDRW.NET public text-edit sample'},'operations':ops},ensure_ascii=False,indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',source],expected)
def logical(page):
 maps={}
 for name,font in page['/Resources']['/Font'].items():
  d={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',font.get_object()['/ToUnicode'].get_object().get_data(),re.S):
   for code,value in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):d[int(code,16)]=bytes.fromhex(value.decode()).decode('utf-16-be')
  maps[name]=d
 text=[];font=None;mode=0
 for v,op in page.get_contents().operations:
  if op==b'Tf':font=v[0]
  elif op==b'Tr':mode=int(v[0])
  elif op==b'TJ':
   assert mode==3;text.append(''.join(maps[font][c]for item in v[0]if not isinstance(item,(int,float))for c in(bytes(item)if isinstance(item,bytes)else item.original_bytes)))
 return''.join(text)
def metric(a,b):
 x=a.convert('L').point(lambda v:255 if v<128 else 0);y=b.convert('L').point(lambda v:255 if v<128 else 0);u=sum(v>0 for v in ImageChops.lighter(x,y).get_flattened_data());i=sum(v>0 for v in ImageChops.darker(x,y).get_flattened_data());outside=sum(v>0 for v in ImageChops.subtract(x,y.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(y,x.filter(ImageFilter.MaxFilter(3))).get_flattened_data());r={'grayThreshold':128,'iou':i/u,'outsideOnePixelFraction':outside/u};assert r['iou']>=.95 and r['outsideOnePixelFraction']<.005,r;return r
def origins(page):
 def then(m,n):
  a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
 current=(1,0,0,1,0,0);stack=[];out=[];tm=None;first=False;height=float(page.mediabox.height)*25.4/72
 for values,op in page.get_contents().operations:
  if op==b'q':stack.append(current)
  elif op==b'Q':current=stack.pop()
  elif op==b'cm':current=then(tuple(map(float,values)),current)
  elif op==b'BT':first=True
  elif op==b'Tm':tm=list(map(float,values))
  elif op==b'TJ'and first:
   x,y=tm[4:];a,b,c,d,e,f=current;out.append(((a*x+c*y+e)*25.4/72,height-(b*x+d*y+f)*25.4/72));first=False
 assert not stack;return out
try:
 (work/'source.ofd').write_bytes((pathlib.Path(a.test_assets)/'text-replacement-source.ofd').read_bytes());source=parts(work/'source.ofd');sourcehash=hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest();first=json.loads(run(['inspect-objects','source.ofd',1]).stdout)['Objects'];second=json.loads(run(['inspect-objects','source.ofd',2]).stdout)['Objects'];one=next(v['Id']for v in first if v['Kind']=='TextObject');ascii_id=next(v['Id']for v in second if v['Boundary']['Y']==12);han=next(v['Id']for v in second if v['Boundary']['Y']==35)
 ops=[{'action':'replace-text','page':1,'object':one,'text':'测试中文'},{'action':'set-appearance','page':1,'object':one,'fill':[130,30,70]},{'action':'replace-text','page':2,'object':ascii_id,'text':'NET'},{'action':'replace-text','page':2,'object':han,'text':'中文'},{'action':'rotate','page':2,'degrees':90}];plan(ops);run(['inspect','edited.ofd']);run(['convert-pdf','edited.ofd','edited.pdf']);out=parts(work/'edited.ofd');doc=ET.fromstring(out['Doc_0/Document.xml']);assert len(doc.findall('o:Pages/o:Page',ns))==2
 binaries={hashlib.sha256(v).hexdigest()for n,v in source.items()if not n.endswith('.xml')};assert binaries=={hashlib.sha256(v).hexdigest()for n,v in out.items()if n.startswith('Doc_0/Res/')};fontdata=next(v for n,v in source.items()if n.endswith('.otf'));tt=TTFont(io.BytesIO(fontdata));cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm
 for index,expected in [(0,['OFDRW.NET','测试中文']),(1,['OFDRW.NET','NET','中文'])]:
  pg=ET.fromstring(out[f'Doc_0/Pages/Page_{index}/Content.xml']);nodes=list(pg.iter(q+'TextObject'));assert[''.join(c.text or''for c in n.findall('o:TextCode',ns))for n in nodes]==expected
  for n in nodes[1:]:
   c=n.find('o:TextCode',ns);value=c.text or'';size=float(n.attrib['Size']);horizontal=float(n.attrib.get('HScale',1));deltas=list(map(float,c.attrib.get('DeltaX','').split()));wanted=[tt['hmtx'][cmap[ord(ch)]][0]*size/upm*horizontal for ch in value[:-1]];assert len(deltas)==len(wanted)and all(abs(x-y)<1e-12 for x,y in zip(deltas,wanted));assert c.attrib['X']=='2'and c.attrib['Y']=='9'and not n.findall('o:CGTransform',ns)and'DeltaY'not in c.attrib
 ids=[int(e.attrib['ID'])for n,b in out.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(ids)==len(set(ids))and max(ids)==int(doc.find('o:CommonData/o:MaxUnitID',ns).text);pdf=PdfReader(work/'edited.pdf',strict=True);assert len(pdf.pages)==2 and[logical(pg)for pg in pdf.pages]==['OFDRW.NET测试中文','OFDRW.NETNET中文'];assert'测试中文'in pdf.pages[0].extract_text()and'中文测试'not in''.join(pg.extract_text()for pg in pdf.pages);assert any(str(k).startswith('/OfdFontNotice')for k in pdf.metadata)
 expected_origins=[[(11,6),(12,21)],[(74,11),(59,12),(36,12)]];actual_origins=[origins(pg)for pg in pdf.pages];assert[list(map(len,actual_origins)),list(map(len,expected_origins))]==[[2,3],[2,3]];error=max(abs(a-b)for actual,expected in zip(actual_origins,expected_origins)for point,target in zip(actual,expected)for a,b in zip(point,target));assert error<1e-10,error;report['independentPdfBaselineOrigins']={'expectedMm':expected_origins,'actualMm':actual_origins,'maxErrorMm':error}
 images={}
 for page,w,h in[(1,800,640),(2,640,800)]:
  run(['render','edited.ofd',page,w,h,f'edited-{page}-native.png']);images[(page,'native')]=Image.open(work/f'edited-{page}-native.png').convert('RGB')
  for tool in ['pdftocairo','pdftoppm']:
   run(['/usr/bin/'+tool,'-f',page,'-l',page,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,'edited.pdf',f'edited-{page}-{tool}'],native=False);images[(page,tool)]=Image.open(work/f'edited-{page}-{tool}.png').convert('RGB')
 # Independent FreeType uses the exact original licensed font, own scalar hmtx
 # advance positions and an8x BOX reduction, without the managed outline decoder.
 (work/'font.otf').write_bytes(fontdata);ft=ImageFont.truetype(str(work/'font.otf'),384,layout_engine=ImageFont.Layout.BASIC);ref=Image.new('RGB',(6400,5120),'white');draw=ImageDraw.Draw(ref);cursor=12*64
 for ch in '测试中文':draw.text((cursor,21*64),ch,font=ft,fill=(130,30,70),anchor='ls');cursor+=tt['hmtx'][cmap[ord(ch)]][0]*6/upm*64
 reference=ref.resize((800,640),Image.Resampling.BOX);reference.save(work/'freetype-reference.png');roi=(80,96,720,192);report['newCjkPixels']={name:metric(images[(1,name)].crop(roi),reference.crop(roi))for name in ['native','pdftocairo','pdftoppm']}
 # Reproducibility is exact, including file metadata; no reference pixel rewrite.
 plan(ops,'repeat');assert(work/'repeat.ofd').read_bytes()==(work/'edited.ofd').read_bytes();plan([{'action':'replace-text','page':1,'object':one,'text':''}],'empty');run(['convert-pdf','empty.ofd','empty.pdf']);assert logical(PdfReader(work/'empty.pdf',strict=True).pages[0])=='OFDRW.NET'
 for value in ['ｶ','ﾡ','ｶﾞ','ﾾ','a\u0301','\u0627','\u202e','\n','😀','文'*4097]:
  plan([{'action':'replace-text','page':1,'object':one,'text':value}],'bad',expected=1);assert not(work/'bad.ofd').exists()
 for fields in [{'text':None},{'text':123},{'text':'中文','wrap':True},{'text':'文'*20}]:
  plan([{'action':'replace-text','page':1,'object':one,**fields}],'bad',expected=1);assert not(work/'bad.ofd').exists()
 plan([ops[0],{'action':'crop','page':1,'box':[30,0,70,80]}],'bad',expected=1);assert not(work/'bad.ofd').exists();plan([ops[0],{'action':'transform-object','page':1,'object':one,'matrix':[1,0,0,1,100,0]}],'bad',expected=1);assert not(work/'bad.ofd').exists();plan([{'action':'overlay','page':1,'source':1,'sourcePage':1},ops[0]],'bad',expected=1);assert not(work/'bad.ofd').exists();(work/'protected.ofd').write_bytes(b'protected');plan(ops,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'protected';assert sourcehash==hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest()
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'edited.ofd'],native=False);rows=[s.split('\t')for s in r.stdout.splitlines()if s.startswith('OK\t')];assert len(rows)==1 and int(rows[0][2])==2 and base64.b64decode(rows[0][3]).decode().replace('|','')=='OFDRW.NET测试中文OFDRW.NETNET中文';report['javaReference']={'stdout':r.stdout,'scope':'pinned original reader/font/ImageIO only, not full Java rendering'};report['measuredCmapHmtxHscaleAndUnicodeExact']=True;report['sourceAndFontImageBytesUnchanged']=True;report['passed']=True
 if a.export_samples:
  target=root/'samples/documents/text-edit';target.mkdir(parents=True,exist_ok=True)
  for source_name,name in [('source.ofd','source.ofd'),('edited.json','edit-plan.json'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/source_name,target/name)
  license_dir=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont';(target/'FONT-LICENSE.txt').write_text((license_dir/'COPYRIGHT.txt').read_text()+'\n'+(license_dir/'OFL.txt').read_text());manifest={'scope':'Self-generated public project sample, no personal or business data. MIT code/owned geometry and RGBpixels; unchanged embedded renamed OFL font. PDF has visible glyphForms+hiddenUnicode, no originalSFNTembedding claim.','fontSource':'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf','fontSHA256':hashlib.sha256(fontdata).hexdigest(),'generator':'tests/Ofdrw.Tests/SixteenthTests.cs Fixture +scripts/acceptance_text_edit.py','expectedPdfPages':2,'expectedLogicalText':['OFDRW.NET测试中文','OFDRW.NETNET中文'],'files':[{'path':f.name,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in [target/n for n in ['source.ofd','edit-plan.json','edited.ofd','edited.pdf','preview.png','FONT-LICENSE.txt']]]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');assert sum(f.stat().st_size for f in target.iterdir()if f.is_file())<512*1024;report['exportedPublicSamples']=str(target)
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
