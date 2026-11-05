#!/usr/bin/env python3
"""Owned scan pixels; Pillow/libTIFF encodes independent pages, then relocate IFDs.
No runtime dependency. Tests also verify complete chains through Pillow independently.
"""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import io,struct,json
root=Path(__file__).resolve().parents[2];out=root/'tests/Ofdrw.Tests/Fixtures/TiffDocuments';out.mkdir(exist_ok=True)
font=ImageFont.truetype(str(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'),12)
def scan(i):
 im=Image.new('RGB',(96+i*8,64+i*4),'white');d=ImageDraw.Draw(im);d.text((4,4),'中文表单',font=font,fill='black');d.rectangle((4,25,im.width-5,im.height-5),outline='black');d.line((5,40,im.width-6,40),fill='black');d.rectangle((10+i*14,29,18+i*14,36),fill=(30+50*i,80,160));return im
# TIFF relocation preserves each field's byte order. All pages in a chain share it.
def chain(blobs,endian='<'):
 data=bytearray((b'II' if endian=='<' else b'MM')+struct.pack(endian+'HI',42,0));ifds=[];links=[]
 for raw in blobs:
  if len(data)%2:data.append(0)
  base=len(data);b=bytearray(raw);assert b[:2]==(b'II' if endian=='<' else b'MM');u16=lambda at:struct.unpack_from(endian+'H',b,at)[0];u32=lambda at:struct.unpack_from(endian+'I',b,at)[0]
  pos=u32(4);count=u16(pos);assert u32(pos+2+count*12)==0
  for i in range(count):
   at=pos+2+i*12;tag,typ,n=struct.unpack_from(endian+'HHI',b,at);size={1:1,2:1,3:2,4:4,5:8}[typ]*n;value=at+8 if size<=4 else u32(at+8)
   if tag==273:
    assert typ==4
    for j in range(n):struct.pack_into(endian+'I',b,value+4*j,u32(value+4*j)+base)
   if size>4:struct.pack_into(endian+'I',b,at+8,value+base)
  ifds.append(base+pos);links.append(base+pos+2+count*12);data.extend(b)
 struct.pack_into(endian+'I',data,4,ifds[0])
 for link,nxt in zip(links,ifds[1:]+[0]):struct.pack_into(endian+'I',data,link,nxt)
 return bytes(data)
def raw_mm(im,index):
 w,h=im.size;tags=[(254,4,[2]),(256,4,[w]),(257,4,[h]),(258,3,[8,8,8]),(259,3,[1]),(262,3,[2]),(273,4,[0]),(277,3,[3]),(278,4,[h]),(279,4,[w*h*3]),(297,3,[[2,0,1][index],3])];end=8+2+12*len(tags)+4;b=bytearray(b'MM'+struct.pack('>HIH',42,8,len(tags)));extra=bytearray();positions=[]
 for tag,typ,values in tags:
  value=struct.pack('>'+('H' if typ==3 else 'I')*len(values),*values)
  if len(value)>4:field=struct.pack('>I',end+len(extra));extra.extend(value)
  else:field=value.ljust(4,b'\0')
  positions.append((tag,len(b)+8));b.extend(struct.pack('>HHI',tag,typ,len(values))+field)
 b.extend(b'\0'*4);b.extend(extra)
 for tag,at in positions:
  if tag==273:struct.pack_into('>I',b,at,len(b))
 b.extend(im.tobytes());return bytes(b)
cases=[]
for name,codecs,be in [('mixed',['raw','packbits','tiff_lzw'],False),('deflate',['tiff_adobe_deflate']*3,False),('fax',['group4']*3,False),('big-endian',['raw']*3,True)]:
 blobs=[];pages=[]
 for i,codec in enumerate(codecs):
  im=scan(i)
  if name=='fax':im=im.convert('1',dither=Image.Dither.NONE)
  if be:raw=raw_mm(im,i)
  else:
   stream=io.BytesIO();im.save(stream,format='TIFF',compression=codec,tiffinfo={254:2,297:([2,0,1][i],3),274:6 if name=='mixed' and i==1 else 1});raw=bytearray(stream.getvalue())
   # Write authored PageNumber inline explicitly. Pillow/libTIFF's tiffinfo
   # tuple handoff produced unstable SHORT-pair values in the initial generator;
   # pixel codec bytes remain independent and unchanged by this metadata fix.
   pos=struct.unpack_from('<I',raw,4)[0];count=struct.unpack_from('<H',raw,pos)[0]
   for at in range(pos+2,pos+2+count*12,12):
    if struct.unpack_from('<H',raw,at)[0]==297:
     assert struct.unpack_from('<HI',raw,at+2)==(3,2)
     struct.pack_into('<HH',raw,at+8,[2,0,1][i],3)
   raw=bytes(raw)
  blobs.append(raw);png=f'{name}-{i+1}.png';expected=im.transpose(Image.Transpose.ROTATE_270) if name=='mixed' and i==1 else im;expected.convert('RGBA').save(out/png);pages.append(dict(png=png,width=expected.width,height=expected.height,declaredPage=[2,0,1][i],codec=codec,orientation=6 if name=='mixed' and i==1 else 1))
 (out/(name+'.tif')).write_bytes(chain(blobs,'>' if be else '<'));cases.append(dict(name=name,pages=pages))
(out/'cases.json').write_text(json.dumps(dict(cases=cases),indent=2)+'\n')
print('4 owned three-page scan documents,12 original PNG controls')
