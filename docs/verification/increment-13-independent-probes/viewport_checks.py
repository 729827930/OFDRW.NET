# Original authored source-viewport oracle, repository MIT license.
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,json,subprocess,os,numpy as np
from PIL import Image
work=Path(__file__).resolve().parent;cli=work.parent/'packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';records=[]
def run(cmd):
 r=subprocess.run(list(map(str,cmd)),env=env,capture_output=True,text=True);assert r.returncode==0,(cmd,r.stderr)
for label,physical,application in [('physical-only','40 20 20 20','30 10 40 50'),('empty-intersection','0 0 20 20','30 20 30 30')]:
 with zipfile.ZipFile(work/'source.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
 page=E.fromstring(parts['Doc_0/Pages/Page_0/Content.xml']);page.find(q+'Area/'+q+'PhysicalBox').text=physical;page.find(q+'Area/'+q+'ApplicationBox').text=application;parts['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page);source=work/(label+'-source.ofd')
 with zipfile.ZipFile(source,'w')as z:
  for n,b in parts.items():z.writestr(n,b)
 plan=work/(label+'.json');plan.write_text(json.dumps({'operations':[{'action':'overlay','page':1,'source':2,'sourcePage':1,'dx':20,'dy':20}]}));out=work/(label+'.ofd');run([cli,'edit-ofd',plan,out,work/'host.ofd',source]);run([cli,'render',out,1,400,300,work/(label+'.png')]);run([cli,'convert-pdf',out,work/(label+'.pdf')]);a=np.array(Image.open(work/(label+'.png')).convert('RGB'));yy,xx=np.indices((300,400));x=20+(xx+.5)/5;y=30+(yy+.5)/5;app=(x>=25)&(x<85)&(y>=35)&(y<75);expected=np.full((300,400,3),255,dtype=np.uint8);expected[app]=(10,40,180);fg=app&(x>=70)&(x<90)&(y>=55)&(y<75);expected[fg]=(220,180,20)
 if label=='physical-only':
  visible=app&(x>=60)&(x<80)&(y>=40)&(y<60);expected[visible]=((np.array([200,20,10])*128+expected[visible].astype(int)*127+127)//255).astype(np.uint8)
 mask=np.ones((300,400),dtype=bool)
 for left,top,right,bottom in[(28,38,78,48),(52,45,80,57)]:mask&=~((x>=left-.5)&(x<=right+.5)&(y>=top-.5)&(y<=bottom+.5))
 for e in[25,85,70,90,60,80]:mask&=abs(x-e)>.25
 for e in[35,75,55,40,60]:mask&=abs(y-e)>.25
 error=int(np.abs(a.astype(int)-expected.astype(int))[mask].max());assert error==0,(label,error);results={}
 for tool in['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',400,'-scale-to-y',300,work/(label+'.pdf'),work/(label+'-'+tool)]);b=np.array(Image.open(work/(label+'-'+tool+'.png')).convert('RGB'));err=int(np.abs(b.astype(int)-expected.astype(int))[mask].max());assert err<=1,(label,tool,err);results[tool]=err
 records.append({'case':label,'nativeAnalyticMaxError':error,'pdfAnalyticInteriorMaxError':results,'retainedHostGlobalApplication':True,'sourcePhysicalAndApplicationIntersection':True,'analyticalPixels':int(mask.sum())})
(work/'viewport-checks.json').write_text(json.dumps({'passed':True,'records':records},indent=2)+'\n');print(json.dumps(records))
