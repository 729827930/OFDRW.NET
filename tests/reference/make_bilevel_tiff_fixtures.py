"""MIT owned packed bilevel TIFF controls; no copied codec or outside image.
Pillow/libTIFF independent encodes plus explicit packed-byte mathematical controls.
"""
import argparse,hashlib,io,json,struct,zlib
from pathlib import Path
from PIL import Image,TiffImagePlugin,features
from make_packbits_fixtures import encode
from make_lzw_tiff_fixtures import literal

def make(w,h,photo,packed,*,endian='II',compression=1,rows=2,omit=False,tags=None,streams=None):
 e='<'if endian=='II'else'>';pack=lambda typ,vs:struct.pack(e+('H'if typ==3 else'I')*len(vs),*vs);rb=(w+7)//8
 if streams is None:
  streams=[]
  for y in range(0,h,rows):
   data=packed[y*rb:min(y+rows,h)*rb]
   streams.append(data if compression==1 else b''.join(encode(data[r:r+rb],True)for r in range(0,len(data),rb))+b'\x80'if compression==32773 else literal(data)if compression==5 else zlib.compress(data))
 n=len(streams);f={256:(4,[w]),257:(4,[h]),259:(3,[compression]),262:(3,[photo]),273:(4,[0]*n),278:(4,[rows]),279:(4,list(map(len,streams)))}
 if not omit:f.update({258:(3,[1]),266:(3,[1]),277:(3,[1]),280:(3,[0]),281:(3,[1]),284:(3,[1]),317:(3,[1])})
 f.update(tags or{});base=8+2+12*len(f)+4;extra=bytearray();entries=[];locations={}
 for tag,(typ,vs)in sorted(f.items()):
  b=pack(typ,vs)
  if len(b)>4:
   if len(extra)&1:extra.append(0)
   locations[tag]=len(extra);entries.append([tag,typ,len(vs),pack(4,[base+len(extra)])]);extra.extend(b)
  else:entries.append([tag,typ,len(vs),b.ljust(4,b'\0')])
 data=bytearray();offsets=[0]*n
 for i in reversed(range(n)):data.extend(b'\xcc'*3);offsets[i]=base+len(extra)+len(data);data.extend(streams[i])
 values=pack(4,offsets)
 if n>1:at=locations[273];extra[at:at+len(values)]=values
 else:next(v for v in entries if v[0]==273)[3]=values
 out=bytearray(endian.encode()+pack(3,[42])+pack(4,[8])+pack(3,[len(f)]))
 for tag,typ,count,value in entries:out.extend(pack(3,[tag,typ])+pack(4,[count])+value)
 out.extend(pack(4,[0])+extra+data);return bytes(out)

def expected(w,h,photo,packed):
 rb=(w+7)//8;return bytes(v for y in range(h)for x in range(w)for v in [*((255*((packed[y*rb+x//8]>>(7-x%8)&1)if photo else 1-(packed[y*rb+x//8]>>(7-x%8)&1)),)*3),255])

def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False);cases=[];bad=[]
 def add(name,w,h,photo,raw,data,**notes):
  rgba=expected(w,h,photo,raw);im=Image.open(io.BytesIO(data));im.load();assert im.convert('RGBA').tobytes()==rgba,(name,'independent Pillow/libTIFF')
  (a.output/(name+'.tif')).write_bytes(data);Image.frombytes('RGBA',(w,h),rgba).save(a.output/(name+'.png'));cases.append(dict(name=name,width=w,height=h,photo=photo,packedHex=raw.hex(),rgbaSHA256=hashlib.sha256(rgba).hexdigest(),sha256=hashlib.sha256(data).hexdigest(),**notes))
 for endian in ['II','MM']:
  for c in [1,32773,5,8,32946]:
   for photo in [0,1]:
    for w in [1,7,8,9,17]:
     h=5;raw=bytes((i*73+i//((w+7)//8)*11+37)&255 for i in range(((w+7)//8)*h));name=f'{endian.lower()}-c{c}-p{photo}-w{w}'
     add(name,w,h,photo,raw,make(w,h,photo,raw,endian=endian,compression=c,omit=w==9),compression=c,omittedDefaults=w==9,nonzeroPadBits=True,reversePhysicalStrips=True)
 # Independent library compression with repeated strings and LZW code width growth.
 import random
 for c in ['tiff_lzw','tiff_adobe_deflate','packbits','raw']:
  w,h=1025,19;raw=random.Random(203).randbytes(((w+7)//8)*h);im=Image.frombytes('1',(w,h),raw);buf=io.BytesIO();im.save(buf,format='TIFF',compression=c);add('libtiff-'+c,w,h,1,raw,buf.getvalue(),independentEncoder='Pillow/libTIFF',compression=c)
 raw=b'\xa5\xff\x18\x7f\x80\x00';good=make(9,3,0,raw,rows=2)
 add('main',9,3,0,raw,good,compression=1)
 def refuse(name,blob):
  n='bad-'+name+'.tif';(a.output/n).write_bytes(blob);bad.append(dict(file=n,sha256=hashlib.sha256(blob).hexdigest()))
 for name,tags in [('fill2',{266:(3,[2])}),('depth4',{258:(3,[4])}),('predict2',{317:(3,[2]),259:(3,[8])}),('palette',{262:(3,[3])}),('gray-plane',{284:(3,[2])}),('max255',{281:(3,[255])}),('ccitt',{259:(3,[4])}),('huge-width',{256:(4,[0xffffffff])})]:refuse(name,make(9,3,0,raw,tags=tags))
 for c in [1,5,8,32773]:
  for kind,s in [('short',b'\x80'),('surplus',b'\x80\0\x80')]:
   stream=s if c==1 else literal(s)if c==5 else zlib.compress(s)if c==8 else bytes([len(s)-1])+s
   refuse(f'c{c}-{kind}',make(9,1,1,b'\x80\0',compression=c,rows=1,streams=[stream]))
 refuse('packbits-row-cross',make(9,2,1,b'\x80\0'*2,compression=32773,rows=2,streams=[b'\x03\x80\0\x80\0']))
 (a.output/'cases.json').write_text(json.dumps(dict(license='MIT owned synthetic images; no copied codec source',Pillow=Image.__version__,libTIFF=features.version('libtiff'),cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad))))
if __name__=='__main__':main()
