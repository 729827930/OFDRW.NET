"""Independent ZIP/XML/Pillow/pypdf controls for fresh mutable-builder authoring."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,json,os,shutil,subprocess,time,zipfile,xml.etree.ElementTree as E,io
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(os.environ,PATH='',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');calls=[];started=time.monotonic();report=dict(passed=False,calls=calls,browserCalls=0,HTMLProbeCalls=0)
def run(args,expected=0):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'{i:03d}.stdout').write_bytes(r.stdout);(w/f'{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.stderr[:1000]);assert expected==0 or not r.stdout;return r
def texts(pdf):return [p.extract_text().replace(' ','').strip()for p in PdfReader(pdf).pages]
try:
 font=R/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf';base=w/'baseline.ofd';edited=w/'draft.ofd'
 run(['create-container-sample',font,base,'--baseline']);run(['create-container-sample',font,edited]);original=edited.read_bytes();run(['create-container-sample',font,edited],1);assert edited.read_bytes()==original and not list(w.glob('.*.tmp'))
 with zipfile.ZipFile(base)as b,zipfile.ZipFile(edited)as z:
  assert z.testzip()is None;assert {'Extra/','Extra/Empty/','Extra/note.xml'}<=set(z.namelist());assert 'Extra/discard.bin'not in z.namelist()
  for n in z.namelist():assert not n.startswith('/')and '..'not in n.split('/')and '\\'not in n
  ns={'o':'http://www.ofdspec.org/2016'};assert E.fromstring(z.read('OFD.xml')).find('.//o:Title',ns).text=='中文容器测试';assert E.fromstring(z.read('Extra/note.xml')).text=='中文 XML snapshot'
  image=next(n for n in b.namelist()if '/image-'in n);pixels=lambda data:list(Image.open(io.BytesIO(data)).convert('RGB').getdata());assert pixels(b.read(image))==[(255,0,0),(0,255,0)]and pixels(z.read(image))==[(0,0,255),(255,255,0)]
  for n in b.namelist():
   if n not in ['OFD.xml',image]:assert b.read(n)==z.read(n),n
 v=json.loads(run(['inspect-directory',edited,'Extra/Empty']).stdout);assert v['IsExplicit']and v['Files']==v['Directories']==[] and not v['payloadsDecompressedOrVerified']
 for source,label in [(base,'baseline'),(edited,'draft')]:
  pdf=w/(label+'.pdf');run(['convert-pdf',source,pdf]);assert texts(pdf)==['中文测试','中文'];png=w/(label+'.png');run(['render',source,1,240,160,png]);im=Image.open(png).convert('RGB');assert im.size==(240,160)and im.getpixel((60,100))==((255,0,0)if label=='baseline'else(0,0,255))
  cairo=shutil.which('pdftocairo');assert cairo;prefix=w/(label+'-cairo');r=subprocess.run([cairo,'-png','-singlefile','-f','1','-l','1','-r','50.8',str(pdf),str(prefix)],capture_output=True,timeout=120);(w/(label+'-cairo.stderr')).write_bytes(r.stderr);assert r.returncode==0;im=Image.open(str(prefix)+'.png').convert('RGB');assert im.size==(240,160)and im.getpixel((60,100))==((255,0,0)if label=='baseline'else(0,0,255))
 merged=w/'merged.ofd';run(['merge-ofd',merged,edited,edited]);run(['convert-pdf',merged,w/'merged.pdf']);assert texts(w/'merged.pdf')==['中文测试','中文']*2
 plan=w/'edit.json';plan.write_text(json.dumps(dict(operations=[dict(action='reorder',pages=[2,1]),dict(action='duplicate',page=2,before=3)]))+'\n');run(['edit-ofd',plan,w/'pages.ofd',edited]);run(['convert-pdf',w/'pages.ofd',w/'pages.pdf']);assert texts(w/'pages.pdf')==['中文','中文测试','中文测试']
 report.update(passed=True,actualChinesePages=2,independentZIPXMLAndPayloads=True,originalUnchangedPartsByteExact=True,emptyExplicitDirectoryPreserved=True,noOverwriteActuallyRefused=True,independentNativeAndPDFImageCentersExact=True,independentPDFTextExact=True,mergePages=4,editedPages=3,fontSHA256=hashlib.sha256(font.read_bytes()).hexdigest(),fontLicenseScope='Existing checked OFL test asset; caller-licensed font only in product',unsupportedScopes=['mutable XML cache identity','filesystem containers','automatic OFD graph repair','signature verification','full upstream VirtualContainer parity'])
finally:
 report['elapsedSeconds']=time.monotonic()-started;(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False))
