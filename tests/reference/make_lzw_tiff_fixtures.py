"""Owned MIT synthetic modern TIFF-LZW corpus; no borrowed image or codec source.
Small literal/control writer plus independent Pillow/libTIFF encoder for code-width transitions.
"""
from pathlib import Path
import argparse,json,hashlib,struct,io
from PIL import Image,TiffImagePlugin,features
from make_packbits_fixtures import tiff as chunky,display
from make_planar_tiff_fixtures import tiff as planar

def codes(values,early=True,lsb=False):
 width=9;nextcode=258;previous=False;chunks=[]
 for value in values:
  assert value<(1<<width)
  chunks.append((value,width))
  if value==256:width=9;nextcode=258;previous=False
  elif value!=257:
   if previous:
    nextcode+=1
    if width<12 and nextcode==(1<<width)-(1 if early else 0):width+=1
   previous=True
 if lsb:
  bits=''.join(f'{v:0{w}b}'[::-1]for v,w in chunks);bits+='0'*(-len(bits)%8)
  return bytes(int(bits[i:i+8][::-1],2)for i in range(0,len(bits),8))
 bits=''.join(f'{v:0{w}b}'for v,w in chunks);bits+='0'*(-len(bits)%8)
 return bytes(int(bits[i:i+8],2)for i in range(0,len(bits),8))
def literal(data):
 v=[]
 for i in range(0,len(data),128):v.extend([256,*data[i:i+128]])
 return codes([*v,257])
def predicted(raw,stride,rowbytes):
 out=bytearray(raw)
 for row in range(0,len(raw),rowbytes):
  for i in range(row+rowbytes-1,row+stride-1,-1):out[i]=(raw[i]-raw[i-stride])%256
 return bytes(out)
def make(w,h,photo,raw,*,endian='II',rows=2,predictor=1,planes=False,streams=None):
 spp=3 if photo==2 else 1
 if streams is None:
  streams=[]
  for comp in(range(3)if planes else[None]):
   data=raw[comp::3]if planes else raw;rowbytes=w if planes else w*spp;stride=1 if planes else spp
   data=predicted(data,stride,rowbytes)if predictor==2 else data
   for y in range(0,h,rows):streams.append(literal(data[y*rowbytes:min(y+rows,h)*rowbytes]))
 if planes:return planar(w,h,raw,compression=5,endian=endian,rows=rows,streams=streams,predictor=predictor,reverse=True,gap=3)
 return chunky(w,h,photo,raw,compression=5,endian=endian,rows=rows,strips=streams,predictor=predictor,reverse=True,gap=3)
def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();o=a.output;o.mkdir(exist_ok=False);cases=[];bad=[]
 def add(name,w,h,photo,raw,payload,**notes):
  rgba=display(raw,photo);(o/(name+'.tif')).write_bytes(payload);Image.frombytes('RGBA',(w,h),rgba).save(o/(name+'.png'));cases.append(dict(name=name,width=w,height=h,photo=photo,samplesHex=raw.hex(),displayRGBAHex=rgba.hex(),sha256=hashlib.sha256(payload).hexdigest(),**notes));im=Image.open(io.BytesIO(payload));im.load();assert im.tobytes()==(bytes(255-v for v in raw)if photo==0 else raw)
 for en in['II','MM']:
  for photo in[0,1,2]:
   for predictor in[1,2]:
    w,h=7,5;raw=bytes((i*37+i//7+13)%256 for i in range(w*h*(3 if photo==2 else 1)));add(f'{en.lower()}-p{photo}-pred{predictor}',w,h,photo,raw,make(w,h,photo,raw,endian=en,predictor=predictor),endian=en,predictor=predictor,rows=2,planes=False)
  for predictor in[1,2]:
   raw=bytes((i*19+i//5)%256 for i in range(105));add(f'{en.lower()}-planar-pred{predictor}',7,5,2,raw,make(7,5,2,raw,endian=en,predictor=predictor,planes=True),endian=en,predictor=predictor,rows=2,planes=True)
 add('kwkwk',2,3,1,b'A'*6,make(2,3,1,b'A'*6,rows=3,streams=[codes([256,65,258,259,257])]),manualKwKwK=True)
 add('clear-cross-rows',3,2,1,b'AAABBB',make(3,2,1,b'AAABBB',rows=2,streams=[codes([256,65,258,256,256,66,258,257])]),repeatedClear=True)
 full=bytes(i%256 for i in range(3839));add('full-eoi',3839,1,1,full,make(3839,1,1,full,rows=1,streams=[codes([256,*full,257])]),fullTableEOI=True)
 more=full+b'X';add('full-clear',3840,1,1,more,make(3840,1,1,more,rows=1,streams=[codes([256,*full,256,88,257])]),fullTableClear=True)
 # Independent native libTIFF encoder: entropy and9/10/11/12-bit growth with resets.
 import random
 for mode,photo in [('L',1),('RGB',2)]:
  raw=random.Random(8800+photo).randbytes(512*9*(3 if photo==2 else 1));im=Image.frombytes(mode,(512,9),raw)
  for pred in[1,2]:
   b=io.BytesIO();info=TiffImagePlugin.ImageFileDirectory_v2();info[317]=pred;im.save(b,format='TIFF',compression='tiff_lzw',tiffinfo=info);add(f'libtiff-{mode}-pred{pred}',512,9,photo,raw,b.getvalue(),independentEncoder='Pillow/libTIFF',predictor=pred)
 raw=bytes([20,80,190]*3+[240,60,20]*3);add('main',3,2,2,raw,make(3,2,2,raw,rows=1,planes=True,predictor=2),planes=True,predictor=2)
 def invalid(name,payload):(o/('bad-'+name+'.tif')).write_bytes(payload);bad.append(dict(file='bad-'+name+'.tif',sha256=hashlib.sha256(payload).hexdigest()))
 for n,stream in [('no-clear',codes([65,257])),('first-free',codes([256,258,257])),('bad-reference',codes([256,65,300,257])),('missing-eoi',codes([256,65])),('truncated-code',b'\x80'),('short-output',codes([256,257])),('surplus-output',codes([256,65,66,257])),('nonzero-padding',codes([256,65,257])[:-1]+bytes([codes([256,65,257])[-1]|1])),('trailing-byte',codes([256,65,257])+b'\0'),('legacy-lsb',codes([256,65,257],lsb=True))]:invalid(n,make(1,1,1,b'A',rows=1,streams=[stream]))
 invalid('uncleared-full',make(3840,1,1,more,rows=1,streams=[codes([256,*full,88,257])]))
 invalid('late-growth',make(600,1,1,bytes(i%256 for i in range(600)),rows=1,streams=[codes([256,*[i%256 for i in range(600)],257],early=False)]))
 b=bytearray(make(1,1,1,b'A',predictor=1))
 for i in range(struct.unpack_from('<H',b,8)[0]):
  if struct.unpack_from('<H',b,10+i*12)[0]==317:struct.pack_into('<H',b,18+i*12,3)
 invalid('predictor3',bytes(b));(o/'cases.json').write_text(json.dumps(dict(license='MIT owned synthetic images/control streams; no downloaded asset or vendored codec source',Pillow=Image.__version__,libTIFF=features.version('libtiff'),cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad))))
if __name__=='__main__':main()
