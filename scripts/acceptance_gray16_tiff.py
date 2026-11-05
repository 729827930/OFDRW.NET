#!/usr/bin/env python3
"""Independent libTIFF raw16 sample and independent formula, pypdf RGB/SMask/text and same-backend controls.
No product decoder used for expected values. No SDK, browser, network or deployment.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,os,sys,json,subprocess,zipfile,io,xml.etree.ElementTree as E,importlib.metadata
from PIL import Image,features
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();fixtures=root/'tests/Ofdrw.Tests/Fixtures/Gray16Tiff';assets=a.assets.resolve()/'gray16-tiff'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate;from gray16_reference import read_samples,rgba as reference_rgba,version as libtiff_version
q='{http://www.ofdspec.org/2016}';report=dict(passed=False,calls=[],pixels=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},pillowLinkedLibTiff=features.version('libtiff'),nativeLibTiff=libtiff_version(),wholeLibraryVisualPassed=False,java=[],pillow=[],referenceFailures=[])
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
try:
 m=json.loads((fixtures/'manifest.json').read_text())
 # Actual installed Java ImageIO, each file isolated so one unsupported predictor
 # does not suppress other evidence. Keep strict errors/differences as failures.
 classes=w/'java';classes.mkdir();v=subprocess.run(['java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',str(classes),str(root/'tests/reference/TiffImageIOReference.java')],capture_output=True,text=True,check=True)
 report['javaVersion']=subprocess.run(['java','-version'],capture_output=True,text=True,check=True).stderr.strip()
 for c in m['cases']:
  path=fixtures/(c['name']+'.tif');values=read_samples(path,7,5);assert values==c['samples'];expected,size=reference_rgba(values,7,5,c['photo'],c['orientation']);assert expected.hex()==c['rgba'];report['pixels'].append(dict(name=c['name'],libtiffSamplesExact=True,formulaExact=True,tolerance=0))
  try:
   with Image.open(path)as im:
    im.load();pv=list(im.getdata());ps=im.size;direct=im.convert('RGBA').tobytes()
   pr,_=reference_rgba(pv,ps[0],ps[1],c['photo']);assert ps==size and pr==expected
   diff=[abs(x-y)for x,y in zip(direct,expected)];report['pillow'].append(dict(name=c['name'],rawSampleDisplayFormulaExact=True,directRGBAEqual=direct==expected,differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),tolerance=0))
  except Exception as e:report['pillow'].append(dict(name=c['name'],error=str(e)));report['referenceFailures'].append(dict(tool='Pillow',name=c['name'],error=str(e)))
  v=subprocess.run(['java','-cp',str(classes),'TiffImageIOReference',str(path)],capture_output=True,text=True,timeout=60)
  if v.returncode:
   report['java'].append(dict(name=c['name'],exit=v.returncode,error=v.stderr));report['referenceFailures'].append(dict(tool='Java',name=c['name'],exit=v.returncode))
  else:
   jr=json.loads(v.stdout);actual=bytes.fromhex(jr['rgbaHex']);diff=[abs(x-y)for x,y in zip(actual,expected)];equal=(jr['width'],jr['height'])==size and actual==expected;report['java'].append(dict(name=c['name'],exit=0,strictEqual=equal,differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),tolerance=0,raw=jr))
   if not equal:report['referenceFailures'].append(dict(tool='Java',name=c['name'],strictEqual=False))
  out=w/(c['name']+'.ofd');run(['convert-images',out,path,'--page',80,60,'--ppm',2]);pngs=[b for n,b in parts(out).items()if n.endswith('.png')];assert len(pngs)==1
  with Image.open(io.BytesIO(pngs[0]))as im:assert im.size==size and im.convert('RGBA').tobytes()==expected
  report['pixels'][-1]['productImportedExact']=True
 # Exhaust all65536 values through independent native libTIFF and formula.
 sweep=read_samples(fixtures/'all-values.tif',256,256);assert sweep==list(range(65536));sweep_rgba,_=reference_rgba(sweep,256,256);assert sweep_rgba[::4]==(fixtures/'all-values.gray8').read_bytes();report['all65536IndependentExact']=True
 # Preserve both equal gray pages while allowing shared image resources in multipage conversion.
 run(['convert-images',w/'document.ofd',fixtures/'document.tif','--expand-tiff-pages','--page',80,60,'--ppm',2]);images=[Image.open(io.BytesIO(b)).convert('RGBA').tobytes()for n,b in parts(w/'document.ofd').items()if n.endswith('.png')];assert images==[bytes.fromhex(next(c['rgba']for c in m['cases']if c['name']=='pillow-raw'))];xmls=[E.fromstring(b)for n,b in parts(w/'document.ofd').items()if n.endswith('.xml')];assert sum(len(list(pages))for x in xmls for pages in x.iter(q+'Pages'))==2;refs=[n.get('ResourceID')for x in xmls for n in x.iter(q+'ImageObject')];assert len(refs)==2 and len(set(refs))==1
 for f in sorted(fixtures.glob('bad-*.tif')):
  out=w/(f.stem+'.ofd');run(['convert-images',out,f,'--expand-tiff-pages'],1);assert not out.exists()
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['convert-images',sentinel,fixtures/'document.tif','--expand-tiff-pages'],1);assert sentinel.read_bytes()==b'caller sentinel'
 run(['convert-images',w/'no-expand.ofd',fixtures/'document.tif'],1);assert not(w/'no-expand.ofd').exists()
 # Independently replace every embedded TIFF by libTIFF-sampled, independently transfer-mapped PNG; source resource IDs/geometry untouched.
 source=parts(assets/'source.ofd');control=dict(source);expected_images=[]
 for n,b in source.items():
  if n.endswith('.tif')or b[:4]in[b'II*\0',b'MM\0*']:
   path=w/('embedded-'+str(len(expected_images))+'.tif');path.write_bytes(b)
   import struct
   en='<'if b[:2]==b'II'else'>';offset=struct.unpack_from(en+'I',b,4)[0];count=struct.unpack_from(en+'H',b,offset)[0];tags={struct.unpack_from(en+'H',b,offset+2+12*k)[0]:struct.unpack_from(en+'H',b,offset+10+12*k)[0]for k in range(count)};photo=tags[262];orientation=tags.get(274,1)
   # MM/MinIsWhite is unsupported by this Pillow version: obtain metadata from
   # the known source binding below instead of using Pillow as a pixel fallback.
   raw,size=reference_rgba(read_samples(path,7,5),7,5,photo,orientation);im=Image.frombytes('RGBA',size,raw);expected_images.append((size,raw));buf=io.BytesIO();im.save(buf,format='PNG');control[n]=buf.getvalue()
 for n,b in source.items():
  if n.endswith('.xml'):
   x=E.fromstring(b);changed=False
   for media in x.iter(q+'MultiMedia'):
    if media.get('Format')in['TIFF','TIF']:media.set('Format','PNG');changed=True
   if changed:control[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 assert len(expected_images)==2
 with zipfile.ZipFile(w/'control.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,b in control.items():z.writestr(n,b)
 def pdf_images(resources):
  for ref in resources.get('/XObject',{}).values():
   obj=ref.get_object()
   if obj.get('/Subtype')=='/Image':yield obj
   elif '/Resources'in obj:yield from pdf_images(obj['/Resources'])
 def pages(name,path,sizes):
  out=w/(name+'.pdf');run(['convert-pdf',path,out]);doc=PdfReader(out,strict=True);assert len(doc.pages)==len(sizes)
  seen=set()
  for i,(width,height)in enumerate(sizes,1):
   page=doc.pages[i-1];assert ''.join((page.extract_text()or'').split())=='中文表单';report['pdfPages']+=1
   for im in pdf_images(page['/Resources']):
    found=[]
    for k,(size,rgba)in enumerate(expected_images):
     if(im['/Width'],im['/Height'])==size and im.get_data()==bytes(v for j,v in enumerate(rgba)if j%4!=3)and '/SMask'not in im:found.append(k)
    assert found;seen.update(found)
   run(['render',path,i,width,height,w/f'{name}-{i}.png']);run(['export-svg',path,i,2,w/f'{name}-{i}.svg']);validate((w/f'{name}-{i}.svg').read_bytes());render(w/f'{name}-{i}.svg',w/f'{name}-{i}-svg.png')
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x',str(width),'-scale-to-y',str(height),str(out),str(w/f'{name}-{i}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
  assert seen=={0,1}
 pages('actual',assets/'source.ofd',[(160,120)]*2);pages('control',w/'control.ofd',[(160,120)]*2);pages('edited',assets/'edited.ofd',[(120,160),(160,120)]);pages('merged',assets/'merged.ofd',[(120,160),(160,120)])
 for i in[1,2]:
  for suffix in['.png','-svg.png','-cairo.png']:
   for label,left,right in[(f'actual-control{i}',f'actual-{i}',f'control-{i}'),(f'merge{i}',f'merged-{i}',('edited-'if i==1 else'actual-')+str(i))]:
    with Image.open(w/(left+suffix))as im:ls=im.size;lb=im.convert('RGBA').tobytes()
    with Image.open(w/(right+suffix))as im:rs=im.size;rb=im.convert('RGBA').tobytes()
    assert ls==rs;diff=[abs(x-y)for x,y in zip(lb,rb)];report['pairs'].append(dict(label=label+suffix,differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),tolerance=0))
 report['functionalPassed']=True;report['productPassed']=all(p['differentChannels']==0 for p in report['pairs']);report['allReferenceComparisonsPassed']=not report['referenceFailures'] and all(p.get('directRGBAEqual',False)for p in report['pillow']);report['passed']=report['productPassed']and report['allReferenceComparisonsPassed'];assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
