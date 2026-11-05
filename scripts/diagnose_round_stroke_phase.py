#!/usr/bin/env python3
"""Independent round-stroke CTM/baked SVG controls. Original strict failures remain failures."""
if not __debug__:raise RuntimeError("Assertions required")
from pathlib import Path
import sys,json,xml.etree.ElementTree as E,argparse,ctypes,ctypes.util
from PIL import Image
parser=argparse.ArgumentParser();parser.add_argument('--work-dir',type=Path,required=True);args=parser.parse_args();root=Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
w=args.work_dir.resolve();w.mkdir(exist_ok=False);r=[]
raw='M 8 12 Q 30 3 50 24 C 40 38 15 38 8 24';baked='M 66 16 Q 84 60 42 100 C 14 80 14 30 42 16'
for name,d1,d2,cap,join in [('original',raw,baked,'round','round'),('butt-bevel',raw,baked,'butt','bevel'),('line-round','M 8 12 L 50 24','M 66 16 L 42 100','round','round'),('line-butt','M 8 12 L 50 24','M 66 16 L 42 100','butt','bevel'),('q-round','M 8 12 Q 30 3 50 24','M 66 16 Q 84 60 42 100','round','round'),('b-round','M 50 24 C 40 38 15 38 8 24','M 42 100 C 14 80 14 30 42 16','round','round')]:
 for kind,d,m,width in [('ctm',d1,'matrix(0 2 -2 0 120 30)',2),('baked',d2,'translate(30 30)',4)]:
  s=f'<svg xmlns="http://www.w3.org/2000/svg" width="320" height="400" viewBox="0 0 160 200"><rect width="160" height="200" fill="white"/><path d="{d}" transform="{m}" fill="none" stroke="rgb(20,60,210)" stroke-width="{width}" stroke-opacity="0.5490196078431373" stroke-linecap="{cap}" stroke-linejoin="{join}"/></svg>'
  p=w/f'{name}-{kind}.svg';p.write_text(s);render(p,p.with_suffix('.png'))
 x=Image.open(w/f'{name}-ctm.png').convert('RGB');y=Image.open(w/f'{name}-baked.png').convert('RGB');delta=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r.append(dict(name=name,channels=sum(v!=0 for v in delta),max=max(delta),tolerance=0))
versions={}
for name in ['cairo','rsvg-2']:
 lib=ctypes.CDLL(ctypes.util.find_library(name))
 if name=='cairo':lib.cairo_version_string.restype=ctypes.c_char_p;versions[name]=lib.cairo_version_string().decode()
 else:versions[name]='.'.join(str(ctypes.c_uint.in_dll(lib,'rsvg_'+n+'_version').value)for n in ['major','minor','micro'])
result=dict(kind='Independent minimal SVG, Q retained directly; no OFD/product conversion',versions=versions,pairs=r,strictPassed=all(x['channels']==0 for x in r),scope='Only this installed librsvg/Cairo, bounded inputs. Not all implementations or exclusion of product bugs.')
(w/'result.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result));sys.exit(0 if result['strictPassed']else 1)
