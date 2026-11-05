#!/usr/bin/env python3
"""Isolated controls for already-generated PNG ICC acceptance assets; no SDK/network."""
import argparse,io,json,math,struct
from pathlib import Path
from PIL import Image,ImageCms,features
p=argparse.ArgumentParser();p.add_argument('--assets',type=Path,required=True);p.add_argument('--probe-dir',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
if not __debug__:raise RuntimeError('Assertions required')
if a.output.exists():raise ValueError('Refuse to overwrite diagnostic output')
raw=(a.assets/'linear-rgb.icc').read_bytes();source=ImageCms.ImageCmsProfile(io.BytesIO(raw));target=ImageCms.createProfile('sRGB');rows=[]
for row in json.loads((a.assets/'cases.json').read_text()):
 name=row['name'];bare=Image.open(a.assets/(name+'-bare.png')).convert('RGBA');actual=Image.open(a.probe_dir/(name+'-decoded.png')).convert('RGBA');b=bare.tobytes();v=actual.tobytes()
 expected=bytes(x if i%4==3 else math.floor(255*(12.92*x/255 if x/255<=.0031308 else 1.055*(x/255)**(1/2.4)-.055)+.5)for i,x in enumerate(b))
 isolated=ImageCms.profileToProfile(bare.convert('RGB'),source,target,renderingIntent=1,outputMode='RGB',flags=ImageCms.Flags.NOOPTIMIZE).convert('RGBA');isolated.putalpha(bare.getchannel('A'))
 def diff(data):
  assert len(data)==len(v);d=[abs(x-y)for x,y in zip(v,data)];return dict(differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0)
 rows.append(dict(name=name,analyticLinearSrgb=diff(expected),littleCmsNoOptimize=diff(isolated.tobytes())))
def matrix(blob):
 out={}
 for i in range(struct.unpack_from('>I',blob,128)[0]):
  tag,at,size=struct.unpack_from('>4sII',blob,132+i*12)
  if tag in [b'rXYZ',b'gXYZ',b'bXYZ']:out[tag.decode()]=[v/65536 for v in struct.unpack_from('>iii',blob,at+8)]
 return out
j=dict(littleCmsVersion=features.version_module('littlecms2'),scope='Authored linear-sRGB fixture only; independent scalar transfer and NOOPTIMIZE controls, not a full ICC proof',sourceMatrix=matrix(raw),littleCmsTargetMatrix=matrix(ImageCms.ImageCmsProfile(target).tobytes()),rows=rows,conclusion='Default original zero-tolerance failures remain. Target colorants differ and disabling optimization does not remove all differences; neither observation proves every cause or excludes all product defects.')
a.output.write_text(json.dumps(j,indent=2)+'\n');print(json.dumps(dict(cases=len(rows),analyticExact=sum(r['analyticLinearSrgb']['differentChannels']==0 for r in rows),noOptimizeExact=sum(r['littleCmsNoOptimize']['differentChannels']==0 for r in rows))))
