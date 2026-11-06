"""Owned MIT synthetic straight-alpha TIFF corpus. Independent byte writer; no product code.
Pillow/libTIFF-authored cases additionally cover real encoder streams. Small local output only.
"""
from pathlib import Path
import argparse,struct,zlib,json,hashlib,io
from PIL import Image,TiffImagePlugin,features
from make_lzw_tiff_fixtures import literal,predicted

def make(raw,w,h,*,endian='II',planes=False,compression=1,predictor=1,orientation=1,extra=2,extra_type=3,extra_values=None,spp=4,photo=2):
 en='<'if endian=='II'else'>';rows=2;streams=[]
 for component in(range(spp)if planes else[None]):
  data=raw[component::spp]if planes else raw;stride=1 if planes else spp;rowbytes=w*stride
  for y in range(0,h,rows):
   part=data[y*rowbytes:min(y+rows,h)*rowbytes]
   if predictor==2:part=predicted(part,stride,rowbytes)
   if compression==32773:
    encoded=b''
    for at in range(0,len(part),rowbytes):
     row=part[at:at+rowbytes]
     for c in range(0,len(row),128):seg=row[c:c+128];encoded+=bytes([len(seg)-1])+seg
    part=encoded
   elif compression==5:part=literal(part)
   elif compression in(8,32946):part=zlib.compress(part)
   streams.append(part)
 tags={256:(4,[w]),257:(4,[h]),258:(3,[8]*spp),259:(3,[compression]),262:(3,[photo]),273:(4,[0]*len(streams)),274:(3,[orientation]),277:(3,[spp]),278:(4,[rows]),279:(4,list(map(len,streams))),284:(3,[2 if planes else 1]),317:(3,[predictor]),339:(3,[1]*spp)}
 if extra is not None:tags[338]=(extra_type,extra_values if extra_values is not None else[extra])
 start=8+2+12*len(tags)+4;tail=bytearray();locations={}
 for tag,(typ,values)in sorted(tags.items()):
  data=struct.pack(en+('H'if typ==3 else'I')*len(values),*values)
  if len(data)>4:
   if (start+len(tail))%2:tail+=b'\0'
   locations[tag]=start+len(tail);tail+=data
 if(start+len(tail))%2:tail+=b'\0'
 at=start+len(tail);offsets=[]
 for stream in streams:offsets.append(at);at+=len(stream)
 tags[273]=(4,offsets)
 if 273 in locations:
  at=locations[273]-start;tail[at:at+4*len(offsets)]=struct.pack(en+'I'*len(offsets),*offsets)
 table=bytearray(struct.pack(en+'H',len(tags)))
 for tag,(typ,values)in sorted(tags.items()):
  data=struct.pack(en+('H'if typ==3 else'I')*len(values),*values);table+=struct.pack(en+'HHI',tag,typ,len(values))+(struct.pack(en+'I',locations[tag])if len(data)>4 else data.ljust(4,b'\0'))
 table+=b'\0'*4
 return endian.encode()+struct.pack(en+'HI',42,8)+table+tail+b''.join(streams)

def oriented(raw,w,h,o):
 # Direct coordinate permutation, separate from the product decoder.
 nw,nh=(h,w)if o>=5 else(w,h);out=bytearray(len(raw))
 for y in range(h):
  for x in range(w):
   dx,dy={1:(x,y),2:(w-1-x,y),3:(w-1-x,h-1-y),4:(x,h-1-y),5:(y,x),6:(h-1-y,x),7:(h-1-y,w-1-x),8:(y,w-1-x)}[o]
   out[(dy*nw+dx)*4:(dy*nw+dx+1)*4]=raw[(y*w+x)*4:(y*w+x+1)*4]
 return bytes(out),nw,nh

def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False);cases=[];bad=[]
 w,h=7,5;raw=bytes(v for i in range(w*h)for v in((i*31+20)%256,(i*17+90)%256,(i*11+3)%256,[0,1,64,128,180,254,255][i%7]))
 def add(name,data,o=1,**meta):
  expected,ew,eh=oriented(raw,w,h,o);(a.output/(name+'.tif')).write_bytes(data);Image.frombytes('RGBA',(ew,eh),expected).save(a.output/(name+'.png'));cases.append(dict(name=name,width=ew,height=eh,rgba=expected.hex(),sha256=hashlib.sha256(data).hexdigest(),**meta))
 for en in['II','MM']:
  for planes in[False,True]:
   for c in[1,32773,5,8,32946]:
    for pred in([1,2]if c in[5,8,32946]else[1]):
     name=f'{en.lower()}-p{int(planes)}-c{c}-pred{pred}';add(name,make(raw,w,h,endian=en,planes=planes,compression=c,predictor=pred),planes=planes,compression=c,predictor=pred)
 for o in range(1,9):add(f'orientation{o}',make(raw,w,h,endian='MM',planes=True,compression=8,predictor=2,orientation=o),o,orientation=o)
 for c in['raw','packbits','tiff_lzw','tiff_adobe_deflate']:
  im=Image.frombytes('RGBA',(w,h),raw);buf=io.BytesIO();info=TiffImagePlugin.ImageFileDirectory_v2();info[338]=(2,)
  if c in['tiff_lzw','tiff_adobe_deflate']:info[317]=2
  im.save(buf,format='TIFF',compression=c,tiffinfo=info);add('pillow-'+c,buf.getvalue(),encoder='Pillow/libTIFF')
 def invalid(name,data):
  f='bad-'+name+'.tif';(a.output/f).write_bytes(data);bad.append(dict(file=f,sha256=hashlib.sha256(data).hexdigest()))
 for n,kw in [('missing',dict(extra=None)),('associated',dict(extra=1)),('unspecified',dict(extra=0)),('invalid',dict(extra=3)),('long',dict(extra_type=4)),('two',dict(extra_values=[2,2])),('rgb-extra',dict(spp=3))]:invalid(n,make(raw,w,h,**kw))
 invalid('truncated-alpha-plane',make(raw,w,h,planes=True)[:-1]);invalid('truncated-deflate',make(raw,w,h,planes=True,compression=8)[:-1])
 # Independent encoder two-page straight alpha input.
 images=[Image.frombytes('RGBA',(w,h),raw),Image.frombytes('RGBA',(w,h),bytes(reversed(raw)))]
 images[0].save(a.output/'document.tif',save_all=True,append_images=images[1:],compression='raw')
 with Image.open(a.output/'document.tif')as multi:
  multi.seek(1);end=max(o+n for o,n in zip(multi.tag_v2[273],multi.tag_v2[279]))
 (a.output/'bad-document-tail.tif').write_bytes((a.output/'document.tif').read_bytes()[:end-1])
 (a.output/'manifest.json').write_text(json.dumps(dict(cases=cases,invalid=bad,document=[dict(width=w,height=h,rgba=im.tobytes().hex())for im in images],PillowVersion=Image.__version__,libtiff=features.version('libtiff')),indent=2)+'\n')
 print(json.dumps(dict(cases=len(cases),invalid=len(bad))))
if __name__=='__main__':main()
