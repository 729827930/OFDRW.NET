#!/usr/bin/env python3
"""Actual multi-TextCode edits with original-anchor/empty semantics and independent
font, PDF glyph-position, FreeType, renderer and Java-reader checks; test-only tools.
"""
import argparse,base64,hashlib,io,json,os,pathlib,re,shutil,subprocess,zipfile,platform
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};ns={'o':'http://www.ofdspec.org/2016'};q='{'+ns['o']+'}';report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'scope':'exact-count atomic multiTextCode content edits, original optional axes/anchors and draw order, scalar measured spacing; no paragraph reflow/addremove/vertical/shaping/signature parity'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def plan(ops,name='edited',expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','metadata':{'title':'OFDRW.NET multi-code sample'},'operations':ops},ensure_ascii=False,indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd','source.ofd'],expected)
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
def then(m,n):
 aa,bb,cc,dd,ee,ff=n;a,b,c,d,e,f=m;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def pdf_glyphs(page):
 fonts={}
 for name,font in page['/Resources']['/Font'].items():
  font=font.get_object();mapping={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',font['/ToUnicode'].get_object().get_data(),re.S):
   for code,value in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):mapping[int(code,16)]=bytes.fromhex(value.decode()).decode('utf-16-be')
  fonts[name]=(font,mapping)
 cm=(1,0,0,1,0,0);stack=[];tm=None;cursor=0;font_name=None;size=0;horizontal=1;mode=0;out=[];height=float(page.mediabox.height)*25.4/72
 for v,op in page.get_contents().operations:
  if op==b'q':stack.append(cm)
  elif op==b'Q':cm=stack.pop()
  elif op==b'cm':cm=then(tuple(map(float,v)),cm)
  elif op==b'Tf':font_name=v[0];size=float(v[1])
  elif op==b'Tz':horizontal=float(v[0])/100
  elif op==b'Tm':tm=tuple(map(float,v));cursor=0
  elif op==b'Tr':mode=int(v[0])
  elif op==b'TJ':
   assert mode==3;f,mapping=fonts[font_name]
   for item in v[0]:
    if isinstance(item,(int,float)):cursor-=float(item)*size*horizontal/1000;continue
    data=bytes(item)if isinstance(item,bytes)else item.original_bytes
    for code in data:
     px,py=point(cm,point(tm,(cursor,0)));out.append((mapping[code],px*25.4/72,height-py*25.4/72));cursor+=float(f['/Widths'][code-int(f['/FirstChar'])])*float(f['/FontMatrix'][0])*size*horizontal
 assert not stack;return out
try:
 (work/'source.ofd').write_bytes((pathlib.Path(a.test_assets)/'multicode-source.ofd').read_bytes());source=parts(work/'source.ofd');sourcehash=hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest();ids=[]
 for page in [1,2]:ids.append(next(v['Id']for v in json.loads(run(['inspect-objects','source.ofd',page]).stdout)['Objects']if v['Kind']=='TextObject'))
 values=[['测试中文','中文','NET','测试'],['中文','','NET','测试中文']];ops=[{'action':'replace-text-codes','page':page,'object':ids[page-1],'texts':values[page-1]}for page in [1,2]]+[{'action':'rotate','page':2,'degrees':90}];plan(ops);run(['inspect','edited.ofd']);run(['convert-pdf','edited.ofd','edited.pdf']);output=parts(work/'edited.ofd');fontdata=next(v for n,v in source.items()if n.endswith('.otf'));tt=TTFont(io.BytesIO(fontdata));cmap=tt.getBestCmap();upm=tt['head'].unitsPerEm;header=ET.fromstring(next(v for n,v in source.items()if'/Templates/'in n and n.endswith('Content.xml'))).find('.//o:TextObject',ns);expected=[]
 for page in [1,2]:
  pg=ET.fromstring(source[f'Doc_0/Pages/Page_{page-1}/Content.xml']);body=pg.find('.//o:TextObject',ns);outpg=ET.fromstring(output[f'Doc_0/Pages/Page_{page-1}/Content.xml']);target=next(e for e in outpg.iter(q+'TextObject')if float(e.attrib['Size'])==6);before=body.findall('o:TextCode',ns);after=target.findall('o:TextCode',ns);assert len(before)==len(after)==4
  for i,(old,new)in enumerate(zip(before,after)):
   assert(new.text or'')==values[page-1][i]and new.get('X')==old.get('X')and new.get('Y')==old.get('Y')and new.get('DeltaY')is None
   wanted=[tt['hmtx'][cmap[ord(c)]][0]*6/upm*float(body.get('HScale',1))for c in values[page-1][i][:-1]];actual=list(map(float,new.get('DeltaX','').split()));assert len(actual)==len(wanted)and all(abs(x-y)<1e-12 for x,y in zip(actual,wanted))
  glyphs=[]
  for element,texts in[(header,None),(body,values[page-1])]:
   bx,by,_,_=map(float,element.attrib['Boundary'].split());size=float(element.attrib['Size']);h=float(element.get('HScale',1));anchor_x=anchor_y=0
   for index,code in enumerate(element.findall('o:TextCode',ns)):
    if'X'in code.attrib:anchor_x=float(code.attrib['X'])
    if'Y'in code.attrib:anchor_y=float(code.attrib['Y'])
    text=(code.text or'')if texts is None else texts[index];cursor=anchor_x
    for ch in text:
     x,y=bx+cursor,by+anchor_y
     if page==2:x,y=80-y,x
     glyphs.append((ch,x,y));cursor+=tt['hmtx'][cmap[ord(ch)]][0]*size/upm*h
  expected.append(glyphs)
 pdf=PdfReader(work/'edited.pdf',strict=True);assert len(pdf.pages)==2;maximum=0
 for pg,wanted in zip(pdf.pages,expected):
  actual=pdf_glyphs(pg);assert len(actual)==len(wanted)and[ch for ch,_,_ in actual]==[ch for ch,_,_ in wanted]
  maximum=max(maximum,*[abs(a-b)for actual_point,expected_point in zip(actual,wanted)for a,b in zip(actual_point[1:],expected_point[1:])]);assert logical(pg)==''.join(v[0]for v in wanted)
 assert maximum<1e-9,maximum;report['independentGlyphOrigins']={'glyphs':sum(map(len,expected)),'maxErrorMm':maximum,'oracle':'original XML anchors + FontTools hmtx vs parsed Type3 widths/TJ/Tm/CTM; empty updates and previous anchor inheritance'}
 assert{hashlib.sha256(b).hexdigest()for n,b in source.items()if not n.endswith('.xml')}=={hashlib.sha256(b).hexdigest()for n,b in output.items()if n.startswith('Doc_0/Res/')};allids=[int(e.attrib['ID'])for n,b in output.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(allids)==len(set(allids));images={}
 for page,w,h in[(1,800,640),(2,640,800)]:
  run(['render','edited.ofd',page,w,h,f'edited-{page}-native.png']);images[(page,'native')]=Image.open(work/f'edited-{page}-native.png').convert('RGB')
  for tool in ['pdftocairo','pdftoppm']:
   run(['/usr/bin/'+tool,'-f',page,'-l',page,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,'edited.pdf',f'edited-{page}-{tool}'],native=False);images[(page,tool)]=Image.open(work/f'edited-{page}-{tool}.png').convert('RGB')
 (work/'font.otf').write_bytes(fontdata);ft=ImageFont.truetype(str(work/'font.otf'),384,layout_engine=ImageFont.Layout.BASIC);ref=Image.new('RGB',(6400,5120),'white');draw=ImageDraw.Draw(ref)
 for ch,x,y in expected[0][9:]:draw.text((x*64,y*64),ch,font=ft,fill=(0,0,0),anchor='ls')
 ref=ref.resize((800,640),Image.Resampling.BOX);ref.save(work/'freetype-reference.png');roi=(80,80,720,480);report['newMulticodePixels']={n:metric(images[(1,n)].crop(roi),ref.crop(roi))for n in ['native','pdftocairo','pdftoppm']}
 plan(ops,'repeat');assert(work/'repeat.ofd').read_bytes()==(work/'edited.ofd').read_bytes();plan([{'action':'replace-text-codes','page':1,'object':ids[0],'texts':['','','','']}],'empty');run(['convert-pdf','empty.ofd','empty.pdf']);assert logical(PdfReader(work/'empty.pdf',strict=True).pages[0])=='OFDRW.NET'
 invalid=[[],['中文'],['中文',None,'NET','测试'],['中文',1,'NET','测试'],['中文','测试','NET','ｶ'],['中文','测试','NET','a\u0301'],['中文','测试','NET','\u0627'],['中文','测试','NET','😀'],['文'*1025]*4,['']*257,['中文','测试','NET','文'*20]]
 for texts in invalid:
  plan([{'action':'replace-text-codes','page':1,'object':ids[0],'texts':texts}],'bad',1);assert not(work/'bad.ofd').exists()
 for operation in [{'action':'replace-text','page':1,'object':ids[0],'text':'中文'},{'action':'replace-text-codes','page':1,'object':ids[0],'texts':None},{'action':'replace-text-codes','page':1,'object':ids[0],'texts':values[0],'wrap':True}]:
  plan([operation],'bad',1);assert not(work/'bad.ofd').exists()
 for extra in [{'action':'crop','page':1,'box':[30,0,70,80]},{'action':'transform-object','page':1,'object':ids[0],'matrix':[1,0,0,1,100,0]}]:
  plan([ops[0],extra],'bad',1);assert not(work/'bad.ofd').exists()
 (work/'protected.ofd').write_bytes(b'protected');plan(ops,'protected',1);assert(work/'protected.ofd').read_bytes()==b'protected';assert sourcehash==hashlib.sha256((work/'source.ofd').read_bytes()).hexdigest();cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'edited.ofd'],native=False);rows=[s.split('\t')for s in r.stdout.splitlines()if s.startswith('OK\t')];assert len(rows)==1 and int(rows[0][2])==2 and base64.b64decode(rows[0][3]).decode().replace('|','')==''.join(logical(pg)for pg in pdf.pages);report['javaReader']={'stdout':r.stdout,'scope':'pinned original literal reader/font/ImageIO only; upstream converter missing-axis behavior differs from core contract'};report['passed']=True
 if a.export_samples:
  target=root/'samples/documents/text-edit'
  for src,dst in[('source.ofd','source.ofd'),('edited.json','edit-plan.json'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/src,target/dst)
  old=json.loads((target/'manifest.json').read_text());old.update({'scope':'Owned two-page multiTextCode sample; inherited X/Y and empty anchors, exact-count measured replacement; no personal data. Original font remains unchanged OFL, code/graphics MIT.','generator':'tests/Ofdrw.Tests/SeventeenthTests.cs Fixture +scripts/acceptance_multicode.py','expectedLogicalText':[logical(pg)for pg in pdf.pages]});old['files']=[{'path':name,'bytes':(target/name).stat().st_size,'sha256':hashlib.sha256((target/name).read_bytes()).hexdigest()}for name in ['source.ofd','edit-plan.json','edited.ofd','edited.pdf','preview.png','FONT-LICENSE.txt']];(target/'manifest.json').write_text(json.dumps(old,ensure_ascii=False,indent=2)+'\n');assert old['fontSHA256']==hashlib.sha256(fontdata).hexdigest()and sum(f.stat().st_size for f in target.iterdir()if f.is_file())<512*1024
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
