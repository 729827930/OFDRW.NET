#!/usr/bin/env python3
"""RLE BMP: authored pixels, Pillow/JDK ImageIO, and fresh published CLI documents."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,shutil,subprocess,sys,zipfile
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();(w/'java').mkdir();assets=a.assets.resolve()/'rle-bmp';fixtures=root/'tests/Ofdrw.Tests/Fixtures/RleBmp';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not os.environ.get('DOTNET_CLI_HOME') or not Path(os.environ['DOTNET_CLI_HOME']).is_absolute():raise RuntimeError('Source scripts/dev-env.sh; certificate generation must be false and CLI Home absolute')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,functionalPassed=False,fixtures=[],pairs=[],calls=[],pdfPages=0,pdfImageUses=0,pillowVersion=pillow_version,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr)
def image(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def diff(x,y,label):
 assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0)
def drawn(stream,res,reader,depth=0):
 assert depth<16;out=[]
 for values,op in ContentStream(stream,reader).operations:
  if op!=b'Do':continue
  item=res['/XObject'][values[0]].get_object()
  if item.get('/Subtype')=='/Image':out.append(item)
  elif item.get('/Subtype')=='/Form':out+=drawn(item,item.get('/Resources',res),reader,depth+1)
 return out
def document(label,actual,control,dimensions):
 want={image(fixtures/f'{bits}-17-mixed.png').convert('RGB').tobytes()for bits in[4,8]}
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(dimensions)
  for page_no,(width,height)in enumerate(dimensions,1):
   page=reader.pages[page_no-1];assert '中文表单'in''.join(page.extract_text().split());r['pdfPages']+=1;items=drawn(page['/Contents'],page['/Resources'],reader);assert len(items)==1
   for im in items:assert(im['/Width'],im['/Height'],im['/BitsPerComponent'],im['/ColorSpace'])==(17,3,8,'/DeviceRGB')and im.get_data()in want;r['pdfImageUses']+=1
   prefix=w/f'{label}-{kind}-{page_no}';run(['render',ofd,page_no,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,page_no,2,prefix.with_suffix('.svg')]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page_no),'-l',str(page_no),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page_no in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:r['pairs'].append(diff(image(w/f'{label}-actual-{page_no}{suffix}'),image(w/f'{label}-control-{page_no}{suffix}'),f'{label}/{page_no}/{backend}'))
try:
 java=shutil.which('java')
 if not java:raise RuntimeError('Independent RLE probe requires an installed Java runtime with source-file launch support')
 rows=json.loads((fixtures/'cases.json').read_text());files=[fixtures/(row['name']+'.bmp')for row in rows];j=subprocess.run([java,str(root/'tests/reference/BmpCodecOracle.java'),str(w/'java'),*map(str,files)],capture_output=True,text=True,timeout=180);r['java']=dict(exit=j.returncode,stdout=j.stdout,stderr=j.stderr);assert j.returncode==0,(j.stdout,j.stderr)
 for no,row in enumerate(rows,1):
  name=row['name'];f=fixtures/(name+'.bmp');expected=image(fixtures/(name+'.png'));out=w/(name+'.png');run(['decode-bmp',f,out]);assert image(out).tobytes()==expected.tobytes()and image(out).size==expected.size
  try:pil=diff(image(f),expected,name+' Pillow')
  except (ValueError,OSError)as e:pil=dict(label=name+' Pillow',differentChannels=None,maxChannelError=None,tolerance=0,failed=True,error=type(e).__name__+': '+str(e))
  rgb=expected.convert('RGB').tobytes();java=(w/'java'/f'{no}.rgb').read_bytes();r['fixtures'].append(dict(name=name,managedAuthoredExact=True,pillow=pil,javaExact=java==rgb,inputSHA256=hashlib.sha256(f.read_bytes()).hexdigest()))
 target=w/'import.ofd';run(['convert-images',target,fixtures/'4-17-mixed.bmp',fixtures/'8-17-mixed.bmp'])
 with zipfile.ZipFile(target)as z:
  pngs=[image(io.BytesIO(z.read(n))).tobytes()for n in z.namelist()if n.endswith('.png')];assert sorted(pngs)==sorted(image(fixtures/f'{bits}-17-mixed.png').tobytes()for bits in[4,8])
 source=assets/'source.ofd';control=assets/'control.ofd';document('source',source,control,[(160,120)]*2)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)])
 for kind,ofd in [('actual',source),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',ofd])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)])
 for src in sorted(assets.glob('bad-*.bmp')):
  out=w/(src.stem+'-out.png');run(['decode-bmp',src,out],1);assert not out.exists();out.write_bytes(b'preserve');run(['decode-bmp',src,out],1);assert out.read_bytes()==b'preserve'
 for command,args,suffix in [('convert-pdf',[],'.pdf'),('export-svg',[1,2],'.svg'),('render',[1,160,120],'.png')]:
  target=w/('bad-resource'+suffix);run([command,assets/'bad-resource.ofd',*args,target],1);assert not target.exists()
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(x['differentChannels']==0 for x in r['pairs'])and all(x['javaExact']and x['pillow']['differentChannels']==0 for x in r['fixtures'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],calls=len(r['calls']),pairs=len(r['pairs']),fixtures=len(r['fixtures']))))
raise SystemExit(0 if r['passed']else 1)
