#!/usr/bin/env python3
"""Owned orientation vectors: existing codec fixtures, independent Pillow pixel permutation.
No .NET decoder used; retained original fixtures are never modified.
"""
import hashlib,json,struct
from pathlib import Path
from PIL import Image
BASE=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures';OUT=BASE/'OrientedTiff'
SOURCES={'rgb':'Tiff/main.tif','planar':'PlanarTiff/main.tif','packbits':'PlanarTiff/mm-32773.tif','packed':'BilevelTiff/mm-c1-p1-w17.tif','palette':'PaletteTiff/ii-d4-c32773.tif','palette-raw':'PaletteTiff/mm-d2-c1.tif','deflate':'DeflateTiff/mm-c8-p2-pred2.tif','lzw':'LzwTiff/mm-planar-pred2.tif','fax':'Group4Tiff/vertical-1.tif'}
OPERATIONS={2:Image.Transpose.FLIP_LEFT_RIGHT,3:Image.Transpose.ROTATE_180,4:Image.Transpose.FLIP_TOP_BOTTOM,5:Image.Transpose.TRANSPOSE,6:Image.Transpose.ROTATE_270,7:Image.Transpose.TRANSVERSE,8:Image.Transpose.ROTATE_90}
def orient(data,value,kind=3,count=1):
 b=bytearray(data);endian='<'if b[:2]==b'II'else'>';at=struct.unpack_from(endian+'I',b,4)[0];n=struct.unpack_from(endian+'H',b,at)[0];entries=[bytes(b[at+2+12*i:at+14+12*i])for i in range(n)];entry=struct.pack(endian+'HHI',274,kind,count)+struct.pack(endian+('H'if kind==3 else'I'),value).ljust(4,b'\0');entries=[e for e in entries if struct.unpack_from(endian+'H',e)[0]!=274]+[entry];entries.sort(key=lambda e:struct.unpack_from(endian+'H',e)[0]);b+=b'\0'*(len(b)%2);pos=len(b);b+=struct.pack(endian+'H',len(entries))+b''.join(entries)+bytes(4);struct.pack_into(endian+'I',b,4,pos);return bytes(b)
def main():
 OUT.mkdir(exist_ok=True);rows=[]
 for name,relative in SOURCES.items():
  source=BASE/relative;png=source.with_suffix('.srgb.png')if relative.startswith('Tiff/')else source.with_suffix('.png')
  with Image.open(png)as im:base=im.convert('RGBA')
  for value in range(1,9):
   stem=f'{name}-{value}';data=orient(source.read_bytes(),value);expected=base if value==1 else base.transpose(OPERATIONS[value]);(OUT/(stem+'.tif')).write_bytes(data);expected.save(OUT/(stem+'.png'));rows.append(dict(name=stem,source=relative,orientation=value,width=expected.width,height=expected.height,sha256=hashlib.sha256(data).hexdigest()))
 source=(BASE/SOURCES['rgb']).read_bytes()
 for name,value,kind,count in [('zero',0,3,1),('nine',9,3,1),('long',6,4,1),('count',6,3,2)]: (OUT/('bad-'+name+'.tif')).write_bytes(orient(source,value,kind,count))
 (OUT/'cases.json').write_text(json.dumps(dict(cases=rows,owned=True,oracle='Existing independently authored codec PNG pixels transformed by Pillow transpose operations, not TIFF/.NET decoding'),indent=2)+'\n');print(len(rows),'orientation inputs')
if __name__=='__main__':main()
