"""Owned MIT unsigned Gray16 corpus; independent TIFF writer and float sRGB oracle.
Product uses integer thresholds, not this formula. No SDK or network required.
"""
from pathlib import Path
import argparse,struct,zlib,json,hashlib,io,math
from PIL import Image,TiffImagePlugin,features
from make_lzw_tiff_fixtures import literal
from generate_rgba_tiff import oriented

def srgb(v):
 x=v/65535;return int(math.floor(255*(12.92*x if x<=.0031308 else 1.055*x**(1/2.4)-.055)+.5))
def make(values,w,h,*,endian='II',compression=1,predictor=1,photo=1,orientation=1,format=1,extra=None,maximum=65535):
 en='<'if endian=='II'else'>';rows=2;streams=[]
 for y in range(0,h,rows):
  seq=[]
  for yy in range(y,min(y+rows,h)):
   row=values[yy*w:(yy+1)*w];seq.extend([(v-row[x-1])%65536 if predictor==2 and x else v for x,v in enumerate(row)])
  part=struct.pack(en+'H'*len(seq),*seq);rowbytes=w*2
  if compression==32773:
   encoded=b''
   for at in range(0,len(part),rowbytes):
    row=part[at:at+rowbytes]
    for c in range(0,len(row),128):seg=row[c:c+128];encoded+=bytes([len(seg)-1])+seg
   part=encoded
  elif compression==5:part=literal(part)
  elif compression in(8,32946):part=zlib.compress(part)
  streams.append(part)
 tags={256:(4,[w]),257:(4,[h]),258:(3,[16]),259:(3,[compression]),262:(3,[photo]),273:(4,[0]*len(streams)),274:(3,[orientation]),277:(3,[1]),278:(4,[rows]),279:(4,list(map(len,streams))),280:(3,[0]),281:(3,[maximum]),284:(3,[1]),317:(3,[predictor]),339:(3,[format])}
 if extra is not None:tags[338]=(3,[extra])
 start=8+2+12*len(tags)+4;tail=bytearray();locations={}
 for tag,(typ,vs)in sorted(tags.items()):
  data=struct.pack(en+('H'if typ==3 else'I')*len(vs),*vs)
  if len(data)>4:
   if(start+len(tail))%2:tail+=b'\0'
   locations[tag]=start+len(tail);tail+=data
 at=start+len(tail);offsets=[]
 for stream in streams:offsets.append(at);at+=len(stream)
 tags[273]=(4,offsets)
 if 273 in locations:
  at=locations[273]-start;tail[at:at+4*len(offsets)]=struct.pack(en+'I'*len(offsets),*offsets)
 table=bytearray(struct.pack(en+'H',len(tags)))
 for tag,(typ,vs)in sorted(tags.items()):
  data=struct.pack(en+('H'if typ==3 else'I')*len(vs),*vs);table+=struct.pack(en+'HHI',tag,typ,len(vs))+(struct.pack(en+'I',locations[tag])if len(data)>4 else data.ljust(4,b'\0'))
 table+=b'\0'*4
 return endian.encode()+struct.pack(en+'HI',42,8)+table+tail+b''.join(streams)

def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False);cases=[];bad=[];w,h=7,5
 values=([0,1,10,128,255,256,257,32768,65534,65535,1024,2048,4096,8192,16384,50000,12345]*3)[:w*h]
 def add(name,data,photo=1,o=1,**meta):
  raw=bytes(c for v in values for c in [srgb(65535-v if photo==0 else v)]*3+[255]);expected,ew,eh=oriented(raw,w,h,o);(a.output/(name+'.tif')).write_bytes(data);Image.frombytes('RGBA',(ew,eh),expected).save(a.output/(name+'.png'));cases.append(dict(name=name,width=ew,height=eh,rgba=expected.hex(),samples=values,photo=photo,orientation=o,sha256=hashlib.sha256(data).hexdigest(),**meta))
 for en in['II','MM']:
  for photo in[0,1]:
   for c in[1,32773,5,8,32946]:
    for pred in([1,2]if c in[5,8,32946]else[1]):add(f'{en.lower()}-p{photo}-c{c}-pred{pred}',make(values,w,h,endian=en,photo=photo,compression=c,predictor=pred),photo,compression=c,predictor=pred)
 for o in range(1,9):add(f'orientation{o}',make(values,w,h,endian='MM',compression=8,predictor=2,orientation=o),o=o)
 im=Image.frombytes('I;16',(w,h),struct.pack('<'+'H'*len(values),*values))
 for c in['raw','packbits','tiff_lzw','tiff_adobe_deflate']:
  buf=io.BytesIO();info=TiffImagePlugin.ImageFileDirectory_v2()
  if c in['tiff_lzw','tiff_adobe_deflate']:info[317]=2
  im.save(buf,format='TIFF',compression=c,tiffinfo=info);add('pillow-'+c,buf.getvalue(),encoder='Pillow/libTIFF')
 for name,kwargs in [('signed',dict(format=2)),('float',dict(format=3)),('extra',dict(extra=2)),('max255',dict(maximum=255)),('photo-rgb',dict(photo=2)),('fax',dict(compression=4)),('raw-predictor',dict(predictor=2))]:
  file='bad-'+name+'.tif';(a.output/file).write_bytes(make(values,w,h,**kwargs));bad.append(file)
 (a.output/'bad-truncated.tif').write_bytes(make(values,w,h,compression=8)[:-1]);bad.append('bad-truncated.tif')
 im.save(a.output/'document.tif',save_all=True,append_images=[im],compression='tiff_adobe_deflate')
 with Image.open(a.output/'document.tif')as multi:multi.seek(1);end=max(o+n for o,n in zip(multi.tag_v2[273],multi.tag_v2[279]))
 (a.output/'bad-document-tail.tif').write_bytes((a.output/'document.tif').read_bytes()[:end-1])
 (a.output/'all-values.tif').write_bytes(make(list(range(65536)),256,256,compression=8,predictor=2))
 sweep=bytes(map(srgb,range(65536)));(a.output/'all-values.gray8').write_bytes(sweep)
 (a.output/'manifest.json').write_text(json.dumps(dict(cases=cases,invalid=bad,allValuesSha256=hashlib.sha256(sweep).hexdigest(),PillowVersion=Image.__version__,libtiff=features.version('libtiff'),policy='Unsigned full-range linear intensity; inverse for MinIsWhite before IEC sRGB transfer and nearest8bit quantization'),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),invalid=len(bad))))
if __name__=='__main__':main()
