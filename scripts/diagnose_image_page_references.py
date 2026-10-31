#!/usr/bin/env python3
"""Replay original84 failed observations without changing inputs, thresholds or reference output."""
from pathlib import Path
import argparse,subprocess,json,os,hashlib,io,inspect
from PIL import Image
import PIL,pypdf
from pypdf import PdfReader,PdfWriter
from pypdf.generic import ContentStream,DictionaryObject,NameObject,NumberObject,BooleanObject,DecodedStreamObject
import pypdf.generic._image_xobject as image_module
if not __debug__:raise RuntimeError('Do not disable diagnostic assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;s=r/'samples/documents/image-pages';w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');checks=[]
def run(args,external=False):
 cmd=list(map(str,args))if external else[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,timeout=180);checks.append(dict(command=cmd,exitCode=v.returncode,stderr=v.stderr.decode()));assert v.returncode==0,(cmd,v.stderr);return v

def rgb(path):
 with Image.open(path)as im:return im.size,im.convert('RGB').tobytes()
def diff(a,b):
 assert len(a)==len(b);delta=[abs(x-y)for x,y in zip(a,b)];return dict(passed=max(delta)==0,maxChannelError=max(delta),differentChannels=sum(v!=0 for v in delta),threshold=0)
def direct_pdf(raw,width,height,path):
 writer=PdfWriter();page=writer.add_blank_page(width,height);im=DecodedStreamObject();im.set_data(raw);im.update({NameObject('/Type'):NameObject('/XObject'),NameObject('/Subtype'):NameObject('/Image'),NameObject('/Width'):NumberObject(width),NameObject('/Height'):NumberObject(height),NameObject('/ColorSpace'):NameObject('/DeviceRGB'),NameObject('/BitsPerComponent'):NumberObject(8),NameObject('/Interpolate'):BooleanObject(False)});ref=writer._add_object(im.flate_encode());page[NameObject('/Resources')]=DictionaryObject({NameObject('/XObject'):DictionaryObject({NameObject('/I'):ref})});content=DecodedStreamObject();content.set_data(f'q {width} 0 0 {height} 0 0 cm /I Do Q\n'.encode());page[NameObject('/Contents')]=writer._add_object(content)
 with path.open('wb')as f:writer.write(f)
def horizontal_corner_model(raw,width,height):
 # Empirical counterexample model only: no product/reference image or coordinate is modified.
 out=bytearray(len(raw))
 for y in range(height):
  for x in range(width):
   sx=x*width/(width+1);x0=int(sx);x1=min(x0+1,width-1);fx=sx-x0
   for c in range(3):out[(y*width+x)*3+c]=int(raw[(y*width+x0)*3+c]*(1-fx)+raw[(y*width+x1)*3+c]*fx)
 return bytes(out)
report=dict(diagnosticsPassed=False,checks=checks,allOriginalZeroObservationsPassed=False,fullLibraryVisualAcceptancePassed=False,productDecoderOrPDFCoordinatesChanged=False)
try:
 spec=json.loads((s/'replay.json').read_text())
 for name in ['source.ofd','source.pdf','jpeg-native.png']:assert hashlib.sha256((s/name).read_bytes()).hexdigest()==spec['outputs'][name]
 for name in ['chinese.png','photo.jpg']:assert hashlib.sha256((s/name).read_bytes()).hexdigest()==spec['inputs'][name]
 run(['convert-pdf',s/'source.ofd',w/'fresh.pdf']);assert(w/'fresh.pdf').read_bytes()==(s/'source.pdf').read_bytes()
 run(['render',s/'source.ofd',1,400,300,w/'native.png']);run(['render',s/'source.ofd',2,400,300,w/'native-jpeg.png']);size,original=rgb(s/'chinese.png');assert size==(400,300)and rgb(w/'native.png')==(size,original);assert rgb(w/'native-jpeg.png')==rgb(s/'jpeg-native.png')
 for tool,label in [('pdftoppm','splash'),('pdftocairo','cairo')]:run([tool,'-f','1','-singlefile','-scale-to-x',400,'-scale-to-y',300,'-png',w/'fresh.pdf',w/label],True)
 splash=diff(rgb(w/'splash.png')[1],original);assert splash==dict(passed=False,maxChannelError=135,differentChannels=14349,threshold=0);assert diff(rgb(w/'cairo.png')[1],original)['passed']
 modeled=horizontal_corner_model(original,400,300);assert modeled==rgb(w/'splash.png')[1]
 # Tiny direct PDF proves corner interpolation differs from identity even without product export.
 tiny=bytes(v for y in range(3)for x in range(4)for v in [(x*11)%256,(y*17)%256,255*((x+y)%2)]);direct_pdf(tiny,4,3,w/'tiny.pdf')
 for tool,label in [('pdftoppm','splash'),('pdftocairo','cairo')]:run([tool,'-f','1','-singlefile','-scale-to-x',4,'-scale-to-y',3,'-png',w/'tiny.pdf',w/('tiny-'+label)],True)
 assert rgb(w/'tiny-cairo.png')[1]==tiny;assert not diff(rgb(w/'tiny-splash.png')[1],tiny)['passed'];tiny_first=[list(rgb(w/'tiny-splash.png')[1][i:i+3])for i in range(0,12,3)];assert tiny_first==[[0,0,0],[8,0,204],[17,0,101],[26,0,102]]
 pdf=PdfReader(w/'fresh.pdf');page=pdf.pages[1];name=next(v[0]for v,op in ContentStream(page['/Contents'],pdf).operations if op==b'Do');raw=page['/Resources']['/XObject'][name].get_object().get_data();assert raw==(s/'photo.jpg').read_bytes();convenience=page.images[str(name)];encoded=io.BytesIO()
 with Image.open(io.BytesIO(raw))as im:im.save(encoded,format='JPEG',quality='keep');original_jpeg=im.convert('RGB').tobytes()
 assert encoded.getvalue()==convenience.data and encoded.getvalue()!=raw;(w/'convenience-derived.jpg').write_bytes(encoded.getvalue());pypdf_zero=diff(convenience.image.convert('RGB').tobytes(),original_jpeg);assert pypdf_zero==dict(passed=False,maxChannelError=5,differentChannels=17865,threshold=0)
 native_zero=diff(rgb(w/'native-jpeg.png')[1],original_jpeg);assert native_zero==dict(passed=False,maxChannelError=1,differentChannels=504,threshold=0)
 controls={}
 for mode in ['islow','float','ifast']:
  dest=w/(mode+'.rgb');run(['magick','-define','jpeg:dct-method='+mode,s/'photo.jpg','-depth','8','rgb:'+str(dest)],True);controls[mode]=dict(vsPillow=diff(dest.read_bytes(),original_jpeg),vsManaged=diff(dest.read_bytes(),rgb(w/'native-jpeg.png')[1]))
 assert controls['islow']['vsPillow']['passed']and controls['float']['vsManaged']['differentChannels']==3
 report.update(diagnosticsPassed=True,originalSplashZero=splash,originalNativeJPEGZero=native_zero,originalPypdfJPEGConvenienceZero=pypdf_zero,rawJPEGPreservedExactly=True,pypdfConvenienceEqualsPlainPillowReencodeExactly=True,pypdfReencodeSHA256=hashlib.sha256(encoded.getvalue()).hexdigest(),productSplashAll360000ChannelsEqualEmpiricalHorizontal401CornerFloorModel=True,modelIsNotAProductPatchOrClaimAboutInternalSource=True,tinyIndependentPDFFirstSplashRow=tiny_first,IDCTPublicModeControls=controls,PillowVersion=PIL.__version__,pypdfVersion=pypdf.__version__,installedPypdfSourceSHA256=hashlib.sha256(Path(image_module.__file__).read_bytes()).hexdigest(),originalOFDAndPDFBytesUnchanged=True,allChildProcessesAndHandlesClosed=True,unresolved=['Splash internal cause of effective401x300 sampling not source-proven; direct400x300 point control two-axis model still had18 residual channels at1','NativeJPEG exact libjpeg integer arithmetic not source-inspected; independent mathematical plane attribution is retained separately'],WindowsTested=False,macOSTested=False)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
