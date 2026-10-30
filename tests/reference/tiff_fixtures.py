"""Original MIT owned TIFF fixtures, no third-party image/source content.
TIFF6 offsets/tags are written independently of the .NET decoder; Pillow is an
independent pixel consumer. Intended8bit raw strip subset, not all TIFF formats.
"""
import struct,hashlib,json
from pathlib import Path
from PIL import Image

def make(width=3,height=2,photo=2,little=True,rows=None,after=False,reverse=False,defaults=False):
 e='<'if little else'>';rows=rows or height;spp=3 if photo==2 else 1
 rgba=bytearray();raw=bytearray()
 for y in range(height):
  for x in range(width):
   rgb=((20+x*55+y*17)%256,(40+x*27+y*63)%256,(80+x*19+y*31)%256)if spp==3 else((x*55+y*31+20)%256,)*3
   rgba+=bytes([*rgb,255]);raw+=bytes(rgb)if spp==3 else bytes([255-rgb[0]if photo==0 else rgb[0]])
 strips=[raw[y*width*spp:min(height,y+rows)*width*spp]for y in range(0,height,rows)]
 values={256:(3,[width]),257:(4,[height]),258:(3,[8]*spp),262:(3,[photo]),273:(4,[0]*len(strips)),277:(3,[spp]),279:(4,list(map(len,strips)))}
 if not defaults:values.update({259:(3,[1]),266:(3,[1]),274:(3,[1]),278:(4,[rows]),284:(3,[1]),339:(3,[1]*spp)})
 else:assert rows==height
 tags=sorted(values);b=bytearray((b'II'if little else b'MM')+struct.pack(e+'HI',42,0));locations={}
 def align():
  if len(b)%2:b.append(0)
 def directory():
  align();p=len(b);b.extend(bytes(2+len(tags)*12+4));return p
 def metadata():
  for tag in tags:
   ty,v=values[tag];data=struct.pack(e+('H'if ty==3 else'I')*len(v),*v)
   if len(data)>4:align();locations[tag]=len(b);b.extend(data)
 def image():
  out=[0]*len(strips)
  for i in(reversed(range(len(strips)))if reverse else range(len(strips))):align();b.extend(bytes(4));out[i]=len(b);b.extend(strips[i])
  return out
 if after:offsets=image();ifd=directory();metadata()
 else:ifd=directory();metadata();offsets=image()
 values[273]=(4,offsets);struct.pack_into(e+'I',b,4,ifd);struct.pack_into(e+'H',b,ifd,len(tags))
 for i,tag in enumerate(tags):
  ty,v=values[tag];data=struct.pack(e+('H'if ty==3 else'I')*len(v),*v);at=ifd+2+i*12;struct.pack_into(e+'HHI',b,at,tag,ty,len(v))
  if len(data)>4:struct.pack_into(e+'I',b,at+8,locations[tag]);b[locations[tag]:locations[tag]+len(data)]=data
  else:b[at+8:at+12]=data+bytes(4-len(data))
 return bytes(b),bytes(rgba)

def field(blob,tag):
 e='<'if blob[:2]==b'II'else'>';at=struct.unpack_from(e+'I',blob,4)[0];count=struct.unpack_from(e+'H',blob,at)[0]
 return next(at+2+i*12 for i in range(count)if struct.unpack_from(e+'H',blob,at+2+i*12)[0]==tag)
def bad_cases(blob):
 e='<'if blob[:2]==b'II'else'>';out={}
 def scalar(name,tag,value,fmt='I'):
  b=bytearray(blob);at=field(b,tag);struct.pack_into(e+fmt,b,at+8,value);out[name]=bytes(b)
 for n,t,v,f in[('compression',259,5,'H'),('orientation',274,6,'H'),('planar',284,2,'H'),('fillorder',266,2,'H'),('width-zero',256,0,'H'),('rows-zero',278,0,'I'),('offset-outside',273,0xffffffff,'I'),('strip-size',279,1,'I'),('photo',262,5,'H')]:scalar(n,t,v,f)
 b=bytearray(blob);a=field(b,258);off=struct.unpack_from(e+'I',b,a+8)[0];struct.pack_into(e+'H',b,off,16);out['depth16']=bytes(b)
 b=bytearray(blob);at=struct.unpack_from(e+'I',b,4)[0];n=struct.unpack_from(e+'H',b,at)[0];struct.pack_into(e+'I',b,at+2+n*12,at);out['ifd-cycle']=bytes(b)
 b=bytearray(blob);struct.pack_into(e+'H',b,2,43);out['bigtiff']=bytes(b)
 b=bytearray(blob);struct.pack_into(e+'H',b,field(b,339),34675);out['icc-tag']=bytes(b) # also invalid ordering; parser must refuse either layer
 return out

def generate(out):
 out=Path(out);out.mkdir(exist_ok=False);records=[]
 for little in[True,False]:
  for photo in[0,1,2]:
   for i,(x,y,rows)in enumerate([(1,1,1),(3,5,2),(5,7,1),(8,2,2)]):
    name=('ii'if little else'mm')+f'-p{photo}-{i}';data,rgba=make(x,y,photo,little,rows,after=i%2==1,reverse=i%2==0,defaults=i==3);p=out/(name+'.tif');p.write_bytes(data);image=Image.frombytes('RGBA',(x,y),rgba);image.save(out/(name+'.png'));assert Image.open(p).convert('RGBA').tobytes()==rgba
    records.append(dict(file=p.name,width=x,height=y,photo=photo,little=little,rows=rows,ifdAfterPixels=i%2==1,reversePhysicalStrips=i%2==0,defaults=i==3,sha256=hashlib.sha256(data).hexdigest(),rgbaSHA256=hashlib.sha256(rgba).hexdigest()))
 data,rgba=make();(out/'main.tif').write_bytes(data);Image.frombytes('RGBA',(3,2),rgba).save(out/'main.png')
 for name,data in bad_cases(data).items():(out/('bad-'+name+'.tif')).write_bytes(data)
 (out/'provenance.json').write_text(json.dumps(dict(license='MIT original synthetic fixtures, no personal data',creator='OFDRW.NET contributors',normativeReference='https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf',records=records),indent=2)+'\n')
def display_references(out):
 import math
 f=Path(out);pro=json.loads((f/'provenance.json').read_text());table=[int(255*(12.92*(v/255)if v/255<=.0031308 else 1.055*(v/255)**(1/2.4)-.055)+.5)for v in range(256)];records=[]
 for row in pro['records']:
  raw=Image.open(f/row['file'].replace('.tif','.png')).convert('RGBA');data=raw.tobytes();rgb=bytes(table[v]if i%4!=3 and row['photo']!=2 else v for i,v in enumerate(data));target=f/row['file'].replace('.tif','.srgb.png');Image.frombytes('RGBA',raw.size,rgb).save(target);records.append(dict(file=target.name,rawSamplesUnchangedFile=row['file'].replace('.tif','.png'),rgbaSHA256=hashlib.sha256(rgb).hexdigest(),sourcePhotometric=row['photo']))
 Image.open(f/'main.png').save(f/'main.srgb.png')
 for photo in[0,1]:
  data,_=make(256,1,photo);b=bytearray(data);off=struct.unpack_from('<I',b,field(b,273)+8)[0];b[off:off+256]=bytes(255-v if photo==0 else v for v in range(256));(f/f'gray-ramp-p{photo}.tif').write_bytes(b)
  Image.frombytes('RGBA',(256,1),bytes(c for v in range(256)for c in[v,v,v,255])).save(f/f'gray-ramp-p{photo}.png')
  Image.frombytes('RGBA',(256,1),bytes(c for v in table for c in[v,v,v,255])).save(f/f'gray-ramp-p{photo}.srgb.png')
 (f/'display-references.json').write_text(json.dumps(dict(kind='independent complete8-bit linear Gray to sRGB display references; raw PNG controls unchanged',spec='https://www.w3.org/TR/css-color-4/#color-conversion-code',tiff='https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf',rounding='floor(255*sRGB(linear/255)+0.5)',linearGrayToSrgb256=table,files=records),indent=2)+'\n')
if __name__=='__main__':
 import sys;generate(sys.argv[1]);display_references(sys.argv[1])
