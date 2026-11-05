#!/usr/bin/env python3
"""Managed JPEG format/coefficient and actual page-export acceptance; lossy source changes are measured, not called zero.
Strict managed-decoder reference pixels remain tolerance0 and may keep exit1.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,math,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+name,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();sys.path.insert(0,str(root/'tests/reference'));from jpeg_encoding_oracle import inspect
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,strictPixelsPassed=False,passed=False,calls=[],coefficients=[],strictPixels=[],loss=[],archives=[],browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def difference(a,b,label):
 assert a.size==b.size;values=[abs(x-y)for x,y in zip(a.convert('RGB').tobytes(),b.convert('RGB').tobytes())];r['strictPixels'].append(dict(label=label,differentChannels=sum(v!=0 for v in values),maxChannelError=max(values),tolerance=0))
def loss(raw,decoded,label):
 d=decoded.convert('RGB').tobytes();assert len(raw)==len(d);mse=sum((a-b)**2 for a,b in zip(raw,d))/len(raw);r['loss'].append(dict(label=label,mse=mse,psnrDb=10*math.log10(255**2/mse)if mse else None,losslessForThisInput=mse==0,scope='Expected JPEG loss; no original-RGB equality claim or old threshold change'))
def coefficients(data,rgb,quality,dpi,label):
 v=inspect(data,rgb,quality,dpi);r['coefficients'].append(dict(label=label,**v));assert v['quantizationBinsPassed'],(label,v)
def zipread(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def drawn_images(stream,resources,reader,depth=0):
 assert depth<16
 result=[]
 for operands,operator in ContentStream(stream,reader).operations:
  if operator!=b'Do':continue
  obj=resources['/XObject'][operands[0]].get_object()
  if obj.get('/Subtype')=='/Image':result.append(obj)
  elif obj.get('/Subtype')=='/Form':result.extend(drawn_images(obj,obj.get('/Resources',resources),reader,depth+1))
  else:raise AssertionError('Unexpected drawn XObject')
 return result
q='{http://www.ofdspec.org/2016}'
try:
 cases=json.loads((a.assets/'jpeg-encoder/cases.json').read_text())
 for v in cases:
  base=a.assets/'jpeg-encoder'/v['name'];data=base.with_suffix('.jpg').read_bytes();raw=base.with_suffix('.rgb').read_bytes();assert hashlib.sha256(data).hexdigest()==v['sha256'];coefficients(data,raw,v['quality'],v['dpi'],v['name'])
  with Image.open(io.BytesIO(data))as im:im.load();assert im.size==(v['width'],v['height']);reference=im.convert('RGB');loss(raw,reference,v['name'])
  out=w/(v['name']+'-managed.png');run(['decode-jpeg',base.with_suffix('.jpg'),out]);difference(Image.open(out),reference,v['name']+' managed-vs-Pillow')
 half=a.assets/'jpeg-half-values';coefficients((half/'half.jpg').read_bytes(),(half/'half.rgb').read_bytes(),100,150,'exact-half-values')
 source=root/'samples/documents/t4-tiff/source.ofd';(w/'source.ofd').write_bytes(source.read_bytes())
 opts=['--pages','2,1,2','--ppm','2','--rotation','90','--index-base','sequence','--background','F1E3C5']
 run(['export-png',w/'source.ofd',w/'source-png.zip',*opts]);run(['export-jpeg',w/'source.ofd',w/'source-jpeg.zip',*opts,'--quality',92]);run(['export-jpeg',w/'source.ofd',w/'repeat.zip',*opts,'--quality',92]);assert(w/'source-jpeg.zip').read_bytes()==(w/'repeat.zip').read_bytes()
 png=zipread(w/'source-png.zip');jpg=zipread(w/'source-jpeg.zip');m=json.loads(jpg['manifest.json']);assert m['Lossy']is True and m['Quality']==92 and[p['PageIndex']for p in m['Pages']]==[1,0,1]
 for i,page in enumerate(m['Pages']):
  name='page-'+str(i)+'.jpg';assert page['EntryName']==name and page['Width']==160 and page['Height']==200 and page['DensityDpi']==51;data=jpg[name];assert hashlib.sha256(data).hexdigest()==page['SHA256']and len(data)==page['Bytes'];raw=Image.open(io.BytesIO(png['page-'+str(i)+'.png'])).convert('RGB').tobytes();coefficients(data,raw,92,51,name);loss(raw,Image.open(io.BytesIO(data)),name);(w/name).write_bytes(data)
 r['archives'].append(dict(label='Chinese selected repeated rotated pages',pages=3,payloadHashesExact=True,deterministicBytes=True))
 # Separate document paths; selected document2 remains valid if document1 has unsupported content.
 with zipfile.ZipFile(source)as src:parts={n:src.read(n)for n in src.namelist()}
 body=E.fromstring(parts['OFD.xml']);second=E.fromstring(E.tostring(body.find(q+'DocBody')));second.find(q+'DocRoot').text='Doc_1/Document.xml';second.find(q+'DocInfo/'+q+'DocID').text='owned-jpeg206-second';body.append(second);parts['OFD.xml']=E.tostring(body,encoding='utf-8')
 for n,data in list(parts.items()):
  if n.startswith('Doc_0/'):parts['Doc_1/'+n[6:]]=data
 page2='Doc_0/Pages/Page_1/Content.xml';assert page2 in parts;bad=E.fromstring(parts[page2]);E.SubElement(bad,q+'Unknown');parts[page2]=E.tostring(bad,encoding='utf-8')
 with zipfile.ZipFile(w/'multi.ofd','x',zipfile.ZIP_DEFLATED)as dst:
  for n,data in parts.items():dst.writestr(n,data)
 run(['export-jpeg',w/'multi.ofd',w/'multi-jpeg.zip',*opts,'--document',2]);multi=zipread(w/'multi-jpeg.zip');assert json.loads(multi['manifest.json'])['DocumentIndex']==1
 for name in ['page-0.jpg','page-1.jpg','page-2.jpg']:assert multi[name]==jpg[name]
 run(['export-jpeg',w/'multi.ofd',w/'bad-late.zip','--document',1],1);assert not(w/'bad-late.zip').exists()
 # Byte-preserving JPEG import/PDF and real editing/merge.
 run(['convert-images',w/'imported.ofd',*[w/('page-'+str(i)+'.jpg')for i in range(3)],'--page',80,100,'--ppm',2]);run(['convert-pdf',w/'imported.ofd',w/'imported.pdf']);reader=PdfReader(w/'imported.pdf',strict=True);assert len(reader.pages)==3
 for i,page in enumerate(reader.pages):
  images=drawn_images(page['/Contents'],page['/Resources'],reader);assert len(images)==1 and images[0]['/Filter']=='/DCTDecode'and images[0]._data==jpg['page-'+str(i)+'.jpg']
 edit=w/'edit.json';edit.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':90}],'modificationDate':'2026-11-05'}));run(['edit-ofd',edit,w/'edited.ofd',w/'imported.ofd']);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',w/'source.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf').pages)==5
 # A decoded-PNG control preserves the JPEG decoder tolerance0 boundary separately.
 with Image.open(w/'page-0.jpg')as im:im.convert('RGB').save(w/'decoded-control.png')
 run(['convert-images',w/'control.ofd',w/'decoded-control.png','--page',80,100,'--ppm',2])
 for stem in ['imported','control']:run(['render',w/(stem+'.ofd'),1,160,200,w/(stem+'.png')])
 difference(Image.open(w/'imported.png'),Image.open(w/'control.png'),'reimported JPEG-vs-Pillow-PNG Native')
 for name,args in [('quality-zero',['--quality',0]),('quality-large',['--quality',101]),('repeat-page',['--pages','1,1']),('bad-rotation',['--rotation',45]),('tiny-dpi',['--ppm','.001'])]:
  out=w/(name+'.zip');run(['export-jpeg',w/'source.ofd',out,*args],1);assert not out.exists()
 sentinel=w/'sentinel.zip';sentinel.write_bytes(b'owned sentinel');run(['export-jpeg',w/'source.ofd',sentinel],1);assert sentinel.read_bytes()==b'owned sentinel'
 assert not list(w.glob('.ofdrw-jpeg-*'));r['functionalPassed']=True;r['strictPixelsPassed']=all(v['differentChannels']==0 for v in r['strictPixels']);r['passed']=r['functionalPassed']and r['strictPixelsPassed']
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(functionalPassed=r['functionalPassed'],strictPixelsPassed=r['strictPixelsPassed'],coefficientInputs=len(r['coefficients']),strictPixelFailures=sum(v['differentChannels']!=0 for v in r['strictPixels']),calls=len(r['calls']))))
raise SystemExit(0 if r['passed']else 1)
