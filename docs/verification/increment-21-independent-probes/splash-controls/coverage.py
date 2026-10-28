from pathlib import Path
import json,subprocess,math
import numpy as np
from PIL import Image
from pypdf import PdfWriter
from pypdf.generic import DictionaryObject,NameObject,FloatObject,DecodedStreamObject
work=Path(__file__).resolve().parent
reports=[]
for variant in ['microrect','generic-grid-ties','generic-inset']:
 writer=PdfWriter();page=writer.add_blank_page(width=128,height=128);states=DictionaryObject();page[NameObject('/Resources')]=DictionaryObject({NameObject('/ExtGState'):states});ops=[];cases=[]
 for color_index,(name,rgb,alpha)in enumerate([('black',(0,0,0),255),('green',(0,90,0),255),('red',(120,0,0),255),('blue-alpha',(0,50,180),191)]):
  state=NameObject('/A'+str(color_index));states[state]=DictionaryObject({NameObject('/ca'):FloatObject(alpha/255)})
  for a,b in [(1,1),(1,2),(1,3),(1,4),(2,2),(2,3),(2,4),(3,3),(3,4),(4,4)]:
   index=len(cases);x=2+index%12*10;y=2+index//12*10;inset=1/64 if variant=='generic-inset' else 0;fw=a/4-inset;fh=b/4-inset
   if variant=='microrect':path=f'{x} {128-y-fh} {fw} {fh} re'
   else:
    vertices=[(x-2,y-2),(x+fw,y-2),(x+fw,y+fh),(x-1,y+fh),(x-1,y+3),(x-2,y+3)];path=' '.join(f'{vx} {128-vy} '+('m' if i==0 else 'l')for i,(vx,vy)in enumerate(vertices))+' h'
   ops.append(f'q {state} gs '+' '.join(str(v/255)for v in rgb)+' rg '+path+' f Q');cases.append({'kind':'rectangleIntersection','rgb':rgb,'alpha':alpha,'color':name,'x':x,'y':y,'area':fw*fh,'quarterGridPrediction':a*b})
  for vertices in [[(.03125,.042),(.91,.037),(.087,.953)],[(.061,.073),(.929,.117),(.153,.899)]]:
   index=len(cases);x=2+index%12*10;y=2+index//12*10;area=abs(sum(vertices[j][0]*vertices[(j+1)%3][1]-vertices[(j+1)%3][0]*vertices[j][1]for j in range(3)))/2
   def inside(px,py):
    cross=[(vertices[(j+1)%3][0]-vertices[j][0])*(py-vertices[j][1])-(vertices[(j+1)%3][1]-vertices[j][1])*(px-vertices[j][0])for j in range(3)];assert all(abs(c)>1e-12 for c in cross);return all(c>0 for c in cross)or all(c<0 for c in cross)
   n=sum(inside((u+.5)/4,(v+.5)/4)for u in range(4)for v in range(4));path=' '.join(f'{x+vx} {128-y-vy} '+('m' if j==0 else 'l')for j,(vx,vy)in enumerate(vertices))+' h';ops.append(f'q {state} gs '+' '.join(str(v/255)for v in rgb)+' rg '+path+' f Q');cases.append({'kind':'triangle','rgb':rgb,'alpha':alpha,'color':name,'x':x,'y':y,'area':area,'quarterGridPrediction':n})
 stream=DecodedStreamObject();stream.set_data(('\n'.join(ops)+'\n').encode());page[NameObject('/Contents')]=writer._add_object(stream);pdf=work/(variant+'.pdf');writer.write(pdf);images={}
 for tool,scale in [('splash1x',128),('cairo1x',128),('splash8x',1024)]:
  binary='/usr/bin/pdftocairo' if tool=='cairo1x' else '/usr/bin/pdftoppm';subprocess.run([binary,'-singlefile','-png','-scale-to-x',str(scale),'-scale-to-y',str(scale),str(pdf),str(work/(variant+'-'+tool))],check=True,capture_output=True)
  image=Image.open(work/(variant+'-'+tool+'.png')).convert('RGB')
  if scale==1024:image=image.resize((128,128),Image.Resampling.BOX);image.save(work/(variant+'-splash8x-BOX.png'))
  images[tool]=np.asarray(image)
 for c in cases:
  def predicted(coverage):return[round(255-(255-v)*(c['alpha']/255)*coverage)for v in c['rgb']]
  c['linearAreaPrediction']=predicted(c['area']);c['discreteGammaPrediction']=predicted((c['quarterGridPrediction']/16)**1.5);c['observed']={name:im[c['y'],c['x']].tolist()for name,im in images.items()};c['gammaPredictionMaxError']=max(abs(v-p)for v,p in zip(c['observed']['splash1x'],c['discreteGammaPrediction']))
 r={'variant':variant,'cases':cases};(work/(variant+'.json')).write_text(json.dumps(r,indent=2)+'\n');reports.append(r)
rect=[c for c in reports[-1]['cases']if c['kind']=='rectangleIntersection'];tri=[c for c in reports[-1]['cases']if c['kind']=='triangle'];r={'scope':'Authored straight-edge vector PDF, no font/image/curve/Type3 code. Original rich failure threshold/reference/input unchanged.','cases':40,'fourColorsIncludingAlpha191':True,'genericInsetRectangleGammaMaxError':max(c['gammaPredictionMaxError']for c in rect),'cairoLinearAreaMaxError':max(max(abs(v-p)for v,p in zip(c['observed']['cairo1x'],c['linearAreaPrediction']))for c in rect),'splashLinearAreaMaxError':max(max(abs(v-p)for v,p in zip(c['observed']['splash1x'],c['linearAreaPrediction']))for c in rect),'triangleModelMaxError':max(c['gammaPredictionMaxError']for c in tri),'interpretation':'The selected generic-path controls reproduce discrete nonlinear backend coverage independently of fonts, glyph cache and curve geometry. This is a demonstrated contributor, not proof of the complete internal rasterizer algorithm. Triangle prediction fails and direct microrect fastpath behaves differently; both controls retained. Do not geometrically bias/darken correct PDF to compensate one renderer.','historicalRichWideSplashAccepted':False};assert r['genericInsetRectangleGammaMaxError']<=1 and r['cairoLinearAreaMaxError']<=1;(work/'coverage-diagnosis.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps(r))
