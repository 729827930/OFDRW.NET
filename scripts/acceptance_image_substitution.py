#!/usr/bin/env python3
"""Independent XML choice, raw PDF images, native/SVG/Cairo paired controls; no SDK/browser/network."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E,importlib.metadata
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();assets=a.assets.resolve()/'image-substitution';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';r=dict(passed=False,calls=[],pairs=[],pdfPages=0,pdfImages=[],versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,v in data.items():z.writestr(n,v)
def choose(data,mode):
 out=dict(data);count=0
 for n,b in data.items():
  if not n.endswith('.xml'):continue
  x=E.fromstring(b);changed=False
  for img in x.iter(q+'ImageObject'):
   if 'Substitution'not in img.attrib:continue
   if mode=='substitution':img.set('ResourceID',img.get('Substitution'))
   del img.attrib['Substitution'];count+=1;changed=True
  if changed:out[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 assert count>0;return out,count
def drawn(stream,res,reader,depth=0):
 assert depth<16;out=[]
 for values,op in ContentStream(stream,reader).operations:
  if op!=b'Do':continue
  obj=res['/XObject'][values[0]].get_object()
  if obj.get('/Subtype')=='/Image':out.append(obj)
  elif obj.get('/Subtype')=='/Form':out+=drawn(obj,obj.get('/Resources',res),reader,depth+1)
 return out
def document(label,path,mode,dimensions,flags):
 pdf=w/(label+'.pdf');run(['convert-pdf',path,pdf,*flags]);doc=PdfReader(pdf,strict=True);assert len(doc.pages)==len(dimensions)
 for i,(width,height)in enumerate(dimensions,1):
  page=doc.pages[i-1];assert ''.join((page.extract_text()or'').split())=='中文表单';r['pdfPages']+=1;images=drawn(page['/Contents'],page['/Resources'],doc);assert images
  for obj in images:
   assert(obj['/Width'],obj['/Height'],obj['/ColorSpace'],obj['/BitsPerComponent'])==((1,1,'/DeviceRGB',8)if mode=='primary'else(2,2,'/DeviceRGB',8))
   expected=bytes([220,20,40])if mode=='primary'else bytes([20,130,200,40,200,50,180,40,210,230,200,10]);assert obj.get_data()==expected
   if mode=='substitution':assert obj['/SMask'].get_object().get_data()==bytes([255,128,0,255])
  r['pdfImages'].append(dict(label=label,page=i,count=len(images),selectedRGBAndAlphaExact=True))
  prefix=w/f'{label}-{i}';run(['render',path,i,width,height,prefix.with_suffix('.png'),*flags]);run(['export-svg',path,i,2,prefix.with_suffix('.svg'),*flags]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
  v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
try:
 source=parts(assets/'source.ofd');r['independentControls']=[]
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[3]),dict(source=2,pages=[2])])) )
 for mode in ['primary','substitution']:
  control,count=choose(source,mode);cp=w/(mode+'-control.ofd');write(cp,control);r['independentControls'].append(dict(mode=mode,reboundObjects=count,allOtherXmlAttributesRetained=True,allBinaryPartsExact=True))
  for label,path,flags in [('source-'+mode,assets/'source.ofd',['--image-source',mode]),('control-'+mode,cp,[])]:document(label,path,mode,[(160,120)]*2,flags)
  run(['edit-ofd',assets/'edit.json',w/(mode+'-edited.ofd'),assets/'source.ofd']);run(['edit-ofd',assets/'edit.json',w/(mode+'-control-edited.ofd'),cp]);run(['merge-pages',plan,w/(mode+'-merged.ofd'),w/(mode+'-edited.ofd'),assets/'source.ofd']);run(['merge-pages',plan,w/(mode+'-control-merged.ofd'),w/(mode+'-control-edited.ofd'),cp])
  for label,path,flags in [('merged-'+mode,w/(mode+'-merged.ofd'),['--image-source',mode]),('merged-control-'+mode,w/(mode+'-control-merged.ofd'),[])]:document(label,path,mode,[(120,160),(160,120)],flags)
  for name,left,right in [('source','source-'+mode,'control-'+mode),('merged','merged-'+mode,'merged-control-'+mode)]:
   for i in [1,2]:
    for suffix in ['.png','-svg.png','-cairo.png']:
     with Image.open(w/f'{left}-{i}{suffix}')as im:x=im.convert('RGBA').copy()
     with Image.open(w/f'{right}-{i}{suffix}')as im:y=im.convert('RGBA').copy()
     assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{name}/{mode}/{i}/{suffix}',differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
 # Default refuses all three output paths, and caller-owned sentinels stay intact.
 for name,args in [('pdf',['convert-pdf',assets/'source.ofd']),('svg',['export-svg',assets/'source.ofd',1,2]),('png',['render',assets/'source.ofd',1,160,120])]:
  out=w/('refused.'+name);run([*args,out],1);assert not out.exists();out.write_bytes(b'caller sentinel');run([*args,out,'--image-source','substitution'],1);assert out.read_bytes()==b'caller sentinel'
 for extra in [['--image-source','unknown'],['--image-source'],['--image-source','primary','--image-source','substitution']]:
  out=w/('bad-option'+str(len(r['calls']))+'.pdf');run(['convert-pdf',assets/'source.ofd',out,*extra],1);assert not out.exists()
 # Missing selected alternate is an error, not a fallback; primary is only selected by explicit request.
 broken=dict(source)
 for n,b in source.items():
  if n.endswith('.xml'):
   x=E.fromstring(b)
   for img in x.iter(q+'ImageObject'):img.set('Substitution','999999')
   broken[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 bp=w/'missing.ofd';write(bp,broken);out=w/'missing.pdf';run(['convert-pdf',bp,out,'--image-source','substitution'],1);assert not out.exists()
 # A corrupt declared alternate must not fall back; explicit primary does not decode it.
 alternate=next(img.get('Substitution')for n,b in source.items()if n.endswith('.xml')for img in E.fromstring(b).iter(q+'ImageObject'))
 payload=None
 for n,b in source.items():
  if not n.endswith('.xml'):continue
  x=E.fromstring(b)
  if x.tag!=q+'Res':continue
  base=posixpath.normpath(posixpath.join(posixpath.dirname(n),x.get('BaseLoc','.')))
  for media in x.iter(q+'MultiMedia'):
   if media.get('ID')==alternate:
    name=media.find(q+'MediaFile').text;payload=name.lstrip('/')if name.startswith('/')else posixpath.normpath(posixpath.join(base,name)).lstrip('/')
 assert payload in source;corrupt=dict(source);corrupt[payload]=b'broken selected image';cp=w/'corrupt.ofd';write(cp,corrupt)
 out=w/'corrupt-alternate.pdf';run(['convert-pdf',cp,out,'--image-source','substitution'],1);assert not out.exists()
 run(['convert-pdf',cp,w/'corrupt-primary.pdf','--image-source','primary']);r['corruptAlternateNoFallback']=True;r['explicitPrimaryDoesNotDecodeAlternate']=True
 assert not list((w/'clean').iterdir());r['passed']=all(v['differentChannels']==0 for v in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
