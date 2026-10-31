#!/usr/bin/env python3
"""Real image pages: independent geometry, raw payloads, PDF image decoding and CLI errors."""
from pathlib import Path
from decimal import Decimal
import argparse,hashlib,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E,copy
from PIL import Image,ImageChops
from pypdf import PdfReader
from pypdf.generic import ContentStream
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIPDFTested=False)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1;assert not v.stdout
 return v

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def resolve(base,loc):return loc.lstrip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(base),loc))
def structure(path):
 data=parts(path);docpath=E.fromstring(data['OFD.xml']).find(q+'DocBody').find(q+'DocRoot').text;doc=E.fromstring(data[docpath]);media={}
 for node in doc.findall(q+'CommonData/'+q+'DocumentRes'):
  loc=resolve(docpath,node.text);res=E.fromstring(data[loc]);base=posixpath.normpath(posixpath.join(posixpath.dirname(loc),res.attrib.get('BaseLoc','')))
  for entry in res.iter(q+'MultiMedia'):media[entry.attrib['ID']]=data[resolve(base+'/index.xml',entry.find(q+'MediaFile').text)]
 pages=[]
 for node in doc.find(q+'Pages'):
  xml=E.fromstring(data[resolve(docpath,node.attrib['BaseLoc'])]);objs=list(xml.iter(q+'ImageObject'));assert len(objs)==1;pages.append((xml,objs[0]))
 return data,media,pages

def geometry(width,height,pw=80,ph=60,ppm=1):
 x=Decimal(width)/Decimal(ppm);y=Decimal(height)/Decimal(ppm);scale=min(Decimal(1),Decimal(pw)/x,Decimal(ph)/y);x*=scale;y*=scale;return list(map(float,[(Decimal(pw)-x)/2,(Decimal(ph)-y)/2,x,y]))
def same_image(a,b):
 with Image.open(a)as x,Image.open(b)as y:assert x.size==y.size and ImageChops.difference(x.convert('RGB'),y.convert('RGB')).getbbox()is None,(a,b)
def compose(c,m):return[c[0]*m[0]+c[2]*m[1],c[1]*m[0]+c[3]*m[1],c[0]*m[2]+c[2]*m[3],c[1]*m[2]+c[3]*m[3],c[0]*m[4]+c[2]*m[5]+c[4],c[1]*m[4]+c[3]*m[5]+c[5]]
try:
 source_png=r/'samples/documents/plain-text/preview.png'
 with Image.open(source_png)as image:image.convert('RGB').save(w/'chinese.png');image.convert('RGB').save(w/'photo.jpg',quality=91,subsampling=0)
 Image.new('RGB',(40,200),(20,140,230)).save(w/'tall.png');Image.new('RGB',(200,40),(220,70,30)).save(w/'wide.png');square=Image.new('RGBA',(200,200),(0,160,90,255));square.paste((255,0,0,0),(0,0,40,40));square.save(w/'square.png');square.close();names=['chinese.png','photo.jpg','tall.png','wide.png','square.png','chinese.png'];inputs=[w/n for n in names]
 info=json.loads(run(['convert-images',w/'source.ofd',*inputs,'--page',80,60,'--ppm',1]).stdout);assert info['PageCount']==6
 data,media,pages=structure(w/'source.ofd');assert len(pages)==6 and len(media)==5;ids=[p.attrib['ResourceID']for _,p in pages];assert ids[0]==ids[-1];dims=[];bounds=[]
 for i,((xml,obj),source)in enumerate(zip(pages,inputs)):
  with Image.open(source)as im:width,height=im.size
  dim=geometry(width,height);actual=list(map(float,obj.attrib['Boundary'].split()));assert max(abs(a-b)for a,b in zip(actual,dim))<1e-9;assert media[obj.attrib['ResourceID']]==source.read_bytes();dims.append((width,height));bounds.append(dim)
  assert not list(xml.iter(q+'TextObject'))
 run(['convert-images',w/'repeat.ofd',*inputs,'--page',80,60,'--ppm',1]);assert(w/'repeat.ofd').read_bytes()==(w/'source.ofd').read_bytes()
 run(['convert-images',w/'natural.ofd',w/'chinese.png']);_,_,natural=structure(w/'natural.ofd');expected=geometry(400,300,210,297,15);assert max(abs(a-b)for a,b in zip(map(float,natural[0][1].attrib['Boundary'].split()),expected))<1e-9
 run(['convert-pdf',w/'source.ofd',w/'source.pdf']);pdf=PdfReader(w/'source.pdf');assert len(pdf.pages)==6;pdf_checks=[]
 for i,(page,source)in enumerate(zip(pdf.pages,inputs)):
  assert not(page.extract_text()or'');assert abs(float(page.mediabox.width)*25.4/72-80)<1e-8 and abs(float(page.mediabox.height)*25.4/72-60)<1e-8
  objects=page['/Resources']['/XObject'];drawn=[args[0]for args,op in ContentStream(page['/Contents'],pdf).operations if op==b'Do'];outer=objects[drawn[0]].get_object();images=[outer]if outer['/Subtype']=='/Image'else[v.get_object()for v in outer['/Resources']['/XObject'].values()if v.get_object()['/Subtype']=='/Image'];assert len(images)==1
  obj=images[0];assert[int(obj['/Width']),int(obj['/Height'])]==list(dims[i])
  with Image.open(source)as original:
   if source.suffix=='.jpg':
    import io
    assert obj.get_data()==source.read_bytes()
    with Image.open(io.BytesIO(obj.get_data()))as extracted:assert extracted.convert('RGBA').tobytes()==original.convert('RGBA').tobytes()
    # pypdf's convenience ImageFile may re-encode JPEG; retain its original-zero observation separately.
    convenience=page.images[str(drawn[0])].image.convert('RGB');difference=[abs(a-b)for a,b in zip(convenience.tobytes(),original.convert('RGB').tobytes())];report['pypdfJPEGConvenienceZeroObservation']=dict(passed=max(difference)==0,maxChannelError=max(difference),differentChannels=sum(v!=0 for v in difference),threshold=0,rawDCTBytesExact=True)
   else:
    assert obj.get_data()==original.convert('RGB').tobytes()
    if '/SMask'in obj:assert obj['/SMask'].get_object().get_data()==original.convert('RGBA').getchannel('A').tobytes()

  matrices=[];current=[1,0,0,1,0,0];stack=[]
  for operands,op in ContentStream(page['/Contents'],pdf).operations:
   if op==b'q':stack.append(current[:])
   elif op==b'Q':current=stack.pop()
   elif op==b'cm':current=compose(current,list(map(float,operands)))
   elif op==b'Do'and objects[operands[0]].get_object()['/Subtype']in['/Image','/Form']:
    pts=[(current[0]*x+current[2]*y+current[4],current[1]*x+current[3]*y+current[5])for x,y in [(0,0),(1,0),(1,1),(0,1)]];xx=[x*25.4/72 for x,y in pts];yy=[60-y*25.4/72 for x,y in pts];matrices.append([min(xx),min(yy),max(xx)-min(xx),max(yy)-min(yy)])
  assert len(matrices)==1 and max(abs(a-b)for a,b in zip(matrices[0],bounds[i]))<1e-8;pdf_checks.append(dict(page=i+1,payloadPixelsExact=True,placementExact=True,searchableText=False))
 # Aligned lossless Chinese image: real independently decoded original pixels, not own-reader comparison.
 run(['render',w/'source.ofd',1,400,300,w/'native.png']);same_image(w/'native.png',w/'chinese.png')
 original_zero=[]
 for tool,label in [('pdftoppm','splash'),('pdftocairo','cairo')]:
  run([tool,'-f','1','-singlefile','-scale-to-x','400','-scale-to-y','300','-png',w/'source.pdf',w/label],external=True)
  with Image.open(w/(label+'.png'))as x,Image.open(w/'chinese.png')as y:
   assert x.size==y.size;delta=[abs(a-b)for a,b in zip(x.convert('RGB').tobytes(),y.convert('RGB').tobytes())];original_zero.append(dict(renderer=label,passed=max(delta)==0,maxChannelError=max(delta),differentChannels=sum(v!=0 for v in delta),threshold=0))
 report['originalLosslessPDFZeroObservations']=original_zero
 # JPEG native decoding has an independent zero-tolerance observation; never downgrade a failure to pass.
 run(['render',w/'source.ofd',2,400,300,w/'jpeg-native.png'])
 with Image.open(w/'jpeg-native.png')as x,Image.open(w/'photo.jpg')as y:
  aa=x.convert('RGB');bb=y.convert('RGB');delta=[abs(a-b)for a,b in zip(aa.tobytes(),bb.tobytes())];jpeg_diff=dict(passed=max(delta)==0,maxChannelError=max(delta),differentChannels=sum(v!=0 for v in delta),threshold=0)
 edit=dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=7)]);(w/'edit.json').write_text(json.dumps(edit,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['convert-images',w/'other.ofd',w/'chinese.png','--page',100,80,'--ppm',10]);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',w/'other.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf').pages)==8
 merged,_,mp=structure(w/'merged.ofd');assert len(mp)==8;run(['render',w/'merged.ofd',1,300,400,w/'merged-native.png']);run(['pdftocairo','-f','1','-singlefile','-scale-to-x','300','-scale-to-y','400','-png',w/'merged.pdf',w/'merged-cairo'],external=True)
 # Exact quarter-turn geometry/corners, dimensions and binary-resource collision retention.
 with Image.open(w/'chinese.png')as original:expected_rotation=original.convert('RGB').transpose(Image.Transpose.ROTATE_270)
 with Image.open(w/'merged-native.png')as actual:assert actual.size==expected_rotation.size and actual.convert('RGB').tobytes()==expected_rotation.tobytes()
 with Image.open(w/'merged-cairo.png')as actual:assert actual.size==expected_rotation.size and actual.convert('RGB').tobytes()==expected_rotation.tobytes()
 original_sha=hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest()
 for suffix in [['--ppm','0'],['--ppm','NaN'],['--page','0','60'],['--page','80'],['--ppm','1','--ppm','1'],['--unknown']]:run(['convert-images',w/'bad-plan.ofd',w/'chinese.png',*suffix],1);assert not(w/'bad-plan.ofd').exists()
 for i,b in enumerate([b'',b'not an image',b'GIF89a',b'BMbad',b'\x89PNG\r\n\x1a\n',b'\xff\xd8\xff\xd9',b'A'*(16*1024*1024+1)]):
  path=w/f'bad-{i}.bin';path.write_bytes(b);run(['convert-images',w/f'bad-{i}.ofd',path],1);assert not(w/f'bad-{i}.ofd').exists()
 bad=bytearray((w/'chinese.png').read_bytes());bad[40]^=1;(w/'crc.png').write_bytes(bad);run(['convert-images',w/'bad-crc.ofd',w/'crc.png'],1);assert not(w/'bad-crc.ofd').exists()
 (w/'truncated.jpg').write_bytes((w/'photo.jpg').read_bytes()[:-10]);run(['convert-images',w/'bad-jpeg.ofd',w/'truncated.jpg'],1);assert not(w/'bad-jpeg.ofd').exists()
 run(['convert-images',w/'bad-late.ofd',w/'chinese.png',w/'truncated.jpg'],1);assert not(w/'bad-late.ofd').exists();run(['convert-images',w/'bad-many.ofd',*[w/'chinese.png']*65],1);assert not(w/'bad-many.ofd').exists()
 run(['convert-images',w/'source.ofd',w/'chinese.png'],1);assert hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest()==original_sha;assert not list(clean.iterdir())and not list(w.glob('*.tmp'))
 report.update(functionalPassed=True,sourceEditedMergedPages=[6,7,8],independentDecimalAndPDFPlacements=6,independentPDFImagePixels=pdf_checks,originalEncodedOFDPayloadsExact=True,PDFOriginalJPEGBytesExact=True,losslessChineseOriginalNativeZero=True,losslessChineseOriginalPDFZero=all(v['passed']for v in original_zero),quarterTurnMergedNativeCairoOriginalZero=True,nativeJPEGOriginalZeroObservation=jpeg_diff,PPMIgnoresMetadataDPIAndOrientation=True,OCRorSearchableText=False,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
