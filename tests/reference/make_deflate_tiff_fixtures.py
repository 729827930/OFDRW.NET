"""MIT owned TIFF/zlib controls; stdlib zlib and Pillow/libTIFF independent encoders.
No downloaded image or copied codec implementation. RFC1950/1951 field controls.
"""
from pathlib import Path
import argparse,json,hashlib,struct,io,zlib,random
from PIL import Image,TiffImagePlugin,features
from make_packbits_fixtures import tiff as chunky,display as decimal_display
from functools import lru_cache
@lru_cache(maxsize=2)
def transfer(photo):return [decimal_display(bytes([v]),photo)for v in range(256)]
def display(raw,photo):return decimal_display(raw,photo)if photo==2 else b''.join(transfer(photo)[v]for v in raw)
from make_planar_tiff_fixtures import tiff as planar
from make_lzw_tiff_fixtures import predicted
class Bits:
 def __init__(self):self.bits=[]
 def put(self,v,n):self.bits.extend((v>>i)&1 for i in range(n))
 def code(self,v,n):self.bits.extend((v>>i)&1 for i in range(n-1,-1,-1))
 def align(self,pad=0):
  while len(self.bits)%8:self.bits.append(pad)
 def bytes(self,pad=0):
  self.align(pad);return bytes(sum(self.bits[i+j]<<j for j in range(8))for i in range(0,len(self.bits),8))
def fixed_code(b,s):
 if s<144:b.code(48+s,8)
 elif s<256:b.code(400+s-144,9)
 elif s<280:b.code(s-256,7)
 else:b.code(192+s-280,8)
def fixed(raw,final=True,pad=0):
 b=Bits();b.put(int(final),1);b.put(1,2)
 for v in raw:fixed_code(b,v)
 fixed_code(b,256);return b.bytes(pad)
def wrap(body,raw,cmf=120,dictflag=False):
 flg=32 if dictflag else 0;flg+=(-(cmf*256+flg))%31
 return bytes([cmf,flg])+body+struct.pack('>I',zlib.adler32(raw))
def packed(raw,kind):
 c=zlib.compressobj(0 if kind=='stored'else 6,zlib.DEFLATED,15,8,zlib.Z_FIXED if kind=='fixed'else zlib.Z_DEFAULT_STRATEGY)
 return c.compress(raw)+c.flush()
def make(w,h,photo,raw,*,endian='II',rows=2,predictor=1,planes=False,compression=8,kind='dynamic',streams=None):
 spp=3 if photo==2 else 1
 if streams is None:
  streams=[]
  for comp in(range(3)if planes else[None]):
   samples=raw[comp::3]if planes else raw;rowbytes=w if planes else w*spp;stride=1 if planes else spp;samples=predicted(samples,stride,rowbytes)if predictor==2 else samples
   for y in range(0,h,rows):streams.append(packed(samples[y*rowbytes:min(y+rows,h)*rowbytes],kind))
 if planes:return planar(w,h,raw,compression=compression,endian=endian,rows=rows,streams=streams,predictor=predictor,reverse=True,gap=3)
 return chunky(w,h,photo,raw,compression=compression,endian=endian,rows=rows,strips=streams,predictor=predictor,reverse=True,gap=3)
def dynamic_literal(special='empty-distance'):
 b=Bits();b.put(1,1);b.put(2,2);b.put(0,5)
 if special=='long':
  b.put(0,5);b.put(15,4);order=[16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1,15]
  for c in order:b.put(4 if c<=15 else 0,3)
  lengths=[0]*258
  for j in range(15):lengths[65+j]=min(j+1,15)
  lengths[256]=15;lengths[257]=1
  for n in lengths:b.code(n,4)
  for j in range(15):b.code((1<<(j+1))-2,j+1)
  b.code(32767,15);return wrap(b.bytes(),bytes(range(65,80))),bytes(range(65,80))
 if special=='repeat-cross':
  b.put(3,5);b.put(12,4);order=[16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2]
  for c in order:b.put(2 if c in[0,2,16,18]else 0,3)
  b.code(1,2);b.code(1,2);b.code(3,2);b.put(127,7);b.code(3,2);b.put(104,7);b.code(1,2);b.code(2,2);b.put(2,2)
  for c in[0,1,2,3]:b.code(c,2)
  raw=bytes([0,1,255]);return wrap(b.bytes(),raw),raw
 b.put(0,5);b.put(14,4);order=[16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1]
 for c in order:b.put(1 if c==0 else 2 if c in[1,18]else 0,3)
 b.code(3,2);b.put(54,7);b.code(2,2);b.code(3,2);b.put(127,7);b.code(3,2);b.put(41,7);b.code(2,2);b.code(0,1)
 b.code(0,1);b.code(1,1);return wrap(b.bytes(),b'A'),b'A'
def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();o=a.output;o.mkdir(exist_ok=False);cases=[];bad=[]
 def add(name,w,h,photo,raw,payload,**notes):
  im=Image.open(io.BytesIO(payload));im.load();assert im.tobytes()==(bytes(255-v for v in raw)if photo==0 else raw)
  rgba=display(raw,photo);(o/(name+'.tif')).write_bytes(payload);Image.frombytes('RGBA',(w,h),rgba).save(o/(name+'.png'));cases.append(dict(name=name,width=w,height=h,photo=photo,samplesHex=raw.hex(),displayRGBAHex=rgba.hex(),sha256=hashlib.sha256(payload).hexdigest(),**notes))
 for en in['II','MM']:
  for compression in[8,32946]:
   for photo in[0,1,2]:
    for pred in[1,2]:
     w,h=7,5;raw=bytes((i*37+i//7+13)%256 for i in range(w*h*(3 if photo==2 else 1)));name=f'{en.lower()}-c{compression}-p{photo}-pred{pred}';add(name,w,h,photo,raw,make(w,h,photo,raw,endian=en,predictor=pred,compression=compression),endian=en,predictor=pred,compression=compression,rows=2,planes=False)
   for pred in[1,2]:
    raw=bytes((i*19+i//5)%256 for i in range(105));add(f'{en.lower()}-c{compression}-planar-pred{pred}',7,5,2,raw,make(7,5,2,raw,endian=en,predictor=pred,planes=True,compression=compression),endian=en,predictor=pred,compression=compression,rows=2,planes=True)
 for kind in['stored','fixed','dynamic']:
  raw=bytes(random.Random(90).choices(range(8),k=8000))if kind=='dynamic'else(b'abcdefghijklmno'*300)+random.Random(90).randbytes(250);body=packed(raw,kind);assert((body[2]>>1)&3)==dict(stored=0,fixed=1,dynamic=2)[kind];add('block-'+kind,len(raw),1,1,raw,make(len(raw),1,1,raw,rows=1,streams=[body]),blockType=kind)
 for special in['empty-distance','repeat-cross','long']:
  stream,raw=dynamic_literal(special);assert zlib.decompress(stream)==raw;add('dynamic-'+special,len(raw),1,1,raw,make(len(raw),1,1,raw,rows=1,streams=[stream]),handWrittenRFCControl=special)
 raw=b'A'*259;b=Bits();b.put(1,1);b.put(1,2);fixed_code(b,65);fixed_code(b,285);b.code(0,5);fixed_code(b,256);add('overlap',259,1,1,raw,make(259,1,1,raw,rows=1,streams=[wrap(b.bytes(),raw)]),distanceOneOverlap=True)
 b=Bits();b.put(0,1);b.put(0,2);b.align(1);b.put(3,16);b.put(65532,16)
 for c in b'ABC':b.put(c,8)
 b.put(1,1);b.put(1,2);fixed_code(b,257);b.code(2,5);fixed_code(b,256);raw=b'ABCABC';stream=wrap(b.bytes(1),raw);assert zlib.decompress(stream)==raw;add('cross-block',6,1,1,raw,make(6,1,1,raw,rows=1,streams=[stream]),crossBlockHistory=True,ignoredNonzeroPadding=True)
 b=Bits();b.put(0,1);b.put(0,2);b.align();b.put(32768,16);b.put(32767,16);prefix=bytes(i%256 for i in range(32768))
 for v in prefix:b.put(v,8)
 b.put(1,1);b.put(1,2);fixed_code(b,257);b.code(29,5);b.put(8191,13);fixed_code(b,256);raw=prefix+prefix[:3];stream=wrap(b.bytes(),raw);assert zlib.decompress(stream)==raw;add('window-32768',len(raw),1,1,raw,make(len(raw),1,1,raw,rows=1,streams=[stream]),maximumDistance=32768)
 raw=b'AA';stream=wrap(fixed(raw),raw,cmf=8);assert zlib.decompress(stream)==raw;add('window-256',2,1,1,raw,make(2,1,1,raw,rows=1,streams=[stream]),declaredWindow=256)
 width=8000;raw0=random.Random(901).randbytes(width);raw1=bytes(i%256 for i in range(width));raw2=bytes(random.Random(902).choices(range(8),k=width));strips=[packed(raw0,'stored'),packed(raw1,'fixed'),packed(raw2,'dynamic')];assert[(v[2]>>1)&3 for v in strips]==[0,1,2];raw=raw0+raw1+raw2;add('mixed-strip-tables',width,3,1,raw,make(width,3,1,raw,rows=1,endian='MM',streams=strips),stripBlockTypes=[0,1,2],workspaceReused=True)
 for mode,photo in [('L',1),('RGB',2)]:
  raw=random.Random(9000+photo).randbytes(64*9*(3 if photo==2 else 1));im=Image.frombytes(mode,(64,9),raw)
  for pred in[1,2]:
   buf=io.BytesIO();info=TiffImagePlugin.ImageFileDirectory_v2();info[317]=pred;im.save(buf,format='TIFF',compression='tiff_adobe_deflate',tiffinfo=info);add(f'libtiff-{mode}-pred{pred}',64,9,photo,raw,buf.getvalue(),independentEncoder='Pillow/libTIFF',predictor=pred)
 raw=bytes([20,80,190]*3+[240,60,20]*3);add('main',3,2,2,raw,make(3,2,2,raw,rows=1,planes=True,predictor=2),planes=True,predictor=2)
 def invalid(name,stream,w=1,raw=b'A'):
  payload=make(w,1,1,raw,rows=1,streams=[stream]);n='bad-'+name+'.tif';(o/n).write_bytes(payload);bad.append(dict(file=n,sha256=hashlib.sha256(payload).hexdigest()))
 good=wrap(fixed(b'A'),b'A')
 for name,stream in [('adler',good[:-1]+bytes([good[-1]^1])),('header-check',bytes([good[0],good[1]^1])+good[2:]),('method',bytes([121,24])+good[2:]),('missing-adler',good[:-4]),('trailing-byte',good+b'\0'),('trailing-before-adler',good[:-4]+b'\0'+good[-4:]),('concatenated',good+good),('raw-deflate',good[2:-4]),('dictionary',wrap(fixed(b'A'),b'A',dictflag=True)),('short-output',wrap(fixed(b''),b'')),('surplus-output',wrap(fixed(b'AA'),b'AA')),('truncated-final-block',wrap(fixed(b'A',final=False),b'A')),('bomb',zlib.compress(b'A'*100000))]:invalid(name,stream)
 for name,kind in [('reserved-block',3),('bad-stored',0)]:
  b=Bits();b.put(1,1);b.put(kind,2)
  if kind==0:b.align();b.put(1,16);b.put(0,16);b.put(65,8)
  invalid(name,wrap(b.bytes(),b'A'))
 for name,length,distance,first in [('distance-before-history',257,0,False),('reserved-length',286,0,True),('reserved-distance',257,30,True)]:
  b=Bits();b.put(1,1);b.put(1,2)
  if first:fixed_code(b,65)
  fixed_code(b,length)
  if length<286:b.code(distance,5)
  fixed_code(b,256);invalid(name,wrap(b.bytes(),b'A'))
 for name,lens in [('empty-code-tree',[0,0,0,0]),('oversubscribed-code-tree',[1,1,1,1]),('incomplete-code-tree',[0,0,0,2]),('repeat-without-previous',[1,0,0,1])]:
  b=Bits();b.put(1,1);b.put(2,2);b.put(0,5);b.put(0,5);b.put(0,4)
  for c in lens:b.put(c,3)
  if name=='repeat-without-previous':b.code(1,1);b.put(0,2)
  invalid(name,wrap(b.bytes(),b'A'))
 prefix=bytes(i%256 for i in range(257));b=Bits();b.put(0,1);b.put(0,2);b.align();b.put(257,16);b.put(65535-257,16)
 for v in prefix:b.put(v,8)
 b.put(1,1);b.put(1,2);fixed_code(b,257);b.code(16,5);b.put(0,7);fixed_code(b,256);raw=prefix+prefix[:3];invalid('declared-window',wrap(b.bytes(),raw,cmf=8),len(raw),raw)
 raw=b'ABCDEF';first=packed(raw[:3],'fixed');second=packed(raw[3:],'dynamic');second=second[:-1]+bytes([second[-1]^1]);payload=make(3,2,1,raw,rows=1,streams=[first,second]);n='bad-late-adler.tif';(o/n).write_bytes(payload);bad.append(dict(file=n,sha256=hashlib.sha256(payload).hexdigest(),lateStrip=2))
 (o/'cases.json').write_text(json.dumps(dict(license='MIT owned synthetic data and field controls; Python zlib/Pillow encoders not copied codec source',zlib=zlib.ZLIB_RUNTIME_VERSION,Pillow=Image.__version__,libTIFF=features.version('libtiff'),cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad))))
if __name__=='__main__':main()
