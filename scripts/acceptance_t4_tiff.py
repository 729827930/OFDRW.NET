#!/usr/bin/env python3
"""Owned RLE/T4 TIFF workflow. Independent packed-byte/Pillow/PDF and same-renderer controls.
No browser, network or SDK. Runtime uses explicit publish directory and empty PATH.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image,features
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();fx=root/'tests/Ofdrw.Tests/Fixtures/T4Tiff';q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
r=dict(passed=False,functionalPassed=False,strictJavaPassed=False,calls=[],decoded=[],pairs=[],PDF=[],Pillow=Image.__version__,libTIFF=features.version('libtiff'),browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pair(x,y,label):
 with Image.open(x)as left,Image.open(y)as right:
  assert left.size==right.size;d=[abs(v-u)for v,u in zip(left.convert('RGBA').tobytes(),right.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def plan(name,data):
 path=w/(name+'.json');path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return path

def pages(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+v.attrib['BaseLoc']))for v in doc.findall(q+'Pages/'+q+'Page')]
def images(resources):
 for ref in resources.get('/XObject',{}).values():
  o=ref.get_object()
  if o.get('/Subtype')=='/Image':yield o
  elif o.get('/Subtype')=='/Form':yield from images(o.get('/Resources',{}))
def pdfcheck(label,required):
 d=PdfReader(w/(label+'.pdf'),strict=True);ps=pages(w/(label+'.ofd'));assert len(d.pages)==len(ps);count=0
 for page,node in zip(d.pages,ps):
  actual=''.join((page.extract_text()or'').split());expected=''.join(''.join(v.text or''for v in node.findall('.//'+q+'TextCode')).split());assert actual==expected and (not required or required in actual)
  for im in images(page['/Resources']):
   key=(int(im['/Width']),int(im['/Height']),hashlib.sha256(im.get_data()).hexdigest());assert key in rgba_keys,(label,key);assert im['/ColorSpace']=='/DeviceRGB'and'/SMask'not in im;count+=1
 assert count; r['PDF'].append(dict(label=label,pages=len(ps),imageObjects=count,rawRGBExact=True,orderedSourceUnicodeExact=True))
def controls(label,required='中文'):
 for suffix in ['', '-control']:
  run(['convert-pdf',w/(label+suffix+'.ofd'),w/(label+suffix+'.pdf')]);pdfcheck(label+suffix,required)
 ps=pages(w/(label+'.ofd'));assert len(ps)==len(pages(w/(label+'-control.ofd')))
 for i in range(1,len(ps)+1):
  stem=label+'-'+str(i)
  for suffix in ['', '-control']:
   base=w/(stem+suffix);ofd=w/(label+suffix+'.ofd');run(['render',ofd,i,200,160,base.with_suffix('.png')]);run(['export-svg',ofd,i,2,base.with_suffix('.svg')]);validate(base.with_suffix('.svg').read_bytes());render(base.with_suffix('.svg'),w/(stem+suffix+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','200','-scale-to-y','160',str(w/(label+suffix+'.pdf')),str(w/(stem+suffix+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
  for ext,name in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:pair(w/(stem+ext),w/(stem+'-control'+ext),stem+' '+name)
try:
 corpus=json.loads((fx/'cases.json').read_text());rgba_keys=set()
 classes=w/'java-classes';classes.mkdir()
 javac=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',str(classes),str(root/'tests/reference/TiffIsolatedImageIOReference.java')],capture_output=True,text=True,timeout=120)
 (w/'java-compile.log').write_text(javac.stdout+javac.stderr);assert javac.returncode==0
 jv=subprocess.run(['/usr/bin/java','-version'],capture_output=True,text=True,timeout=30);assert jv.returncode==0;(w/'java-version.txt').write_text(jv.stdout+jv.stderr)
 j=subprocess.run(['/usr/bin/java','-Xmx128m','-Djava.awt.headless=true','-cp',str(classes),'TiffIsolatedImageIOReference',*[str(fx/(v['name']+'.tif'))for v in corpus['cases']]],capture_output=True,text=True,timeout=180)
 (w/'java.stdout.jsonl').write_text(j.stdout);(w/'java.stderr.txt').write_text(j.stderr);r['Java']={'exit':j.returncode,'version':jv.stdout+jv.stderr,'cases':[]};assert j.returncode==0,j.stderr
 java={v['file']:v for v in map(json.loads,j.stdout.splitlines())};assert len(java)==len(corpus['cases'])
 mv=subprocess.run(['/usr/bin/convert','-version'],capture_output=True,text=True,timeout=30);assert mv.returncode==0;r['Magick']={'version':mv.stdout,'cases':[]}

 for v in corpus['cases']:
  path=fx/(v['name']+'.tif');assert hashlib.sha256(path.read_bytes()).hexdigest()==v['sha256'];raw=bytes.fromhex(v['packedHex']);width,height,photo=v['width'],v['height'],v['photo'];rb=(width+7)//8
  # Independent bitstring expansion: enumerate each row's MSB bit string, truncate pad bits.
  values=[]
  for y in range(height):
   bits=''.join(format(b,'08b')for b in raw[y*rb:(y+1)*rb])[:width]
   values.extend(int(bit)*255 if photo else(1-int(bit))*255 for bit in bits)
  expected=bytes(v for sample in values for v in [sample,sample,sample,255]);assert hashlib.sha256(expected).hexdigest()==v['rgbaSHA256']
  with Image.open(path)as image:image.load();assert image.convert('RGBA').tobytes()==expected
  jr=java[path.name];exact=jr['decoded']and bytes.fromhex(jr['rgbaHex'])==expected;r['Java']['cases'].append({'file':path.name,'decoded':jr['decoded'],'exact':exact,'tolerance':0,'error':jr.get('error'),'trace':jr.get('trace')})
  magick=subprocess.run(['/usr/bin/convert',str(path),'-depth','8','rgba:-'],capture_output=True,timeout=60);assert magick.returncode==0,magick.stderr
  magickExact=magick.stdout==expected;r['Magick']['cases'].append({'file':path.name,'exact':magickExact,'tolerance':0,'stderr':magick.stderr.decode()});assert magickExact,(path.name,'strict independent Magick RGBA')
  with Image.open(path.with_suffix('.png'))as image:assert image.convert('RGBA').tobytes()==expected
  run(['decode-tiff',path,w/(path.stem+'-decoded.png')])
  with Image.open(w/(path.stem+'-decoded.png'))as image:assert image.size==(width,height)and image.convert('RGBA').tobytes()==expected
  rgb=bytes(sample for value in values for sample in [value]*3);rgba_keys.add((width,height,hashlib.sha256(rgb).hexdigest()));r['decoded'].append(dict(file=path.name,packedMathExact=True,PillowExact=True,tolerance=0))
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 rows=[[{'text':'中文表单'},{'text':'OFD'}]]+[[{'text':'','content':[{'text':'中文 '+str(i),'after':1},{'image':{'resource':1,'width':27,'height':9},'after':1},{'text':'OFD'}]},{'text':'中文 OFD '*5}]for i in range(1,5)]
 data=dict(rows=rows,columnWeights=[1,1],style=dict(font=1,size=4),page=dict(width=100,height=80,left=6,top=6,right=6,bottom=6),padding=1,repeatHeader=True,info=dict(docId='owned-t4-205',title='中文传真兼容表单',creationDate='2026-11-05'))
 inp=plan('table',data)
 for name,image in [('source','main.tif'),('source-control','main.png')]:run(['layout-table',inp,w/(name+'.ofd'),font,'--image',fx/image]);run(['inspect',w/(name+'.ofd')])
 assert len(pages(w/'source.ofd'))>=2
 with zipfile.ZipFile(w/'source.ofd')as z:assert(fx/'main.tif').read_bytes()in[z.read(n)for n in z.namelist()if n.endswith('.tif')]
 controls('source')
 edit=plan('edit',dict(modificationDate='2026-11-05',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]))
 for suffix in ['', '-control']:run(['edit-ofd',edit,w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')]);run(['merge-ofd',w/('merged'+suffix+'.ofd'),w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')])
 controls('merged')
 inputs=['c2-o0-f2-p1-w17','c3-o0-f1-p0-w9','c3-o1-f2-p1-w17','c3-o5-f2-p0-w65','c4-o0-f2-p1-w17']
 for suffix,ext in [('', '.tif'),('-control','.png')]:run(['convert-images',w/('images'+suffix+'.ofd'),*[fx/(n+ext)for n in inputs],'--page',100,80,'--ppm',1])
 controls('images',required='')
 for bad in corpus['bad']:
  path=fx/bad['file'];assert hashlib.sha256(path.read_bytes()).hexdigest()==bad['sha256'];out=w/'bad.png';run(['decode-tiff',path,out],1);assert not out.exists()
 bad=fx/'bad-fill3.tif';run(['convert-images',w/'bad.ofd',bad],1);assert not(w/'bad.ofd').exists()
 sentinel=w/'sentinel.png';sentinel.write_bytes(b'owned sentinel');run(['decode-tiff',fx/'main.tif',sentinel],1);assert sentinel.read_bytes()==b'owned sentinel'
 # Unsupported resource carried by an otherwise valid container: output must fail atomically.
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(w/'bad-resource.ofd','x',zipfile.ZIP_DEFLATED)as dst:
  for n in z.namelist():dst.writestr(n,bad.read_bytes()if n.endswith('.tif')else z.read(n))
 for cmd,out in [(['convert-pdf',w/'bad-resource.ofd'],w/'bad.pdf'),(['render',w/'bad-resource.ofd',1,200,160],w/'bad.png')]:run([*cmd,out],1);assert not out.exists()
 assert all(v['differentChannels']==0 for v in r['pairs']);r['functionalPassed']=True;r['strictJavaPassed']=all(v['exact']for v in r['Java']['cases']);r['passed']=r['functionalPassed']and r['strictJavaPassed']
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],strictJavaPassed=r['strictJavaPassed'],decoded=len(r['decoded']),pairs=len(r['pairs']),calls=len(r['calls']))))

sys.exit(0 if r['passed']else 1)
