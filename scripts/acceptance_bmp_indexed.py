#!/usr/bin/env python3
"""Indexed BMP raw bits/Pillow/JDK controls and actual published OFD workflows."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,hashlib,io,json,os,struct,subprocess,zipfile
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+name,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();(w/'java').mkdir()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],fixtures=[],pairs=[],browserCalls=0,push=False,deployment=False)
sha=lambda b:hashlib.sha256(b).hexdigest()
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def rgb(path):
 with Image.open(path)as im:return im.size,im.convert('RGB').tobytes()
def pair(x,y,label):
 (sx,xx),(sy,yy)=rgb(x),rgb(y);assert sx==sy;ds=[abs(x-y)for x,y in zip(xx,yy)];row=dict(label=label,size=sx,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=xx==yy);r['pairs'].append(row);assert row['passed'],row
def raw_rgb(data):
 sig,total,_,_,offset=struct.unpack_from('<2sIHHI',data);size,width,height,planes,bits,compression,body,xppm,yppm,used,important=struct.unpack_from('<IiiHHIIiiII',data,14)
 assert sig==b'BM'and total==len(data)and size==40 and planes==1 and bits in[1,4,8]and compression==0
 colors=used or 2**bits;assert offset==54+colors*4 and important<=colors
 palette=[]
 for n in range(colors):b,g,red,reserved=data[54+n*4:58+n*4];assert reserved==0;palette.append(bytes([red,g,b]))
 stride=((width*bits+31)//32)*4;rows=[data[offset+n*stride:offset+(n+1)*stride]for n in range(abs(height))];assert len(data)==offset+stride*abs(height)
 if height>0:rows.reverse()
 out=b''
 for row in rows:
  bitstring=''.join(format(value,'08b')for value in row)
  out+=b''.join(palette[int(bitstring[x*bits:(x+1)*bits],2)]for x in range(width))
 return(width,abs(height)),out
def pdf_images(path):
 doc=PdfReader(path,strict=True);seen=set();images=[]
 def walk(resources,depth=0):
  assert depth<20
  entries=resources.get_object().get('/XObject')
  if entries is None:return
  for ref in entries.get_object().values():
   key=(ref.idnum,ref.generation)
   if key in seen:continue
   seen.add(key);obj=ref.get_object()
   if obj.get('/Subtype')=='/Form':walk(obj['/Resources'],depth+1)
   else:assert obj['/Subtype']=='/Image'and obj['/ColorSpace']=='/DeviceRGB'and obj['/BitsPerComponent']==8 and obj.get('/SMask')is None;images.append(((obj['/Width'],obj['/Height']),obj.get_data()))
 for page in doc.pages:walk(page['/Resources'])
 return doc,images
try:
 files=sorted(a.assets.glob('indexed-*.bmp'));assert len(files)==8;expected=[]
 for f in files:
  data=f.read_bytes();value=raw_rgb(data);assert rgb(f)==value;target=w/(f.stem+'.png');run(['decode-bmp',f,target]);assert rgb(target)==value
  expected.append(value);r['fixtures'].append(dict(name=f.name,bytes=len(data),encodedSHA256=sha(data),rgbSHA256=sha(value[1]),dimensions=value[0],rawBitsPillowAndManagedEqual=True))
 cmd=['/usr/bin/java',str(root/'tests/reference/BmpCodecOracle.java'),str(w/'java'),*map(str,files)];j=subprocess.run(cmd,cwd=w/'clean',capture_output=True,text=True,timeout=180);r['java']=dict(command=cmd,exit=j.returncode,stdout=j.stdout,stderr=j.stderr);assert j.returncode==0,(j.stdout,j.stderr)
 for n,value in enumerate(expected,1):assert(w/'java'/f'{n}.rgb').read_bytes()==value[1]and rgb(w/'java'/f'{n}.bmp')==value
 source=a.assets/'indexed-bmp.ofd';control=a.assets/'indexed-bmp-control.ofd'
 for label,path in [('source',source),('control',control)]:
  run(['convert-pdf',path,w/(label+'.pdf')]);doc,images=pdf_images(w/(label+'.pdf'));assert len(doc.pages)==2 and len(images)==3
  for page in doc.pages:assert'中文表单测试'in''.join(page.extract_text().split())
  for page in[1,2]:
   run(['render',path,page,200,160,w/f'{label}-native-{page}.png']);run(['export-svg',path,page,2,w/f'{label}-{page}.svg'])
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 # Independent PDF image streams must preserve exact palette lookup results.
 _,images=pdf_images(w/'source.pdf');want=[raw_rgb(a.assets.joinpath(f'indexed-{bits}-'+('top'if bits==4 else'bottom')+'.bmp').read_bytes())for bits in[1,4,8]];assert sorted((size,sha(raw))for size,raw in images)==sorted((size,sha(raw))for size,raw in want);r['pdfRawRGBImagesExact']=True
 assert(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes();r['pdfBytesEqualToRGB24Control']=True
 for page in[1,2]:
  pair(w/f'source-native-{page}.png',w/f'control-native-{page}.png',f'Native indexed/RGB24 page{page}');pair(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo indexed/RGB24 page{page}');assert(w/f'source-{page}.svg').read_bytes()==(w/f'control-{page}.svg').read_bytes()
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);doc,images=pdf_images(w/'merged.pdf');assert len(doc.pages)==5 and len(images)==3;run(['render',w/'merged.ofd',5,160,200,w/'merged-native.png']);run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg'])
 # Real existing multi-page Chinese table input: repeat headers, image cells, pagination.
 table=json.loads((root/'samples/documents/image-table/input.json').read_text());table['info']['docId']='indexed-bmp178-table';plan=w/'table.json';plan.write_text(json.dumps(table,ensure_ascii=False));font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 for label,paths in [('indexed',[a.assets/'indexed-1-bottom.bmp',a.assets/'indexed-8-short.bmp']),('control',[w/'indexed-1-bottom.png',w/'indexed-8-short.png'])]:
  v=json.loads(run(['layout-table',plan,w/f'table-{label}.ofd',font,'--image',paths[0],'--image',paths[1]]).stdout);assert v['PageCount']>=2;run(['convert-pdf',w/f'table-{label}.ofd',w/f'table-{label}.pdf']);doc,images=pdf_images(w/f'table-{label}.pdf');assert len(doc.pages)==v['PageCount']and len(images)==2;r['tablePages']=v['PageCount'];assert all('编号'in''.join((p.extract_text()or'').split())for p in doc.pages)
 assert(w/'table-indexed.pdf').read_bytes()==(w/'table-control.pdf').read_bytes();r['multiPageTablePDFEqual']=True
 # Unsupported or malformed bytes must not create output, including repeated bad references.
 bads=[];original=bytearray((a.assets/'indexed-4-short.bmp').read_bytes())
 for label,at,value in[('index',66,255),('reserved',57,127),('count',46,17),('important',50,4),('rle',30,2),('gap',10,67)]:
  data=bytearray(original)
  if label in['index','reserved']:data[at]=value
  else:struct.pack_into('<I',data,at,value)
  bad=w/(label+'.bmp');bad.write_bytes(data);target=w/(label+'.png');run(['decode-bmp',bad,target],1);assert not target.exists();bads.append(label)
 for command,args,extension in[('convert-pdf',[],'.pdf'),('export-svg',[1,2],'.svg'),('render',[1,200,160],'.png')]:
  target=w/('bad-source'+extension);run([command,a.assets/'indexed-bmp-refused.ofd',*args,target],1);assert not target.exists()
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['refusals']=bads;r['scope']='Eight authored indexed BMPs, tested Java/Pillow versions and bounded BI_RGB only. Same-backend indexed/RGB24 controls; no cross-backend/fullvisual/complete ImageIO/OFD parity.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
