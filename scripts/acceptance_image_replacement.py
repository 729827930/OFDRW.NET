#!/usr/bin/env python3
"""Independent scoped Image/MediaFile patch, Pillow pixels, pypdf text and same-backend controls. No SDK/browser/network."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E,hashlib,importlib.metadata
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();assets=a.assets.resolve()/'image-replacement'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
q='{http://www.ofdspec.org/2016}';report=dict(passed=False,calls=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
try:
 source=parts(assets/'source.ofd');actual=parts(assets/'updated.ofd');binding=json.loads((assets/'binding.json').read_text());rp=binding['ResourcePart'];selected=str(binding['Image']);replacement=(assets/'replacement.png').read_bytes();before=E.fromstring(source[rp]);after=E.fromstring(actual[rp]);rows=before.findall(q+'MultiMedias/'+q+'MultiMedia');assert len(rows)==2
 control=dict(source);row=next(r for r in rows if r.get('ID')==selected);row.set('Format','PNG');row.find(q+'MediaFile').text='/independent-replacement.png';control[rp]=E.tostring(before,encoding='utf-8',xml_declaration=True);control['independent-replacement.png']=replacement
 with zipfile.ZipFile(w/'control.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,data in control.items():z.writestr(n,data)
 changed=[n for n in source if source[n]!=actual[n]];assert changed==[rp];assert actual[binding['Change']['DataPath']]==replacement and actual[binding['DataPath']]==source[binding['DataPath']]
 oldrows=E.fromstring(source[rp]).findall(q+'MultiMedias/'+q+'MultiMedia');newrows=after.findall(q+'MultiMedias/'+q+'MultiMedia')
 for old,new in zip(oldrows,newrows):
  if old.get('ID')!=selected:assert E.tostring(old)==E.tostring(new)
  else:assert old.attrib==new.attrib;assert new.find(q+'MediaFile').text=='/'+binding['Change']['DataPath']
 with Image.open(assets/'replacement.png')as im:assert im.size==(2,2);assert list(im.convert('RGBA').getdata())==[(20,160,70,255),(240,70,10,180),(50,70,220,0),(80,20,160,255)]
 report['independentPatch']=dict(onlyChangedOriginalPart=rp,oldSharedPayloadPreserved=True,otherDeclarationPreserved=True,rgbaPixelsVerified=4)
 def pages(name,path,sizes):
  pdf=w/(name+'.pdf');run(['convert-pdf',path,pdf]);doc=PdfReader(pdf,strict=True);assert len(doc.pages)==len(sizes)
  for i,(width,height)in enumerate(sizes,1):
   assert ''.join((doc.pages[i-1].extract_text()or'').split())=='中文表单';report['pdfPages']+=1
   run(['render',path,i,width,height,w/f'{name}-{i}.png']);run(['export-svg',path,i,2,w/f'{name}-{i}.svg']);validate((w/f'{name}-{i}.svg').read_bytes());render(w/f'{name}-{i}.svg',w/f'{name}-{i}-svg.png')
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/f'{name}-{i}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 pages('actual',assets/'updated.ofd',[(160,120)]*2);pages('control',w/'control.ofd',[(160,120)]*2);pages('edited',assets/'edited.ofd',[(120,160),(160,120)]);pages('merged',assets/'merged.ofd',[(120,160),(160,120)])
 def compare(label,x,y):
  with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
  with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
  assert sx==sy;diff=[abs(a-b)for a,b in zip(bx,by)];report['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0))
 for i in [1,2]:
  for suffix in ['.png','-svg.png','-cairo.png']:compare(f'actual-control{i}{suffix}',w/f'actual-{i}{suffix}',w/f'control-{i}{suffix}')
 for i,other in [(1,'edited'),(2,'actual')]:
  for suffix in ['.png','-svg.png','-cairo.png']:compare(f'merge{i}{suffix}',w/f'merged-{i}{suffix}',w/f'{other}-{i}{suffix}')
 inspected=json.loads(run(['inspect-image-bindings',assets/'source.ofd']));assert len(inspected['Images'])==2
 plan=dict(replacements=[dict(resourcePart=rp,image=int(selected),expectedDataPath=binding['DataPath'],file=str(assets/'replacement.png'))]);(w/'plan.json').write_text(json.dumps(plan));run(['replace-images',w/'plan.json',w/'cli.ofd',assets/'source.ofd']);assert parts(w/'cli.ofd')==actual
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['replace-images',w/'plan.json',sentinel,assets/'source.ofd'],1);assert sentinel.read_bytes()==b'caller sentinel'
 for name,value in [('wrong',dict(plan,replacements=[dict(plan['replacements'][0],expectedDataPath='wrong.png')])),('unknown',dict(plan,unknown=True)),('budget',dict(plan,maxInputBytes=1)),('duplicate',dict(plan,replacements=plan['replacements']*2))]:
  file=w/(name+'.json');file.write_text(json.dumps(value));run(['replace-images',file,w/(name+'.ofd'),assets/'source.ofd'],1);assert not (w/(name+'.ofd')).exists()
 # Independent Pillow-authored JPEG; verify original DCT payload stays unchanged in OFD/PDF.
 jpeg=w/'replacement.jpg';Image.new('RGB',(16,16),(20,160,70)).save(jpeg,quality=95,subsampling=0)
 jp=dict(replacements=[dict(plan['replacements'][0],file=str(jpeg))]);(w/'jpeg-plan.json').write_text(json.dumps(jp));jr=json.loads(run(['replace-images',w/'jpeg-plan.json',w/'jpeg.ofd',assets/'source.ofd']));assert jr['Changes'][0]['Format']=='JPEG';assert parts(w/'jpeg.ofd')[jr['Changes'][0]['DataPath']]==jpeg.read_bytes()
 run(['convert-pdf',w/'jpeg.ofd',w/'jpeg.pdf']);jd=PdfReader(w/'jpeg.pdf',strict=True);assert len(jd.pages)==2
 seen=False
 def images(obj,depth=0):
  assert depth<16
  if '/XObject' not in obj:return
  for ref in obj['/XObject'].values():
   value=ref.get_object()
   if value.get('/Subtype')=='/Image':yield value
   elif '/Resources'in value:yield from images(value['/Resources'],depth+1)
 for page in jd.pages:
  assert ''.join((page.extract_text()or'').split())=='中文表单';report['pdfPages']+=1
  for image in images(page['/Resources']):
   if image.get('/Filter')=='/DCTDecode' and image._data==jpeg.read_bytes():seen=True
 assert seen;report['jpegOriginalPayloadPreservedInPdf']=True
 report['functionalPassed']=True;report['passed']=all(x['differentChannels']==0 for x in report['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in ['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
