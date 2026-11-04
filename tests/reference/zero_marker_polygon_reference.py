"""Independent exact integer sampling of the167 plain-case regular polygon.

Isolates the retained native circular-flattening limit; it never substitutes
for the original ideal-circle reference or changes its zero tolerance gate.
"""
from pathlib import Path
from fractions import Fraction
import math,json,sys
from PIL import Image

def reference():
 radius=2;density=4;scale=math.sqrt((density*8)**2+(density*8)**2);angle=2*math.acos(1-.15/(radius*scale));count=math.ceil(2*math.pi/angle);assert count==55
 vertices=[(Fraction.from_float(10+radius*math.cos(2*math.pi*i/count)),Fraction.from_float(10+radius*math.sin(2*math.pi*i/count)))for i in range(count)]
 denominator=max(v.denominator for p in vertices for v in p);assert denominator%64==0;points=[(int(x*denominator),int(y*denominator))for x,y in vertices];edges=[(bx-ax,by-ay,ax,ay)for (ax,ay),(bx,by)in zip(points,points[1:]+points[:1])];data=bytearray([255])*(160*120*3);boundary=0
 for y in range(28,52):
  for x in range(28,52):
   covered=0
   for sy in range(8):
    for sx in range(8):
     px=(16*x+2*sx+1)*(denominator//64);py=(16*y+2*sy+1)*(denominator//64);values=[dx*(py-ay)-dy*(px-ax)for dx,dy,ax,ay in edges];boundary+=any(v==0 for v in values);covered+=all(v>0 for v in values)
   shade=(255*(64-covered)+32)//64;at=(y*160+x)*3;data[at:at+3]=bytes([shade])*3
 return bytes(data),dict(circleSegments=count,sourceRadiusMm=radius,pixelsPerMm=density,nativeSamplesPerPixel=8,flatteningErrorNativeSampleUnits=.15,nominalSagittaMm=radius*(1-math.cos(math.pi/count)),boundarySampleCount=boundary,arithmetic='exact integers from binary64 vertices and rational native sample positions')

if __name__=='__main__':
 actual=Path(sys.argv[1]);out=Path(sys.argv[2]);assert not out.exists();data,report=reference();Image.frombytes('RGB',(160,120),data).save(out)
 with Image.open(actual)as im:observed=im.convert('RGB').tobytes()
 diff=[abs(a-b)for a,b in zip(data,observed)];report.update(differentChannels=sum(x!=0 for x in diff),maxChannelError=max(diff),passed=data==observed,scope='Only this tested plain native case; original ideal-circle96/max8 gate remains false')
 out.with_suffix('.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2));sys.exit(0 if report['passed']else 1)
