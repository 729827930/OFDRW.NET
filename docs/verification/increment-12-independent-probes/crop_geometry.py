from pathlib import Path
from pypdf import PdfReader
from pypdf.generic import ContentStream
import numpy as np,json
from PIL import Image
root=Path('/workspace/OFDRW.NET');work=root/'artifacts/local-increment-12/independent';inputs=root/'artifacts/local-increment-12/edit-resolved-path'
def mul(m,c):
 a,b,d,e,x,y=m;aa,bb,dd,ee,xx,yy=c;return[a*aa+b*dd,a*bb+b*ee,d*aa+e*dd,d*bb+e*ee,x*aa+y*dd+xx,x*bb+y*ee+yy]
def inspect(path,index,width,height,offset):
 page=PdfReader(path).pages[index];cm=[1,0,0,1,0,0];stack=[];objects=[]
 sx=width/float(page.mediabox.width);sy=height/float(page.mediabox.height)
 for v,op in page.get_contents().operations:
  if op==b'q':stack.append(cm[:])
  elif op==b'Q':cm=stack.pop()
  elif op==b'cm':cm=mul(list(map(float,v)),cm)
  elif op==b'Do':
   obj=page['/Resources']['/XObject'][v[0]].get_object()
   if obj['/Subtype']=='/Image':objects.append({'name':str(v[0]),'matrix':cm[:],'pixelXStart':sx*cm[4]-offset[0],'pixelXMid':sx*(cm[4]+cm[0]/2)-offset[0],'pixelXEnd':sx*(cm[4]+cm[0])-offset[0],'pixelYTop':height-sy*(cm[5]+cm[3])-offset[1],'sha256Pixels':__import__('hashlib').sha256(obj.get_data()).hexdigest()})
 return {'mediaBox':[float(x)for x in page.mediabox],'deviceScale':[sx,sy],'imageObjects':objects}
a=np.array(Image.open(inputs/'edited-2-splash-2.png').convert('RGB'));b=np.array(Image.open(inputs/'source-a-splash-1.png').convert('RGB'))[80:480,80:720];delta=np.abs(a.astype(int)-b.astype(int));q=delta.max(axis=2);ys,xs=np.where(q>1)
report={'source':inspect(inputs/'source-a.pdf',0,960,640,(80,80)),'edited':inspect(inputs/'edited.pdf',1,640,400,(0,0)),'differentPixelsOver1':int((q>1).sum()),'maxChannel':int(q.max()),'rgbMAE':float(delta.mean()),'bbox':[int(xs.min()),int(ys.min()),int(xs.max()),int(ys.max())],'largeDifferencePixels':int((q>=100).sum()),'largeDifferenceX':sorted(int(x)for x in np.unique(np.where(q>=100)[1])),'largeDifferenceYRange':[int(np.where(q>=100)[0].min()),int(np.where(q>=100)[0].max())],'observation':'Max150 occurs along internal2-pixel image color seam x239,y199..319, not crop viewport edge or general glyph displacement. Remaining glyph edge channel changes are sparse. Device-space image transform infinitesimal phase differences need isolated PDF control before asserting a complete backend cause.'};(work/'crop-geometry.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
