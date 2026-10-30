#!/usr/bin/env python3
"""Owned BMP -> real CJK table -> native/PDF -> edit/merge; independent raw-pixel controls."""
import argparse, json, subprocess, os, copy, zipfile, hashlib, io, struct
from pathlib import Path
import xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();q='{http://www.ofdspec.org/2016}'
exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'}
r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'environment':env,'platform':'Debian13linux-x64','windowsTested':False,'macosTested':False,'guiTested':False}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def save(name,data):
 path=w/(name+'.json');path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return path
def bmp(width,height,bits,top):
 stride=((width*bits+31)//32)*4;raw=bytearray(54+stride*height);struct.pack_into('<2sIHHI',raw,0,b'BM',len(raw),0,0,54);struct.pack_into('<IiiHHIIiiII',raw,14,40,width,-height if top else height,1,bits,0,0,2835,2835,0,0);expected=bytearray()
 for y in range(height):
  row=54+(y if top else height-y-1)*stride
  for x in range(width):
   rgb=bytes(((20+x*37+y*11)%256,(50+x*7+y*53)%256,(80+x*23+y*13)%256));expected.extend(rgb);at=row+x*(bits//8);raw[at:at+3]=rgb[::-1]
   if bits==32:raw[at+3]=(x*73+y*191)%256
  for at in range(row+width*(bits//8),row+stride):raw[at]=199
 return bytes(raw),bytes(expected)
def rgb(path):
 im=Image.open(path).convert('RGB');return im.size,im.tobytes()
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write_zip(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():
   info=zipfile.ZipInfo(n,(1980,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;z.writestr(info,b)
def text(path):return[''.join((p.extract_text()or'').split())for p in PdfReader(path).pages]
def images(path):
 out={}
 def walk(resources,depth=0):
  assert depth<10
  for ref in resources.get('/XObject',{}).values():
   ob=ref.get_object()
   if ob.get('/Subtype')=='/Image':out[ob.indirect_reference.idnum]=ob
   elif ob.get('/Subtype')=='/Form':walk(ob['/Resources'],depth+1)
 pdf=PdfReader(path)
 for page in pdf.pages:walk(page['/Resources'])
 return list(out.values())
try:
 controls=[]
 for width in [1,2,3,5]:
  for bits in [24,32]:
   for top in [False,True]:
    name=f'w{width}-{bits}-'+('top'if top else'bottom');raw,expected=bmp(width,3,bits,top);path=w/(name+'.bmp');path.write_bytes(raw);assert rgb(path)==((width,3),expected)
    run(['decode-bmp',path,w/(name+'.png')]);assert rgb(w/(name+'.png'))==((width,3),expected);controls.append({'name':name,'width':width,'height':3,'bits':bits,'topDown':top,'rgbSHA256':hashlib.sha256(expected).hexdigest(),'pillowAndManagedExact':True})
 r['independentPillowFixtures']=controls
 # Two real source images, one bottom-up padded24bit, the other top-down32bit with arbitrary unused X.
 for name,bits,top in [('logo',24,False),('bgrx',32,True)]:
  raw,expected=bmp(5,3,bits,top);(w/(name+'.bmp')).write_bytes(raw);Image.frombytes('RGB',(5,3),expected).save(w/(name+'.png'))
 data=json.loads((root/'samples/documents/image-table/input.json').read_text());data['info']['docId']='owned-bmp61';input=save('input',data)
 def layout(label,plan,ext):return json.loads(run(['layout-table',plan,w/(label+'.ofd'),font,'--image',w/('logo.'+ext),'--image',w/('bgrx.'+ext)]).stdout)
 source=layout('source',input,'bmp');control=layout('control',input,'png');assert source==control and source['PageCount']>=2
 layout('repeat',input,'bmp');assert(w/'source.ofd').read_bytes()==(w/'repeat.ofd').read_bytes()
 narrow=copy.deepcopy(data);narrow['page']['width']=60;np=save('narrow-input',narrow);narrow_result=layout('narrow',np,'bmp');assert narrow_result['PageCount']>source['PageCount']
 for name in ['source','control','narrow']:run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
 assert text(w/'source.pdf')==text(w/'control.pdf');assert len(PdfReader(w/'source.pdf').pages)==source['PageCount']
 for name in ['source','narrow']:
  actual=images(w/(name+'.pdf'));assert len(actual)==2
  for ob in actual:assert(ob['/Width'],ob['/Height'])==(5,3)and ob['/ColorSpace']=='/DeviceRGB'and ob.get('/SMask')is None and ob.get_data()==bmp(5,3,24,False)[1]and ob['/Filter']=='/FlateDecode'
  with zipfile.ZipFile(w/(name+'.ofd'))as z:assert sum(n.endswith('.bmp')for n in z.namelist())==2 and(w/'logo.bmp').read_bytes()in[z.read(n)for n in z.namelist()if n.endswith('.bmp')]
 for name in ['source','control']:run(['render',w/(name+'.ofd'),1,240,200,w/(name+'.png')])
 assert rgb(w/'source.png')==rgb(w/'control.png')
 edit=save('edit',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]})
 run(['edit-ofd',edit,w/'edited.ofd',w/'source.ofd']);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);run(['render',w/'edited.ofd',2,200,240,w/'rotated.png']);assert Image.open(w/'source.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes()
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);run(['render',w/'merged.ofd',1,240,200,w/'merged.png']);assert rgb(w/'merged.png')==rgb(w/'source.png');assert text(w/'merged.pdf')==text(w/'source.pdf')+text(w/'narrow.pdf')
 assert len(PdfReader(w/'edited.pdf').pages)==source['PageCount']+1 and len(PdfReader(w/'merged.pdf').pages)==source['PageCount']+narrow_result['PageCount']
 backend={}
 for tool in ['pdftocairo','pdftoppm']:
  for name in ['source','control']:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','200',w/(name+'.pdf'),w/(tool+'-'+name)],external=True)
  assert rgb(w/(tool+'-source.png'))==rgb(w/(tool+'-control.png'));backend[tool]={'pixels':48000,'failures':0,'tolerance':0,'sameRendererBMPVersusPNGControl':True}
 r.update(sourcePages=source['PageCount'],narrowPages=narrow_result['PageCount'],editedPages=source['PageCount']+1,mergedPages=source['PageCount']+narrow_result['PageCount'],nativeBMPVersusPNGAll48000PixelsExact=True,nativeQuarterTurnAndMergedExact=True,independentPDFRawDecodedRGBExact=True,PDFOrderedUnicodeUnchanged=True,independentPDFBackendControls=backend,repeatedOutputDeterministic=True)
 # Actual CLI negative files: no target writes, repeated refusal does not leak success/stdout.
 invalid=[]
 for offset,value in [(2,1),(6,1),(10,58),(14,12),(18,0),(18,2147483647),(22,-2147483648),(26,2),(28,8),(30,3),(34,1),(46,1),(50,1)]:
  raw=bytearray((w/'logo.bmp').read_bytes());struct.pack_into('<i',raw,offset,value);invalid.append((str(offset),bytes(raw)))
 invalid.extend([('truncated',(w/'logo.bmp').read_bytes()[:-1]),('trailing',(w/'logo.bmp').read_bytes()+b'\0')])
 for label,raw in invalid:
  path=w/('bad-'+label+'.bmp');path.write_bytes(raw);target=w/('bad-'+label+'.png');run(['decode-bmp',path,target],1);assert not target.exists()
 # Cached path conflict: second ID aliases the first already-used BMP resource but declaresPNG/JPEG.
 original=parts(w/'source.ofd')
 for declared in ['PNG','JPEG','GIF']:
  payload=original.copy()
  for n,b in list(payload.items()):
   if n.endswith('Res.xml'):
    tree=E.fromstring(b);media=tree.findall('.//'+q+'MultiMedia')
    if len(media)==2:media[1].find(q+'MediaFile').text=media[0].find(q+'MediaFile').text;media[1].set('Format',declared);payload[n]=E.tostring(tree,encoding='utf-8',xml_declaration=True)
  path=w/('cache-'+declared+'.ofd');write_zip(path,payload)
  for command,target in [(['convert-pdf',path,w/('cache-'+declared+'.pdf')],w/('cache-'+declared+'.pdf')),(['render',path,1,240,200,w/('cache-'+declared+'.png')],w/('cache-'+declared+'.png'))]:run(command,1);assert not target.exists()
 payload=original.copy()
 for n in payload:
  if n.endswith('.bmp'):
   raw=bytearray(payload[n]);struct.pack_into('<I',raw,34,1);payload[n]=bytes(raw)
 path=w/'corrupt.ofd';write_zip(path,payload)
 for attempt in range(2):
  for command,target in [(['convert-pdf',path,w/('corrupt'+str(attempt)+'.pdf')],w/('corrupt'+str(attempt)+'.pdf')),(['render',path,1,240,200,w/('corrupt'+str(attempt)+'.png')],w/('corrupt'+str(attempt)+'.png')),(['layout-table',input,w/('invalid-layout'+str(attempt)+'.ofd'),font,'--image',w/'bad-34.bmp','--image',w/'bgrx.bmp'],w/('invalid-layout'+str(attempt)+'.ofd'))]:run(command,1);assert not target.exists()
 target=w/'existing.png';target.write_bytes(b'owned sentinel');run(['decode-bmp',w/'logo.bmp',target],1);assert target.read_bytes()==b'owned sentinel'
 r.update(functionalPassed=True,invalidCLIInputsRejectedBeforeOutput=True,cacheFormatConflictsRejected=True,repeatedCorruptFileRefused=True,existingTargetPreserved=True,scope='40-byte BI_RGB24/32, opaque BGRX only; explicit dimensions, no palette/gap/masks/profile/RLE/alpha extension. BMP is decoded to PDF Flate RGB, original payload retained in OFD. Annotation appearance remains PNG-only. Same-backend equality does not erase retained cross-backend visual failures.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
