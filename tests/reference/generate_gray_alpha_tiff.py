"""MIT owned GrayAlpha8 corpus: independent TIFF byte writer and IEC sRGB formula."""
from pathlib import Path
import json,math,argparse
from generate_rgba_tiff import make,oriented
p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();a.output.mkdir(exist_ok=False)
w,h=7,5;raw=bytes(v for i in range(w*h)for v in((i*31)%256,[0,1,64,128,180,254,255][i%7]));cases=[]
def add(name,photo=1,o=1,**kw):
 data=make(raw,w,h,spp=2,photo=photo,orientation=o,**kw);rgba=bytearray()
 for at in range(0,len(raw),2):
  v=(255-raw[at]if photo==0 else raw[at])/255;s=12.92*v if v<=0.0031308 else 1.055*v**(1/2.4)-0.055;gray=math.floor(s*255+0.5);rgba.extend([gray]*3+[raw[at+1]])
 expected,ew,eh=oriented(bytes(rgba),w,h,o);(a.output/(name+'.tif')).write_bytes(data);cases.append(dict(name=name,width=ew,height=eh,rgba=expected.hex(),grayAlpha=raw.hex(),photo=photo,orientation=o))
for en in ['II','MM']:
 for photo in [0,1]:
  for c in [1,32773,5,8,32946]:
   for pred in ([1,2]if c in [5,8,32946]else[1]):add(f'{en}-photo{photo}-c{c}-p{pred}',photo,endian=en,compression=c,predictor=pred)
for o in range(2,9):add(f'orientation{o}',o=o,compression=8,predictor=2)
for name,kw in [('associated',dict(extra=1)),('unknown',dict(extra=0)),('missing',dict(extra=None)),('planes',dict(planes=True)),('extra-array',dict(extra_values=[2,2]))]:
 (a.output/('bad-'+name+'.tif')).write_bytes(make(raw,w,h,spp=2,photo=1,**kw))
(a.output/'manifest.json').write_text(json.dumps(dict(cases=cases),indent=2)+'\n');print(len(cases))
