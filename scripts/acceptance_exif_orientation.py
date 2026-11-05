#!/usr/bin/env python3
"""Explicit image-page JPEG orientation: independent Pillow transpose and published CLI.
Strict original JPEG arithmetic differences remain failures, separate from permutation/control gates.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,posixpath,struct,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image,ImageOps,__version__ as pillow_version
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],decoderPairs=[],permutationPairs=[],pairs=[],pillowVersion=pillow_version,browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def exif(raw,n,little=True,late=False,duplicate=False):
 endian='<'if little else'>';t=(b'II'if little else b'MM')+struct.pack(endian+'HIH',42,8,1)+struct.pack(endian+'HHIHHI',274,3,1,n,0,0);data=b'Exif\0\0'+t;app=b'\xff\xe1'+struct.pack('>H',len(data)+2)+data
 if duplicate:app+=app
 at=len(raw)-2 if late else 2
 return raw[:at]+app+raw[at:]
def image(raw):
 with Image.open(io.BytesIO(raw))as im:return im.convert('RGBA').copy()
def diff(x,y,label):
 if x.size!=y.size:return dict(label=label,dimensionsEqual=False,actualSize=list(x.size),referenceSize=list(y.size),differentChannels=None,maxChannelError=None,tolerance=0)
 d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,dimensionsEqual=True,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0)
def stored(path):
 with zipfile.ZipFile(path)as z:
  result=[]
  for n in z.namelist():
   if not n.endswith('.xml'):continue
   node=E.fromstring(z.read(n))
   if node.tag!=q+'Res':continue
   base=posixpath.normpath(posixpath.join(posixpath.dirname(n),node.get('BaseLoc','.')))
   for e in node.iter(q+'MultiMedia'):
    loc=e.find(q+'MediaFile').text;target=posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc));result.append((e.get('Format'),z.read(target)))
  assert len(result)==1;return result[0]
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:v=diff(aa.convert('RGBA'),bb.convert('RGBA'),label)
 report['pairs'].append(v);assert v['differentChannels']==0,v
try:
 gray=(r/'tests/Ofdrw.Tests/Fixtures/ExifOrientation/gray.jpg').read_bytes();sources=[]
 run(['decode-jpeg',r/'tests/Ofdrw.Tests/Fixtures/ExifOrientation/gray.jpg',w/'gray-managed.png']);managed=image((w/'gray-managed.png').read_bytes());operations={2:Image.Transpose.FLIP_LEFT_RIGHT,3:Image.Transpose.ROTATE_180,4:Image.Transpose.FLIP_TOP_BOTTOM,5:Image.Transpose.TRANSPOSE,6:Image.Transpose.ROTATE_270,7:Image.Transpose.TRANSVERSE,8:Image.Transpose.ROTATE_90}
 report['directGrayDecoder']=diff(managed,image(gray),'gray direct unchanged decoder')
 for n in range(1,9):
  raw=exif(gray,n,little=n%2==1,late=n==8);src=w/f'orientation-{n}.jpg';src.write_bytes(raw);sources.append(src);ofd=w/f'orientation-{n}.ofd';v=json.loads(run(['convert-images',ofd,src,'--page',40,30,'--ppm',1,'--apply-jpeg-exif-orientation']).stdout);assert v['ApplyJpegExifOrientation']and v['PageCount']==1;fmt,encoded=stored(ofd)
  with Image.open(src)as original:expected=ImageOps.exif_transpose(original).convert('RGBA')
  actual=image(encoded);row=diff(actual,expected,f'gray orientation{n}');report['decoderPairs'].append(row)
  if n!=1:
   permuted=managed.transpose(operations[n]);check=diff(actual,permuted,f'gray managed grid orientation{n} via Pillow transpose');report['permutationPairs'].append(check);assert check['differentChannels']==0,check;permuted.save(w/f'orientation-{n}-grid-control.png')
  assert [v['Pages'][0]['PixelWidth'],v['Pages'][0]['PixelHeight']]==list((9,17)if n>=5 else(17,9))
  if n==1:
   assert fmt=='JPEG'and encoded==raw and'AppliedExifOrientation'not in v['Pages'][0];plain=w/'orientation-1-default.ofd';run(['convert-images',plain,src,'--page',40,30,'--ppm',1]);assert plain.read_bytes()==ofd.read_bytes()
  else:assert fmt=='PNG'and v['Pages'][0]['AppliedExifOrientation']==n and v['Pages'][0]['InputEncodedSHA256'].lower()==hashlib.sha256(raw).hexdigest()
  expected.save(w/f'orientation-{n}-pillow.png');assert src.read_bytes()==raw
  if n==8:
   with Image.open(src)as original:report['lateApp1PillowObservation']=dict(version=pillow_version,orientationTag=original.getexif().get(274),encodedSize=list(original.size),scope='Tested Pillow ImageOps path did not discover this retained post-entropy APP1; strict size comparison remains false.')
 for n in [0,9]:
  src=w/f'bad-{n}.jpg';src.write_bytes(exif(gray,n));sources.append(src)
 repeated=w/'bad-duplicate.jpg';repeated.write_bytes(exif(gray,1,duplicate=True))
 for label,src,flag in [('default',sources[5],False),('zero',w/'bad-0.jpg',True),('nine',w/'bad-9.jpg',True),('duplicate',repeated,True)]:
  target=w/f'refused-{label}.ofd'
  for exists in [False,True]:
   if exists:target.write_bytes(b'preserved-target')
   run(['convert-images',target,src,*(['--apply-jpeg-exif-orientation']if flag else[])],1);assert target.read_bytes()==b'preserved-target'if exists else not target.exists()
 # Color JPEG is the unchanged frozen188 input; retain its arithmetic strict zero observation.
 color=(r/'samples/documents/canvas-rasters/color.jpg').read_bytes();color_src=w/'color-orientation-6.jpg';color_src.write_bytes(exif(color,6));run(['convert-images',w/'color.ofd',color_src,'--apply-jpeg-exif-orientation']);_,encoded=stored(w/'color.ofd');(w/'color-managed.png').write_bytes(encoded)
 run(['decode-jpeg',r/'samples/documents/canvas-rasters/color.jpg',w/'color-base-managed.png']);color_grid=image((w/'color-base-managed.png').read_bytes()).transpose(Image.Transpose.ROTATE_270);color_check=diff(image(encoded),color_grid,'frozen188 managed color grid orientation6 via Pillow transpose');report['permutationPairs'].append(color_check);assert color_check['differentChannels']==0,color_check
 with Image.open(color_src)as im:expected=ImageOps.exif_transpose(im).convert('RGBA')
 expected.save(w/'color-pillow.png');report['decoderPairs'].append(diff(image(encoded),expected,'frozen188 color orientation6'))
 # Same-backend controls use Pillow-permuted managed gray pixels, preserving the strict decoder gate above.
 run(['convert-images',w/'control.ofd',w/'orientation-6-grid-control.png','--page',40,30,'--ppm',1]);plan=dict(modificationDate='2026-11-05',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]);(w/'edit.json').write_text(json.dumps(plan)+'\n')
 for kind,src in [('actual',w/'orientation-6.ofd'),('control',w/'control.ofd')]:
  run(['edit-ofd',w/'edit.json',w/f'edit-{kind}.ofd',src]);run(['convert-pdf',w/f'edit-{kind}.ofd',w/f'edit-{kind}.pdf']);assert len(PdfReader(w/f'edit-{kind}.pdf',strict=True).pages)==2
  for page,ww,hh in [(1,80,60),(2,60,80)]:
   run(['render',w/f'edit-{kind}.ofd',page,ww,hh,w/f'{kind}-{page}-native.png']);v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(ww),'-scale-to-y',str(hh),str(w/f'edit-{kind}.pdf'),str(w/f'{kind}-{page}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  for backend in ['native','cairo']:pair(w/f'actual-{page}-{backend}.png',w/f'control-{page}-{backend}.png',f'edited page{page} {backend}')
 run(['merge-ofd',w/'merged.ofd',w/'edit-actual.ofd',a.assets/'exif-chinese.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf=PdfReader(w/'merged.pdf',strict=True);assert len(pdf.pages)==3 and'中文表单'in''.join(pdf.pages[2].extract_text().split())
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,strictDecoderPixelsPassed=all(x['differentChannels']==0 for x in report['decoderPairs']),sameBackendControlsPassed=True,acceptancePassed=all(x['differentChannels']==0 for x in report['decoderPairs']),scope='Single bounded IFD0 EXIF orientation, default refusal retained; gray strict transpose and edited same-backend gates independent from unchanged color JPEG arithmetic strict failure. No browser/full ImageIO/privacy/platform parity.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:report.get(k)for k in ['functionalPassed','strictDecoderPixelsPassed','sameBackendControlsPassed','acceptancePassed']}));raise SystemExit(0 if report.get('acceptancePassed',False)else 1)
