#!/usr/bin/env python3
"""Complete TIFF page-chain checks with Pillow, raw PDF pixels and CLI controls.
Original tolerances are zero. No SDK call, font download or browser interaction.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,importlib.metadata,json,os,struct,subprocess,sys
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Certificate generation must be false; source dev-env.sh and use an absolute CLI Home')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));fixtures=root/'tests/Ofdrw.Tests/Fixtures/TiffDocuments';assets=a.assets.resolve()/'tiff-documents'
sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
r=dict(passed=False,functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],frames=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n) for n in ['Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def image(p):
 with Image.open(p) as im:return im.convert('RGBA').copy()
def pdf_pixels(pdf,expected):
 reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(expected)
 for page,path in zip(reader.pages,expected):
  assert not (page.extract_text() or '').strip(),'Scan importer must not invent OCR text'
  # The PDF shares its image resource dictionary across pages. Count actual
  # Do invocations, not all declared/unused images returned by page.images.
  uses=[args[0] for args,op in page.get_contents().operations if op==b'Do'];assert len(uses)==1
  obj=page['/Resources']['/XObject'][uses[0]];control=image(path)
  assert obj['/Subtype']=='/Image' and obj['/ColorSpace']=='/DeviceRGB' and obj['/BitsPerComponent']==8 and '/SMask' not in obj
  assert (obj['/Width'],obj['/Height'])==control.size and obj.get_data()==control.convert('RGB').tobytes();r['pdfPages']+=1
 return reader

def document(label,actual,control,dimensions,expected):
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf]);pdf_pixels(pdf,expected)
  for page,(width,height) in enumerate(dimensions,1):
   prefix=w/f'{label}-{kind}-{page}';run(['render',ofd,page,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,page,2,prefix.with_suffix('.svg')]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:
   x=image(w/f'{label}-actual-{page}{suffix}');y=image(w/f'{label}-control-{page}{suffix}');assert x.size==y.size;d=[abs(a-b) for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{page}/{backend}',differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
try:
 for doc in json.loads((fixtures/'cases.json').read_text())['cases']:
  path=fixtures/(doc['name']+'.tif');controls=[fixtures/page['png'] for page in doc['pages']]
  with Image.open(path) as im:
   assert im.n_frames==3
   for i,(page,control) in enumerate(zip(doc['pages'],controls)):
    im.seek(i);actual=im.convert('RGBA');expected=image(control);assert actual.size==expected.size and actual.tobytes()==expected.tobytes();assert tuple(im.tag_v2[297])==(page['declaredPage'],3)
    r['frames'].append(dict(document=doc['name'],physicalPage=i+1,declaredPage=page['declaredPage'],pixelExact=True,width=actual.width,height=actual.height))
  output=w/(doc['name']+'.ofd');trace=json.loads(run(['convert-images',output,path,'--page',50,40,'--ppm',2,'--expand-tiff-pages']));assert trace['PageCount']==3 and trace['InputBytes']==path.stat().st_size
  assert [p['TiffPageNumber'] for p in trace['Pages']]==[1,2,3] and all(p['SourceInputIndex']==0 and p['InputFormat']=='TIFF' for p in trace['Pages'])
  run(['convert-pdf',output,w/(doc['name']+'.pdf')]);pdf_pixels(w/(doc['name']+'.pdf'),controls)
 # Failure in later IFD must leave caller output intact. Original/default path
 # refuses multi-page inputs rather than silently taking only their first page.
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel')
 run(['convert-images',sentinel,fixtures/'mixed.tif'],1);assert sentinel.read_bytes()==b'caller sentinel'
 run(['convert-images',sentinel,fixtures/'mixed.tif','--expand-tiff-pages','--expand-tiff-pages'],1);assert sentinel.read_bytes()==b'caller sentinel'
 raw=bytearray((fixtures/'mixed.tif').read_bytes());at=struct.unpack_from('<I',raw,4)[0];first=at
 while True:
  count=struct.unpack_from('<H',raw,at)[0];link=at+2+count*12;nxt=struct.unpack_from('<I',raw,link)[0]
  if not nxt:break
  at=nxt
 struct.pack_into('<I',raw,link,first);bad=w/'cycle.tif';bad.write_bytes(raw)
 run(['convert-images',sentinel,bad,'--expand-tiff-pages'],1);assert sentinel.read_bytes()==b'caller sentinel'
 bad=w/'truncated.tif';bad.write_bytes((fixtures/'mixed.tif').read_bytes()[:-1]);run(['convert-images',sentinel,bad,'--expand-tiff-pages'],1);assert sentinel.read_bytes()==b'caller sentinel'
 mixed=[fixtures/f'mixed-{i}.png' for i in range(1,4)];actual=assets/'source.ofd';control=assets/'control.ofd'
 document('source',actual,control,[(100,80)]*3,mixed)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=2,degrees=90),dict(action='duplicate',page=1,before=4)])))
 for kind,ofd in [('actual',actual),('control',control)]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(100,80),(80,100),(100,80),(100,80)],mixed+[mixed[0]])
 for kind,ofd in [('actual',actual),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',ofd,w/f'edited-{kind}.ofd'])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(100,80)]*3+[(100,80),(80,100),(100,80),(100,80)],mixed+mixed+[mixed[0]])
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(p['differentChannels']==0 for p in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],frames=len(r['frames']),calls=len(r['calls']),pairs=len(r['pairs']),pdfPages=r['pdfPages'])))
raise SystemExit(0 if r['passed'] else 1)
