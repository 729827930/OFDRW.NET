#!/usr/bin/env python3
"""Small owned TIFF palette vectors. No product codec used to build oracles."""
import hashlib,json,struct,zlib
from pathlib import Path
from PIL import Image
ROOT=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/PaletteTiff'
def make(depth=8,compression=1,endian='<',predictor=1,precision=False):
 w,h,rows=19,5,2;n=1<<depth
 indices=[(x*7+y*13+x*y)%n for y in range(h)for x in range(w)]
 colors=[((i*47+11)%256)*257 for i in range(n)]+[((i*91+39)%256)*257 for i in range(n)]+[((i*13+207)%256)*257 for i in range(n)]
 if precision:colors=[(v+113)%65536 for v in colors]
 rgba=bytes(v for i in indices for v in [colors[i]>>8,colors[n+i]>>8,colors[2*n+i]>>8,255])
 packed=[]
 for y in range(h):
  row=bytearray((w*depth+7)//8)
  for x in range(w):row[x*depth//8]|=indices[y*w+x]<<(8-depth-x*depth%8)
  if w*depth%8:row[-1]|=(1<<(8-w*depth%8))-1 # nonzero padding must be ignored
  if predictor==2:
   for x in range(len(row)-1,0,-1):row[x]=(row[x]-row[x-1])%256
  packed.append(bytes(row))
 strips=[]
 for y in range(0,h,rows):
  raw=b''.join(packed[y:y+rows])
  if compression==1:encoded=raw
  elif compression==32773:encoded=b''.join(bytes([len(row)-1])+row for row in packed[y:y+rows])
  elif compression in (8,32946):encoded=zlib.compress(raw)
  elif compression==5:
   codes=[256];codes.extend(raw);codes.append(257);bits=''.join(f'{v:09b}'for v in codes);encoded=int(bits+'0'*((-len(bits))%8),2).to_bytes((len(bits)+7)//8,'big')
  strips.append(encoded)
 fields={256:(4,[w]),257:(4,[h]),258:(3,[depth]),259:(3,[compression]),262:(3,[3]),273:(4,[0]*len(strips)),274:(3,[1]),277:(3,[1]),278:(4,[rows]),279:(4,list(map(len,strips))),284:(3,[1]),317:(3,[predictor]),320:(3,colors)}
 start=8+2+12*len(fields)+4;extras=bytearray();entries=[];offset_field=None
 for tag,(kind,values)in sorted(fields.items()):
  raw=struct.pack(endian+str(len(values))+('H'if kind==3 else'I'),*values)
  if len(raw)>4:
   offset=start+len(extras);extras+=raw;value=struct.pack(endian+'I',offset)
   if tag==273:offset_field=offset
  else:value=raw.ljust(4,b'\0')
  entries.append(struct.pack(endian+'HHI',tag,kind,len(values))+value)
 payload=bytearray();offsets=[]
 for strip in strips:offsets.append(start+len(extras)+len(payload));payload+=strip
 assert offset_field is not None
 extras[offset_field-start:offset_field-start+4*len(offsets)]=struct.pack(endian+str(len(offsets))+'I',*offsets)
 data=(b'II'if endian=='<'else b'MM')+struct.pack(endian+'HIH',42,8,len(fields))+b''.join(entries)+bytes(4)+extras+payload
 return bytes(data),rgba,(w,h)
def mutate(data,tag,*,value=None,count=None,kind=None):
 b=bytearray(data);e='<'if b[:2]==b'II'else'>';n=struct.unpack_from(e+'H',b,8)[0]
 for i in range(n):
  at=10+12*i;t,k=struct.unpack_from(e+'HH',b,at)
  if t!=tag:continue
  if kind is not None:struct.pack_into(e+'H',b,at+2,kind)
  if count is not None:struct.pack_into(e+'I',b,at+4,count)
  if value is not None:struct.pack_into(e+('H'if k==3 else'I'),b,at+8,value)
  return bytes(b)
 raise ValueError(tag)
def main():
 ROOT.mkdir(exist_ok=True);cases=[]
 for depth in [1,2,4,8]:
  for c in [1,32773,5,8,32946]:
   for e in ['<','>']:
    name=f'{"ii"if e=="<"else"mm"}-d{depth}-c{c}';b,rgba,size=make(depth,c,e);(ROOT/(name+'.tif')).write_bytes(b);Image.frombytes('RGBA',size,rgba).save(ROOT/(name+'.png'));cases.append(dict(name=name,depth=depth,compression=c,sha256=hashlib.sha256(b).hexdigest()))
 for c in [5,8,32946]:
  name=f'predicted-c{c}';b,rgba,size=make(compression=c,predictor=2);(ROOT/(name+'.tif')).write_bytes(b);Image.frombytes('RGBA',size,rgba).save(ROOT/(name+'.png'));cases.append(dict(name=name,depth=8,compression=c,sha256=hashlib.sha256(b).hexdigest()))
 name='precision16';b,rgba,size=make(precision=True);(ROOT/(name+'.tif')).write_bytes(b);Image.frombytes('RGBA',size,rgba).save(ROOT/(name+'.png'));cases.append(dict(name=name,depth=8,compression=1,sha256=hashlib.sha256(b).hexdigest()))
 b=make()[0];bads={'short-map':mutate(b,320,count=767),'long-map':mutate(b,320,count=769),'wrong-type':mutate(b,320,kind=4),'rgb-map':mutate(b,262,value=2),'gray-map':mutate(b,262,value=1),'two-samples':mutate(b,277,value=2),'plane2':mutate(b,284,value=2),'depth16':mutate(b,258,value=16),'fax':mutate(b,259,value=4),'predicted-packed':mutate(make(depth=4,compression=5)[0],317,value=2)}
 # Sorted unknown replacement retains all bytes but deliberately omits ColorMap.
 missing=bytearray(b);struct.pack_into('<H',missing,10+12*12,321);bads['unknown-map-tag']=bytes(missing)
 missing=bytearray(b);struct.pack_into('<H',missing,8,12);missing[10+12*12:10+12*13]=bytes(12);bads['missing-map']=bytes(missing)
 map_at=struct.unpack_from('<I',b,10+12*12+8)[0];overlap=bytearray(b);struct.pack_into('<I',overlap,struct.unpack_from('<I',b,10+12*5+8)[0],map_at);bads['overlap-map']=bytes(overlap)
 for name,data in bads.items():(ROOT/('bad-'+name+'.tif')).write_bytes(data)
 (ROOT/'cases.json').write_text(json.dumps(dict(cases=cases,owned=True,oracle='authored indices and16-bit map high byte; PNG encoding via Pillow, not decoder'),indent=2)+'\n')
 print(len(cases),'cases',len(bads),'negative inputs')
if __name__=='__main__':main()
