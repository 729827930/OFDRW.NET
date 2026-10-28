# Original independent owned-geometry oracle; repository MIT license.
from pathlib import Path
import subprocess,os,json,re,zipfile,xml.etree.ElementTree as E,hashlib
from PIL import Image
import numpy as np
from pypdf import PdfReader
from pypdf.generic import ContentStream
work=Path(__file__).resolve().parent;repo=work.parents[2];cli=work.parent/'packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');checks=[];ns={'o':'http://www.ofdspec.org/2016'}
def run(cmd,expected=0):
 
 if str(cmd[0])==str(cli) and str(cmd[1])=='render' and Path(cmd[-1]).exists():Path(cmd[-1]).unlink()
 r=subprocess.run(list(map(str,cmd)),cwd=work,env=env,capture_output=True,text=True,timeout=90);checks.append({'command':list(map(str,cmd)),'exit':r.returncode,'expected':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stderr);return r

def decode(path):
 r=PdfReader(path,strict=True);text=[];origins=[]
 for page in r.pages:
  fonts={}
  for name,f in page['/Resources'].get('/Font',{}).items():
   maps={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',f.get_object()['/ToUnicode'].get_object().get_data(),re.S):
    for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):maps[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
   fonts[str(name)]=maps
  cm=[1,0,0,1,0,0];stack=[];tm=None;mode=0;out=[];font=None;new=True;logical=False
  def mul(m,c):
   a,b,d,e,x,y=m;aa,bb,dd,ee,xx,yy=c;return[a*aa+b*dd,a*bb+b*ee,d*aa+e*dd,d*bb+e*ee,x*aa+y*dd+xx,x*bb+y*ee+yy]
  for v,op in page.get_contents().operations:
   if op==b'q':stack.append(cm[:])
   elif op==b'Q':cm=stack.pop()
   elif op==b'cm':cm=mul(list(map(float,v)),cm)
   elif op==b'BT':new=True
   elif op==b'Tm':tm=list(map(float,v))
   elif op==b'Tf':font=str(v[0])
   elif op==b'Tr':mode=int(v[0])
   elif op==b'TJ':
    assert mode==3;logical=True;out.append(''.join(fonts[font][b]for token in v[0]if not isinstance(token,(int,float))for b in(bytes(token)if isinstance(token,bytes)else token.original_bytes)))
    if new:origins.append([20+(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,90-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72]);new=False
   elif op==b'Do':assert not logical
  for name,f in page['/Resources'].get('/XObject',{}).items():
   obj=f.get_object()
   if obj.get('/Subtype')=='/Form':assert not any(op in[b'BT',b'ET',b'Tj',b'TJ']for _,op in ContentStream(obj,r).operations)
  text.append(''.join(out))
 return text,origins
report={'analytical':[],'text':[],'negatives':[]}
try:
 for label,behind in [('above',False),('behind',True)]:
  run([cli,'render',work/(label+'.ofd'),1,400,300,work/(label+'-native.png')]);actual=np.array(Image.open(work/(label+'-native.png')).convert('RGB'));yy,xx=np.indices((300,400));x=20+(xx+.5)/5;y=30+(yy+.5)/5;app=(x>=25)&(x<85)&(y>=35)&(y<75);expected=np.full((300,400,3),255,dtype=np.uint8);expected[app]=(10,40,180);host_fg=app&(x>=70)&(x<90)&(y>=55)&(y<75);expected[host_fg]=(220,180,20)
  if not behind:
   source_app=app&(x>=50)&(x<80)&(y>=40)&(y<70);values=expected[source_app].astype(int);expected[source_app]=((np.array([200,20,10])*128+values*127+127)//255).astype(np.uint8);green=source_app&(x>=75)&(x<85)&(y>=65)&(y<75);expected[green]=(20,160,40)
  mask=np.ones((300,400),dtype=bool)
  for a,b,c,d in [(28,38,78,48),(52,45,80,57)]:mask &= ~((x>=a-.5)&(x<=c+.5)&(y>=b-.5)&(y<=d+.5))
  # Exclude one-pixel bands at all source/host polygon edges; analytical interiors still cover most page.
  for boundary in [25,85,70,90,50,80,75]:mask &= abs(x-boundary)>.25
  for boundary in [35,75,55,40,70,65]:mask &= abs(y-boundary)>.25
  delta=np.abs(actual.astype(int)-expected.astype(int));assert delta[mask].max()==0,(label,delta[mask].max());record={'case':label,'analyticalInteriorPixels':int(mask.sum()),'nativeMaxChannelError':0,'hostApplicationAndSourceApplicationClipped':True,'templateForegroundZOrder':True,'layerDrawParamFillRGBAResolved':True}
  for tool in ['pdftocairo','pdftoppm']:
   run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',400,'-scale-to-y',300,work/(label+'.pdf'),work/(label+'-'+tool)]);pdf=np.array(Image.open(work/(label+'-'+tool+'.png')).convert('RGB'));error=int(np.abs(pdf.astype(int)-expected.astype(int))[mask].max());assert error<=1,(label,tool,error);record[tool+'AnalyticInteriorMaxError']=error
  text,origins=decode(work/(label+'.pdf'));assert text==(['AV office中文']if behind else['中文AV office']);wanted=[[52,52],[28,45]]if behind else[[28,45],[52,52]];assert np.max(np.abs(np.array(origins)-np.array(wanted)))<1e-10;report['text'].append({'case':label,'exactLogicalIncludingSpaces':text,'worldOrigins':origins,'maximumMmError':float(np.max(np.abs(np.array(origins)-np.array(wanted))))});report['analytical'].append(record)
  with zipfile.ZipFile(work/(label+'.ofd'))as z:
   doc=E.fromstring(z.read('Doc_0/Document.xml'));ids=[int(e.attrib['ID'])for n in z.namelist()if n.startswith(('Doc_0/Pages/','Doc_0/Resources/'))and n.endswith('.xml')for e in E.fromstring(z.read(n)).iter()if'ID'in e.attrib]+[int(e.attrib['ID'])for e in doc.findall('o:Pages/o:Page',ns)];assert len(ids)==len(set(ids))and max(ids)==int(doc.find('o:CommonData/o:MaxUnitID',ns).text)
 # Actual CLI placements and rejections use explicit source files; no JSON paths.
 for i,op in enumerate([{'action':'rotate','page':1,'degrees':0},{'action':'rotate','page':1,'degrees':91},{'action':'overlay','page':1,'source':2,'sourcePage':1,'behind':'false'},{'action':'overlay','page':1,'source':2,'sourcePage':1,'dx':1000001},{'action':'overlay','page':1,'source':2,'sourcePage':1,'scale':1},{'action':'overlay','page':1,'source':2,'sourcePage':1,'document':0}]):
  p=work/'negative.json';p.write_text(json.dumps({'operations':[op]}));target=work/f'negative-{i}.ofd';run([cli,'edit-ofd',p,target,work/'host.ofd',work/'source.ofd'],1);assert not target.exists();report['negatives'].append({'index':i,'noOutput':True})
 report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:report['commands']=checks;(work/'runtime-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'analyticalCases':len(report['analytical']),'commands':len(checks)}))
