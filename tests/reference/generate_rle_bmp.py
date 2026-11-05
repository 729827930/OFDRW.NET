#!/usr/bin/env python3
"""Original MIT indexed BMP RLE fixtures with independent authored RGBA controls."""
import struct,json
from pathlib import Path
from PIL import Image
ROOT=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/RleBmp'
def make(bits,width,mode,full=False):
 height=3;colors=(1<<bits)if full else 5;palette=[((i*47+23)%256,(i*71+41)%256,(i*97+59)%256)for i in range(colors)];rows=[];data=bytearray()
 for y in range(height):
  row=[]
  for x in range(width):
   encoded=mode=='encoded'or mode=='mixed'and x<min(5,width)
   row.append(((y+1+(x%2 if bits==4 else 0))%colors)if encoded else(x*3+y*5)%colors)
  rows.append(row)
 for row in reversed(rows):
  x=0
  while x<width:
   encoded=mode=='encoded'or mode=='mixed'and x<min(5,width);end=min(width,min(5,width)if mode=='mixed'and x<5 else width);n=min(255,end-x)
   if encoded or n<3:
    if not encoded:n=1
    data+=bytes([n,(row[x]<<4|(row[x+1]if n>1 else 15))if bits==4 else row[x]])
   else:
    data+=bytes([0,n]);values=row[x:x+n];raw=bytes(values)if bits==8 else bytes((values[j]<<4|(values[j+1]if j+1<n else 15))for j in range(0,n,2));data+=raw
    if len(raw)%2:data.append(0)
   x+=n
  if row is not rows[0] or width%2==0:data+=b'\0\0'
 data+=b'\0\1';offset=54+colors*4;header=struct.pack('<2sIHHI',b'BM',offset+len(data),0,0,offset)+struct.pack('<IiiHHIIiiII',40,width,height,1,bits,1 if bits==8 else 2,len(data),0,0,0 if full else colors,0);pal=b''.join(bytes([b,g,r,0])for r,g,b in palette);rgba=bytes(v for row in rows for n in row for v in(*palette[n],255));return header+pal+data,rgba,width,height
ROOT.mkdir(exist_ok=True);cases=[]
for bits in[4,8]:
 for width in[1,2,3,4,5,17,257]:
  for mode in['encoded','literal','mixed']:
   name=f'{bits}-{width}-{mode}';bmp,rgba,w,h=make(bits,width,mode);(ROOT/(name+'.bmp')).write_bytes(bmp);Image.frombytes('RGBA',(w,h),rgba).save(ROOT/(name+'.png'));cases.append(dict(name=name,width=w,height=h,bits=bits,mode=mode))
 name=f'{bits}-full-palette';bmp,rgba,w,h=make(bits,17,'literal',True);(ROOT/(name+'.bmp')).write_bytes(bmp);Image.frombytes('RGBA',(w,h),rgba).save(ROOT/(name+'.png'));cases.append(dict(name=name,width=w,height=h,bits=bits,mode='literal-full-palette'))
(ROOT/'cases.json').write_text(json.dumps(cases,indent=2)+'\n');print(len(cases),'owned BMP/PNG controls')
