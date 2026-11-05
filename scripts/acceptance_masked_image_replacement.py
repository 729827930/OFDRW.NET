#!/usr/bin/env python3
"""Independent masked per-object patch, Pillow RGBA, pypdf streams and same-backend controls. No SDK/browser/network."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E,hashlib,importlib.metadata
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();assets=a.assets.resolve()/'masked-image-replacement'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
q='{http://www.ofdspec.org/2016}';report=dict(passed=False,calls=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
try:
 source=parts(assets/'source.ofd');actual=parts(assets/'updated.ofd');plan=json.loads((assets/'plan.json').read_text());selected=str(plan['operations'][0]['object']);replacement=(assets/'replacement.png').read_bytes()
 control=dict(source);host='Doc_0/Pages/Page_0/Content.xml';tree=E.fromstring(source[host]);obj=next(o for o in tree.iter(q+'ImageObject')if o.get('ID')==selected);oldid=obj.get('ResourceID');doc=E.fromstring(source['Doc_0/Document.xml']);maximum=doc.find(q+'CommonData/'+q+'MaxUnitID');newid=str(int(maximum.text)+1);maximum.text=newid;obj.set('ResourceID',newid)
 rp=next(n for n,b in source.items()if n.endswith('.xml')and any(e.get('ID')==oldid for e in E.fromstring(b).iter(q+'MultiMedia')));res=E.fromstring(source[rp]);group=res.find(q+'MultiMedias');new=E.SubElement(group,q+'MultiMedia',dict(ID=newid,Type='Image',Format='PNG'));E.SubElement(new,q+'MediaFile').text='/independent-replacement.png'
 control[host]=E.tostring(tree,encoding='utf-8',xml_declaration=True);control[rp]=E.tostring(res,encoding='utf-8',xml_declaration=True);control['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8',xml_declaration=True);control['independent-replacement.png']=replacement
 with zipfile.ZipFile(w/'control.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,data in control.items():z.writestr(n,data)
 # Expected resource use, independent of product resource-ID remapping.
 def image_payloads(parts,page):
  declarations={}
  import posixpath
  for n,b in parts.items():
   if n.endswith('.xml'):
    x=E.fromstring(b)
    if x.tag==q+'Res':
     base=posixpath.normpath(posixpath.join(posixpath.dirname(n),x.get('BaseLoc','.')))
     for m in x.iter(q+'MultiMedia'):
      f=m.find(q+'MediaFile').text;path=f[1:]if f.startswith('/')else posixpath.normpath(posixpath.join(base,f)).lstrip('/');declarations[m.get('ID')]=parts[path]
  return[declarations[o.get('ResourceID')]for o in E.fromstring(parts[f'Doc_0/Pages/Page_{page-1}/Content.xml']).iter(q+'ImageObject')]
 old=image_payloads(source,1)[0];assert image_payloads(actual,1)==[old,replacement,old];assert image_payloads(actual,2)==[old,old,old]
 report['independentPatch']=dict(scope='Exactly first direct host object; other direct uses, template and second page retain old bytes',newResourceId=newid,sourcePayloadUnmodified=True)
 with Image.open(assets/'replacement.png')as im:assert im.size==(2,2);assert list(im.convert('RGBA').getdata())==[(20,160,70,255),(240,70,10,180),(50,70,220,0),(80,20,160,255)]
 report['independentPatch']['rgbaPixelsVerified']=4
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
 inspected=json.loads(run(['inspect-objects',assets/'source.ofd',1]));assert len(inspected['Objects'])==3
 run(['edit-ofd',assets/'plan.json',w/'cli.ofd',assets/'source.ofd']);assert parts(w/'cli.ofd')==actual
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['edit-ofd',assets/'plan.json',sentinel,assets/'source.ofd'],1);assert sentinel.read_bytes()==b'caller sentinel'
 for name,op in [('wrong',dict(plan['operations'][0],object=999999)),('unknown',dict(plan['operations'][0],unknown=True)),('nonimage',dict(plan['operations'][0],object=inspected['Objects'][0]['Id']))]:
  op['file']=str(assets/'replacement.png');file=w/(name+'.json');file.write_text(json.dumps(dict(plan,operations=[op])));run(['edit-ofd',file,w/(name+'.ofd'),assets/'source.ofd'],1);assert not (w/(name+'.ofd')).exists()
 # Inspect the exact masked RGBA carried by the PDF, independently of our decoder.
 def images(obj,depth=0):
  assert depth<16
  if '/XObject' not in obj:return
  for ref in obj['/XObject'].values():
   value=ref.get_object()
   if value.get('/Subtype')=='/Image':yield value
   elif '/Resources'in value:yield from images(value['/Resources'],depth+1)
 with Image.open(assets/'replacement.png')as im:rgba=list(im.convert('RGBA').getdata())
 with Image.open(assets/'mask.png')as im:mask=list(im.convert('RGBA').getdata())
 expected=[pixel if gate==(255,255,255,255)else(0,0,0,0)for pixel,gate in zip(rgba,mask)]
 rgb=bytes(c for pixel in expected for c in pixel[:3]);alpha=bytes(pixel[3]for pixel in expected)
 jd=PdfReader(w/'actual.pdf',strict=True);found=set()
 for page in jd.pages:
  for im in images(page['/Resources']):
   if im.get('/Width')==2 and im.get('/Height')==2 and im.get_data()==rgb and '/SMask'in im and im['/SMask'].get_data()==alpha:found.add((im.indirect_reference.idnum,im.indirect_reference.generation))
 assert len(found)==1;report['independentMaskedPdfRgba']=dict(passed=True,pixels=4,uniqueMatchingImageObjects=len(found),note='Shared resource dictionaries can list the same indirect image on multiple pages; counted by PDF object identity, visual use separately checked by controls.')
 # Explicit policy admission, same-size bound and atomic CLI failure.
 for name,op in [('default',dict(plan['operations'][0])),('invalid-policy',dict(plan['operations'][0],mask='auto'))]:
  if name=='default':del op['mask']
  op['file']=str(assets/'replacement.png');f=w/(name+'.json');f.write_text(json.dumps(dict(plan,operations=[op])));out=w/(name+'.ofd');run(['edit-ofd',f,out,assets/'source.ofd'],1);assert not out.exists()
 small=w/'small.png';Image.new('RGBA',(1,1),(1,2,3,255)).save(small)
 f=w/'size.json';f.write_text(json.dumps(dict(plan,operations=[dict(plan['operations'][0],file=str(small))])));run(['edit-ofd',f,w/'size.ofd',assets/'source.ofd'],1);assert not(w/'size.ofd').exists()
 # Pillow-authored same-size JPEG validates ordinary interoperability; source JPEG remains byte-exact in OFD.
 jpeg=w/'replacement.jpg';Image.new('RGB',(2,2),(20,160,70)).save(jpeg,quality=95,subsampling=0)
 f=w/'jpeg.json';f.write_text(json.dumps(dict(plan,operations=[dict(plan['operations'][0],file=str(jpeg))])));run(['edit-ofd',f,w/'jpeg.ofd',assets/'source.ofd']);assert image_payloads(parts(w/'jpeg.ofd'),1)==[old,jpeg.read_bytes(),old]
 run(['convert-pdf',w/'jpeg.ofd',w/'jpeg.pdf']);jd=PdfReader(w/'jpeg.pdf',strict=True);assert len(jd.pages)==2
 for page in jd.pages:assert ''.join((page.extract_text()or'').split())=='中文表单';report['pdfPages']+=1
 report['jpegOriginalPayloadPreservedInOfd']=True
 report['functionalPassed']=True;report['passed']=all(x['differentChannels']==0 for x in report['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in ['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
