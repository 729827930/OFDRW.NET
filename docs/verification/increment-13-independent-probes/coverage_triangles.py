# Original reviewer diagnostic; repository MIT license. No product edits.
from pathlib import Path
from pypdf import PdfWriter
from pypdf.generic import DictionaryObject,NameObject,FloatObject,DecodedStreamObject
from PIL import Image
import numpy as np,json,random,subprocess,math,hashlib
work=Path(__file__).resolve().parent;rng=random.Random(63113)
def area(poly):return abs(sum(a[0]*b[1]-b[0]*a[1]for a,b in zip(poly,poly[1:]+poly[:1])))/2 if poly else 0

def clip(poly,axis,t,above):
 out=[]
 for a,b in zip(poly,poly[1:]+poly[:1]):
  ia=a[axis]>=t if above else a[axis]<=t;ib=b[axis]>=t if above else b[axis]<=t
  if ia:out.append(a)
  if ia!=ib:
   u=(t-a[axis])/(b[axis]-a[axis]);out.append(tuple(a[j]+u*(b[j]-a[j])for j in range(2)))
 return out

def intersecting_cells(poly):
 cells=[]
 for y in range(4):
  for x in range(4):
   p=poly[:]
   for axis,t,above in [(0,x/4,True),(0,(x+1)/4,False),(1,y/4,True),(1,(y+1)/4,False)]:p=clip(p,axis,t,above)if p else []
   if area(p)>1e-14:cells.append([x,y])
 return cells
triangles=[[(.03125,.042),(.91,.037),(.087,.953)],[(.061,.073),(.929,.117),(.153,.899)]]
while len(triangles)<24:
 tri=[(rng.randrange(32,992)/1024,rng.randrange(32,992)/1024)for _ in range(3)]
 if area(tri)>.05:triangles.append(tri)
writer=PdfWriter();page=writer.add_blank_page(width=128,height=128);states=DictionaryObject();page[NameObject('/Resources')]=DictionaryObject({NameObject('/ExtGState'):states});ops=[];cases=[]
for color_index,(name,rgb,alpha)in enumerate([('black',(0,0,0),255),('green',(0,90,0),255),('red',(120,0,0),255),('blue-alpha',(0,50,180),191)]):
 state=NameObject('/A'+str(color_index));states[state]=DictionaryObject({NameObject('/ca'):FloatObject(alpha/255)})
 for ti,poly in enumerate(triangles):
  index=len(cases);x=2+index%12*10;y=2+index//12*10;cells=intersecting_cells(poly);path=' '.join(f'{x+vx} {128-y-vy} '+('m' if j==0 else 'l')for j,(vx,vy)in enumerate(poly))+' h';ops.append(f'q {state} gs '+' '.join(str(v/255)for v in rgb)+' rg '+path+' f Q');cases.append({'triangle':ti,'color':name,'rgb':rgb,'alpha':alpha,'polygon':poly,'area':area(poly),'positiveAreaQuarterCells':cells,'x':x,'y':y})
stream=DecodedStreamObject();stream.set_data(('\n'.join(ops)+'\n').encode());page[NameObject('/Contents')]=writer._add_object(stream);pdf=work/'coverage-triangles.pdf';writer.write(pdf);images={}
for name,binary in [('splash','/usr/bin/pdftoppm'),('cairo','/usr/bin/pdftocairo')]:
 subprocess.run([binary,'-singlefile','-png','-scale-to-x','128','-scale-to-y','128',str(pdf),str(work/('coverage-triangles-'+name))],check=True,capture_output=True);images[name]=np.array(Image.open(work/('coverage-triangles-'+name+'.png')).convert('RGB'))
for c in cases:
 def predicted(coverage):return[round(255-(255-v)*(c['alpha']/255)*coverage)for v in c['rgb']]
 c['positiveCellGammaPrediction']=predicted((len(c['positiveAreaQuarterCells'])/16)**1.5);c['linearAreaPrediction']=predicted(c['area']);c['observed']={n:im[c['y'],c['x']].tolist()for n,im in images.items()};c['splashPredictionError']=max(abs(v-p)for v,p in zip(c['observed']['splash'],c['positiveCellGammaPrediction']));c['cairoLinearError']=max(abs(v-p)for v,p in zip(c['observed']['cairo'],c['linearAreaPrediction']))
report={'scope':'Bounded authored vector-only straight triangles, four colors/alpha. Independent geometric polygon-square clipping counts positive-area1/4pixel cells; not center samples. No original input/reference/gate/product changes.','seed':63113,'cases':len(cases),'stage12CounterexampleQuarterCells':[len(intersecting_cells(t))for t in triangles[:2]],'maxSplashPositiveCellGammaError':max(c['splashPredictionError']for c in cases),'casesWithin1':sum(c['splashPredictionError']<=1 for c in cases),'maxCairoLinearAreaError':max(c['cairoLinearError']for c in cases),'records':cases,'universalInternalAlgorithmClaim':False,'historicalWideRichSplashAcceptance':False};(work/'coverage-triangles.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='records'}))
