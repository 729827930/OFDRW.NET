# Original independent clockwise pixel/coordinate oracle; repository MIT license.
from pathlib import Path
import subprocess,os,json,re,zipfile,xml.etree.ElementTree as E,numpy as np
from PIL import Image,ImageChops,ImageFilter,ImageStat
from pypdf import PdfReader
work=Path(__file__).resolve().parent;cli=work.parent/'packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';records=[]
def run(cmd):
 r=subprocess.run(list(map(str,cmd)),env=env,capture_output=True,text=True);assert r.returncode==0,(cmd,r.stderr)
def mul(m,c):
 a,b,d,e,x,y=m;aa,bb,dd,ee,xx,yy=c;return[a*aa+b*dd,a*bb+b*ee,d*aa+e*dd,d*bb+e*ee,x*aa+y*dd+xx,x*bb+y*ee+yy]
def origins(pdf,height):
 page=PdfReader(pdf).pages[0];cm=[1,0,0,1,0,0];stack=[];new=True;out=[]
 for v,op in page.get_contents().operations:
  if op==b'q':stack.append(cm[:])
  elif op==b'Q':cm=stack.pop()
  elif op==b'cm':cm=mul(list(map(float,v)),cm)
  elif op==b'BT':new=True
  elif op==b'Tm':tm=list(map(float,v))
  elif op==b'TJ'and new:out.append([20+(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,30+height-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72]);new=False
 return out
for angle,k,w,h in[(90,-1,300,400),(180,2,400,300),(270,1,300,400)]:
 label='own-rotate-'+str(angle);plan=work/(label+'.json');plan.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':angle}]}));
 if not(work/(label+'.ofd')).exists():run([cli,'edit-ofd',plan,work/(label+'.ofd'),work/'above.ofd'])
 if not(work/(label+'.png')).exists():run([cli,'render',work/(label+'.ofd'),1,w,h,work/(label+'.png')])
 if not(work/(label+'.pdf')).exists():run([cli,'convert-pdf',work/(label+'.ofd'),work/(label+'.pdf')])
 expected=np.rot90(np.array(Image.open(work/'above-native.png')),k);a=np.array(Image.open(work/(label+'.png')));nativeExact=bool(np.array_equal(a,expected));nativeDelta=np.abs(a.astype(int)-expected.astype(int))
 def transform(x,y):return{90:(110-y,x+10),180:(120-x,120-y),270:(y-10,130-x)}[angle]
 wanted=[transform(*p)for p in[(28,45),(52,52)]];actual=origins(work/(label+'.pdf'),h/5);error=float(np.max(np.abs(np.array(actual)-np.array(wanted))));assert error<1e-10
 with zipfile.ZipFile(work/(label+'.ofd'))as z:
  page=E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml'));area=page.find(q+'Area');original={'PhysicalBox':(20,30,80,60),'ApplicationBox':(25,35,60,40),'ContentBox':(26,36,58,38),'BleedBox':(21,31,78,58)}
  for name,(x,y,bw,bh)in original.items():
   corners=[transform(xx,yy)for xx,yy in[(x,y),(x+bw,y),(x+bw,y+bh),(x,y+bh)]];xmin=min(p[0]for p in corners);ymin=min(p[1]for p in corners);expected_box=[xmin,ymin,max(p[0]for p in corners)-xmin,max(p[1]for p in corners)-ymin];assert np.max(np.abs(np.array(list(map(float,area.find(q+name).text.split())))-expected_box))<1e-10
 rec={'angle':angle,'nativeFullRGBExactSourceQuarterTurn':nativeExact,'nativeUnequalChannels':int(np.count_nonzero(nativeDelta)),'nativeMaxChannel':int(nativeDelta.max()),'nativeRGBMAE':float(nativeDelta.mean()),'all4AreaBoxesCorrect':True,'pdfWorldOrigins':actual,'expectedWorldOrigins':wanted,'maxOriginErrorMm':error,'renderers':{}}
 for tool in['pdftocairo','pdftoppm']:
  prefix=work/(label+'-'+tool);run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,work/(label+'.pdf'),prefix]);actual_im=Image.open(str(prefix)+'.png').convert('RGB');source=Image.open(work/('above-'+tool+'.png')).convert('RGB');ex=source.transpose({90:Image.Transpose.ROTATE_270,180:Image.Transpose.ROTATE_180,270:Image.Transpose.ROTATE_90}[angle]);a=np.array(actual_im.convert('L'))<245;b=np.array(ex.convert('L'))<245;union=np.count_nonzero(a|b);inter=np.count_nonzero(a&b);da=np.array(actual_im.convert('L').point(lambda v:255 if v<245 else 0).filter(ImageFilter.MaxFilter(3)))>0;db=np.array(ex.convert('L').point(lambda v:255 if v<245 else 0).filter(ImageFilter.MaxFilter(3)))>0;outside=(np.count_nonzero(a&~db)+np.count_nonzero(b&~da))/union;delta=ImageChops.difference(actual_im,ex);mae=sum(ImageStat.Stat(delta).mean)/3;r={'threshold':245,'iou':inter/union,'outside1px':outside,'rgbMAE':mae,'maxChannel':int(np.array(delta).max())};assert r['iou']>=.95 and outside<.005 and mae<=.5,r;rec['renderers'][tool]=r
 records.append(rec)
(work/'rotation-checks.json').write_text(json.dumps({'functionalAndPdfChecksPassed':True,'allNativeByteExact':all(x['nativeFullRGBExactSourceQuarterTurn']for x in records),'scope':'Own previously composed CJK+TTF source-scene with foreground template/alpha/clip/layerDP; all3angles, all4area boxes, native exact quarter-turn, PDF text origins and independent source-PDF pixel rotation. Existing coloredclip245 gate, not original rich128gate.','records':records},indent=2)+'\n');print(json.dumps(records))
