#!/usr/bin/env python3
"""Read-only numerical isolation of the new 4:4:4 encoder corpus.
A mathematical reference is not JPEG decoder conformance proof or a replacement
for frozen Pillow zero-difference gates.
"""
import argparse,io,json,sys
from pathlib import Path
import mpmath as mp
from PIL import Image
from jpeg_encoding_oracle import parse,B
p=argparse.ArgumentParser();p.add_argument('--assets',type=Path,required=True);p.add_argument('--probe',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
mp.mp.dps=60

def byte(v):return max(0,min(255,int(mp.floor(v+mp.mpf('.5')))))
def reference(data):
 d=parse(data);w,h=d['width'],d['height'];planes=[bytearray(w*h)for _ in range(3)]
 for bx,by,c,co in d['blocks']:
  q=d['quant'][0 if c==0 else 1]
  temp=[[mp.fsum(co[v*8+u]*q[v*8+u]*B[x][u]for u in range(8))for x in range(8)]for v in range(8)]
  for y in range(min(8,h-by*8)):
   for x in range(min(8,w-bx*8)):planes[c][(by*8+y)*w+bx*8+x]=byte(128+mp.fsum(B[y][v]*temp[v][x]for v in range(8)))
 out=bytearray(w*h*3)
 for i,(yy,cb,cr)in enumerate(zip(*planes)):
  cb-=128;cr-=128
  out[i*3:i*3+3]=bytes([byte(yy+mp.mpf('1.402')*cr),byte(yy-mp.mpf('.344136286')*cb-mp.mpf('.714136286')*cr),byte(yy+mp.mpf('1.772')*cb)])
 return bytes(out)
def diff(a,b):return dict(differentChannels=sum(x!=y for x,y in zip(a,b)),maxChannelError=max(abs(x-y)for x,y in zip(a,b)),tolerance=0)
r=[]
for row in json.loads((a.probe/'probe.json').read_text())['strictPixels']:
 if not row['differentChannels']or not row['label'].startswith('pattern-'):continue
 name=row['label'].split()[0];data=(a.assets/'jpeg-encoder'/(name+'.jpg')).read_bytes();ref=reference(data);managed=Image.open(a.probe/(name+'-managed.png')).convert('RGB').tobytes();pillow=Image.open(io.BytesIO(data)).convert('RGB').tobytes();r.append(dict(label=name,managedVsMathematical=diff(managed,ref),PillowVsMathematical=diff(pillow,ref)))
result=dict(precisionDecimalDigits=60,scope='Only16new patterned4:4:4 JPEGs that failed Pillow gate; no decoder conformance/source attribution proof or change to original gates',inputs=r,passed=all(x['managedVsMathematical']['differentChannels']==0 for x in r))
a.output.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(dict(inputs=len(r),managedMathematicalFailed=sum(x['managedVsMathematical']['differentChannels']!=0 for x in r),PillowMathematicalFailed=sum(x['PillowVsMathematical']['differentChannels']!=0 for x in r))))
