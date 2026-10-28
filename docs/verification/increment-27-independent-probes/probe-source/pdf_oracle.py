import json,hashlib,os
from pathlib import Path
from fractions import Fraction
from pypdf import PdfReader
root=Path(__file__).resolve().parents[1];work=root/os.environ.get('OFDRW_LINK_RUNTIME','runtime-final');n=0;maximum=0
k=Fraction(360,127)
def eq(a,b):
 global n
 n+=1
 assert a==b,(a,b)
def close(a,b):
 global n,maximum
 n+=1;error=abs(float(a)-float(b));maximum=max(maximum,error);assert error<1e-10,(a,b,error)
# Explicit mathematical controls, independent of generated OFD/reader projections.
cases={
'source':(0,(20,30,100,80),(40,45,20,10),1,(-10,5,70,90),(5,30),(70,60,10,15),2),
'rotate90':(0,(20,30,80,100),(75,50,10,20),1,(-10,5,90,70),(55,20),(55,80,15,10),2),
'rotate180':(0,(20,30,100,80),(80,85,20,10),1,(-10,5,70,90),(45,70),(60,65,10,15),2),
'rotate270':(0,(20,30,80,100),(35,90,10,20),1,(-10,5,90,70),(15,60),(50,70,15,10),2),
'reflect':(0,(20,30,100,80),(70,45,20,10),1,(-10,5,70,90),(5,30),(70,60,10,15),2),
'clear-nav':(0,(20,30,80,100),(75,50,10,20),1,(-10,5,70,90),(5,30),(55,80,15,10),2),
'repeat-first':(1,(20,30,100,80),(40,45,20,10),0,(-10,5,90,70),(15,60),(70,60,10,15),3),
'named-change':(0,(20,30,100,80),(40,45,20,10),1,(-10,5,70,90),(15,40),(70,60,10,15),2)}
receipts=[]
for name,(host,box,rect,target,tbox,point,fitrect,fitpage) in cases.items():
 pdf=PdfReader(work/(name+'.pdf'),strict=True);page=pdf.pages[host];annots=[v.get_object() for v in page['/Annots']];eq(len(annots),2)
 eq(sum(len(p.get('/Annots',[])) for p in pdf.pages),2)
 for x in annots:
  eq(x['/Type'],'/Annot');eq(x['/Subtype'],'/Link');eq(list(x['/Border']),[0,0,0]);eq(x['/H'],'/I');eq(x.raw_get('/P'),page.indirect_reference)
  eq('/A' in x,False);eq('/AA' in x,False)
  dest=x['/Dest'];isxyz=dest[1]=='/XYZ';r=rect if isxyz else fitrect
  expected=[(r[0]-box[0])*k,(box[1]+box[3]-r[1]-r[3])*k,(r[0]+r[2]-box[0])*k,(box[1]+box[3]-r[1])*k]
  for actual,value in zip(x['/Rect'],expected):close(actual,value)
  eq(dest[0],pdf.pages[target if isxyz else fitpage].indirect_reference)
  if isxyz:
   eq(len(dest),5);close(dest[2],(point[0]-tbox[0])*k);close(dest[3],(tbox[1]+tbox[3]-point[1])*k);eq(type(dest[4]).__name__,'NullObject')
  else:eq(list(dest[1:]),['/Fit'])
 eq('/OpenAction' in pdf.trailer['/Root'],False);eq('/AA' in page,False)
 receipts.append({'file':name+'.pdf','sha256':hashlib.sha256((work/(name+'.pdf')).read_bytes()).hexdigest(),'annotations':len(annots)})
(root/os.environ.get('OFDRW_LINK_PDF_REPORT','pdf-final-checks.json')).write_text(json.dumps({'passed':True,'assertions':n,'files':receipts,'maximumPointError':maximum,'rationalPointsPerMm':'360/127','noGuiAcceptance':True},indent=2))
print(n,maximum)
