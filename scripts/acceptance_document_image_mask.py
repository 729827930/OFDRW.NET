#!/usr/bin/env python3
"""Binary OFD ImageMask: independent PNG/PDF pixels and same-backend RGBA controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';r=dict(semanticPassed=False,strictPairsPassed=False,calls=[],pairs=[],pages=[],browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pair(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size;d=[abs(v-u)for v,u in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def compare(actual,control,pdf,pdfref,page,refpage,label,mmw,mmh):
 x=PdfReader(pdf,strict=True);y=PdfReader(pdfref,strict=True);text=lambda d,p:''.join(d.pages[p-1].extract_text().split());assert text(x,page)==text(y,refpage)and'中文表单'in text(x,page)
 for d,n in [(x,page),(y,refpage)]:
  box=d.pages[n-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
 width,height=mmw*2,mmh*2
 for path,n,kind in [(actual,page,'actual'),(control,refpage,'control')]:
  base=w/(label+'-'+kind);run(['render',path,n,width,height,base.with_suffix('.png')]);run(['export-svg',path,n,2,base.with_suffix('.svg')]);validate(base.with_suffix('.svg').read_bytes());render(base.with_suffix('.svg'),w/(label+'-'+kind+'-svg.png'))
 pair(w/(label+'-actual.png'),w/(label+'-control.png'),label+' Native');pair(w/(label+'-actual-svg.png'),w/(label+'-control-svg.png'),label+' RSVG');cairo(pdf,page,width,height,w/(label+'-actual-cairo'));cairo(pdfref,refpage,width,height,w/(label+'-control-cairo'));pair(w/(label+'-actual-cairo.png'),w/(label+'-control-cairo.png'),label+' Cairo');r['pages'].append(dict(label=label,unicode=text(x,page),physicalMM=[mmw,mmh]))

def rgba(path):
 with Image.open(path)as x:return x.convert('RGBA').tobytes()
def expected(raw,inverse=False):
 out=bytearray(raw)
 for y in range(8):
  for x in range(8):
   if ((x//2+y//2)%2!=0)^inverse:out[(y*8+x)*4:(y*8+x+1)*4]=bytes(4)
 return bytes(out)
def references(source):
 with zipfile.ZipFile(source)as z:
  refs=[];resources={};mask_bits=[]
  for name in z.namelist():
   if not name.endswith('.xml'):continue
   root=E.fromstring(z.read(name))
   if root.tag==q+'Res':
    for media in root.findall(q+'MultiMedias/'+q+'MultiMedia'):
     ident=media.attrib['ID'];assert ident not in resources;assert media.attrib['Type']=='Image';loc=media.find(q+'MediaFile').text;path='Doc_0/Res/'+loc.lstrip('./')if not loc.startswith('/')else loc.lstrip('/');resources[ident]=(name,path)
   for image in root.iter(q+'ImageObject'):
    if'ImageMask'in image.attrib:refs.append((image.attrib['ResourceID'],image.attrib['ImageMask']))
  assert refs and all(mask in resources and src in resources for src,mask in refs)
  for src,mask in set(refs):
   assert resources[src][0]==resources[mask][0]
   if 'Doc_0/Scoped.xml'in z.namelist():assert resources[src][0]=='Doc_0/Scoped.xml'
   raw=z.read(resources[mask][1]);mask_bits.append(raw[24]);assert raw[:8]==bytes([137,80,78,71,13,10,26,10])
  return dict(references=len(refs),uniquePairs=len(set(refs)),maskBitDepths=sorted(set(mask_bits)),allMaskTargetsDeclared=True)
def pdf_pixels(path):
 found=[];seen=set()
 def scan(resources):
  for ref in resources.get('/XObject',{}).values():
   obj=ref.get_object();ident=(getattr(ref,'idnum',None),getattr(ref,'generation',None))
   if ident in seen:continue
   seen.add(ident)
   if obj.get('/Subtype')=='/Form':scan(obj.get('/Resources',{}))
   elif obj.get('/Subtype')=='/Image'and obj.get('/ColorSpace')=='/DeviceRGB'and obj.get('/Width')==8 and obj.get('/Height')==8:
    rgb=obj.get_data();mask=obj['/SMask'].get_object().get_data();assert len(rgb)==192 and len(mask)==64;found.append(bytes(v for i in range(64)for v in [*rgb[i*3:i*3+3],mask[i]]))
 for page in PdfReader(path,strict=True).pages:scan(page['/Resources'])
 return set(found)
try:
 original=a.assets/'masked.ofd';control=a.assets/'rgba-control.ofd';raw=rgba(a.assets/'source.png');assert raw==bytes(v for y in range(8)for x in range(8)for v in [10+x*30,15+y*25,80,128 if(x+y)%3==0 else 255]);assert rgba(a.assets/'expected.png')==expected(raw);r['independentPngExpectedPassed']=True
 replacements={}
 for name in ['mask','mask-inverse']:
  old=(a.assets/(name+'.png')).read_bytes()
  with Image.open(io.BytesIO(old))as im:mono=im.convert('L').convert('1',dither=Image.Dither.NONE);out=io.BytesIO();mono.save(out,format='PNG');new=out.getvalue()
  assert new[24:26]==bytes([1,0]);replacements[hashlib.sha256(old).hexdigest()]=new;(w/(name+'-1bit.png')).write_bytes(new)
 source=w/'bilevel.ofd';changed=[]
 with zipfile.ZipFile(original)as z,zipfile.ZipFile(source,'x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   data=z.read(name);key=hashlib.sha256(data).hexdigest()
   if key in replacements:data=replacements[key];changed.append(name)
   out.writestr(name,data)
 assert len(changed)==2;r['originalReferences']=references(original);r['bilevelReferences']=references(source);assert r['bilevelReferences']['maskBitDepths']==[1];r['variantReplacedOnlyTwoMaskEncodings']=changed
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,path in [('actual',source),('control',control)]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',path]);run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',path])
 r['mergedReferences']=references(w/'merged-actual.ofd')
 for kind,path in [('source',source),('original',original),('control',control),('merged-actual',w/'merged-actual.ofd'),('merged-control',w/'merged-control.ofd')]:run(['convert-pdf',path,w/(kind+'.pdf')])
 for page in [1,2]:compare(source,control,w/'source.pdf',w/'control.pdf',page,page,'source-'+str(page),100,80)
 compare(original,control,w/'original.pdf',w/'control.pdf',1,1,'original-1',100,80)
 assert len(PdfReader(w/'merged-actual.pdf').pages)==5
 for page,(ww,hh)in enumerate([(80,100),(100,80),(80,100),(100,80),(100,80)],1):compare(w/'merged-actual.ofd',w/'merged-control.ofd',w/'merged-actual.pdf',w/'merged-control.pdf',page,page,'merged-'+str(page),ww,hh)
 with zipfile.ZipFile(source)as z:
  jpeg=[z.read(n)for n in z.namelist()if z.read(n)[:2]==b'\xff\xd8'];assert len(jpeg)==1
  with Image.open(io.BytesIO(jpeg[0]))as im:assert im.convert('RGBA').tobytes()==bytes([128,128,128,255])*64
 wanted={expected(raw),expected(raw,True),expected(bytes([128,128,128,255])*64)};assert wanted<=pdf_pixels(w/'source.pdf');r['rawPdfRGBAndSMaskChecks']=len(wanted)
 with Image.open(w/'source-1-actual.png')as im:
  expected_pixel=tuple((bg*(65025-128*173)+fg*128*173+32512)//65025 for fg,bg in zip([10,15,80],[30,60,90]));actual=im.convert('RGB').getpixel((23,43));assert actual==expected_pixel;assert im.convert('RGB').getpixel((35,43))==(30,60,90);r['independentNativeAlphaPixel']=dict(actual=actual,expected=expected_pixel,blackMaskBackgroundUnchanged=True)
 for mode in ['dimension','soft','substitution']:
  bad=w/(mode+'.ofd')
  with zipfile.ZipFile(source)as z,zipfile.ZipFile(bad,'x',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    data=z.read(name)
    if mode in ['dimension','soft']and name==changed[0]:
     mask=Image.new('RGBA',(1,1)if mode=='dimension'else(8,8),(127,127,127,255));buf=io.BytesIO();mask.save(buf,format='PNG');data=buf.getvalue()
    elif mode=='substitution'and name.endswith('.xml'):
     x=E.fromstring(data)
     for image in x.iter(q+'ImageObject'):
      if'ImageMask'in image.attrib:image.set('Substitution',image.attrib['ResourceID'])
     data=E.tostring(x,encoding='utf-8')
    out.writestr(name,data)
  for command in ['pdf','svg','native']:
   out=w/f'refused-{mode}-{command}.bin';args=['convert-pdf',bad,out]if command=='pdf'else['export-svg',bad,1,2,out]if command=='svg'else['render',bad,1,200,160,out];run(args,1);assert not out.exists()
 assert not list((w/'clean').iterdir());r.update(semanticPassed=True,strictPairsPassed=all(v['differentChannels']==0 for v in r['pairs']),scope='Explicit body/template/nestedComposite ImageMask only; PNG/JPEG plus same-size exact opaque bilevel PNG. Original RGBA8 and independent grayscale1 inputs;24 same-backend pairs at2ppm. No Java renderer parity, soft mask/Substitution/JBIG2/annotation mask support or whole-library visual pass. Structural merge preserves mask bytes/typed references, not full codec validation.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(semanticPassed=r['semanticPassed'],strictPairsPassed=r['strictPairsPassed'],calls=len(r['calls']),pairs=len(r['pairs']))))
if not r['semanticPassed']or not r['strictPairsPassed']:raise SystemExit(1)
