# Reviewer-authored independent appearance/CLI/resource oracle; repository MIT license.
from pathlib import Path
import copy,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
import numpy as np
from pypdf import PdfReader
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=Path(sys.argv[1]);env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';checks=[]
def run(args,expected=0):
 r=subprocess.run(list(map(str,args)),cwd=w,env=env,capture_output=True,text=True,timeout=120);checks.append({'command':list(map(str,args)),'exit':r.returncode,'expected':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr);return r
base=repo/'artifacts/local-increment-14/independent/object-no-clip-source.ofd'
with zipfile.ZipFile(base)as z:parts={n:z.read(n)for n in z.namelist()}
pgname='Doc_0/Pages/Page_0/Content.xml';pg=E.fromstring(parts[pgname]);path=next(pg.iter(q+'PathObject'));path.attrib.update(CTM='1 0 0 1 0 0',DrawParam='913',Stroke='true');path.find(q+'AbbreviatedData').text='M 2 2 L 23 2 L 23 18 L 2 18 C';E.SubElement(path,q+'FillColor',{'Index':'1','ColorSpace':'911','Alpha':'201'})
layer=next(x for x in pg.iter(q+'Layer')if path in list(x));layer.attrib['DrawParam']='912';other=copy.deepcopy(path);other.attrib.update(ID='914',Boundary='55 40 25 20');other.remove(other.find(q+'FillColor'));layer.append(other);off=copy.deepcopy(path);off.attrib.update(ID='915',Boundary='20 65 25 20',Fill='false',Stroke='false');layer.append(off);parts[pgname]=E.tostring(pg)
r=E.fromstring(parts['Doc_0/DocumentRes.xml']);spaces=E.SubElement(r,q+'ColorSpaces');E.SubElement(spaces,q+'ColorSpace',{'ID':'910','Type':'GRAY','BitsPerComponent':'16'});cs=E.SubElement(spaces,q+'ColorSpace',{'ID':'911','Type':'RGB','BitsPerComponent':'8'});pal=E.SubElement(cs,q+'Palette');E.SubElement(pal,q+'CV').text='10 80 200';E.SubElement(pal,q+'CV').text='180 20 70';dp=next(r.iter(q+'DrawParam'));dp.attrib.update(LineWidth='1.25',Cap='Round',Join='Bevel');dp.find(q+'FillColor').attrib.clear();dp.find(q+'FillColor').attrib.update(Value='30000',Alpha='181');E.SubElement(dp,q+'StrokeColor',{'Value':'5000'});dps=r.find(q+'DrawParams');E.SubElement(dps,q+'DrawParam',{'ID':'912','Relative':'900'});E.SubElement(dps,q+'DrawParam',{'ID':'913','Relative':'912'});parts['Doc_0/DocumentRes.xml']=E.tostring(r)
doc=E.fromstring(parts['Doc_0/Document.xml']);common=doc.find(q+'CommonData');E.SubElement(common,q+'DefaultCS').text='910';common.find(q+'MaxUnitID').text='915';parts['Doc_0/Document.xml']=E.tostring(doc)
def write(name,data):
 with zipfile.ZipFile(w/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
write('appearance-own-source.ofd',parts);original=hashlib.sha256((w/'appearance-own-source.ofd').read_bytes()).hexdigest()
def action(id,**kw):return dict(action='set-appearance',page=1,object=id,**kw)
ops=[action(9,fill=[20,160,80,128],stroke=[20,40,200,191],lineWidth=2,alpha=171,visible=False),action(9,visible=True),action(8,fill=[30,50,170,201],alpha=191),action(10,alpha=128),action(915,fill=[250,0,200],stroke=[0,200,20],lineWidth=3),dict(action='duplicate',page=1,before=2),dict(action='set-appearance',page=2,object=9,alpha=0,visible=False),dict(action='transform-object',page=2,object=9,matrix=[.9,-.1,.4,1.1,-3,6]),dict(action='rotate',page=2,degrees=90)]
plan={'modificationDate':'2026-10-28','operations':ops};(w/'appearance-own-plan.json').write_text(json.dumps(plan));run([cli,'edit-ofd',w/'appearance-own-plan.json',w/'appearance-own-edited.ofd',w/'appearance-own-source.ofd']);run([cli,'edit-ofd',w/'appearance-own-plan.json',w/'appearance-own-repeat.ofd',w/'appearance-own-source.ofd']);assert(w/'appearance-own-edited.ofd').read_bytes()==(w/'appearance-own-repeat.ofd').read_bytes()
with zipfile.ZipFile(w/'appearance-own-edited.ofd')as z:out={n:z.read(n)for n in z.namelist()}
resources=[e for n,b in out.items()if n.startswith('Doc_0/Resources/')and n.endswith('.xml')for e in E.fromstring(b).iter()if'ID'in e.attrib];space={e.attrib['ID']:e for e in resources if e.tag==q+'ColorSpace'};rgbs=[e for e in space.values()if e.attrib['Type']=='RGB'and e.attrib.get('BitsPerComponent')=='8'and e.find(q+'Palette')is None];assert len(rgbs)==1;rgb=rgbs[0].attrib['ID'];assert len([e for e in resources if e.tag==q+'DrawParam'and'Relative'in e.attrib])==2
pages=[E.fromstring(out[f'Doc_0/Pages/Page_{i}/Content.xml'])for i in range(2)];p1=list(pages[0].iter(q+'PathObject'));p2=list(pages[1].iter(q+'PathObject'));assert len(p1)==len(p2)==3
for a in[p1[0],p2[0]]:
 assert a.find(q+'FillColor').attrib=={'Value':'20 160 80','ColorSpace':rgb,'Alpha':'128'};assert a.find(q+'StrokeColor').attrib=={'Value':'20 40 200','ColorSpace':rgb,'Alpha':'191'};assert a.attrib['LineWidth']=='2'and a.attrib['Fill']=='true'and a.attrib['Stroke']=='true'
assert p1[0].attrib['Alpha']=='171'and p1[0].attrib['Visible']=='true';assert p2[0].attrib['Alpha']=='0'and p2[0].attrib['Visible']=='false';assert p1[1].find(q+'FillColor')is None and'LineWidth'not in p1[1].attrib
assert p1[2].attrib['Fill']==p1[2].attrib['Stroke']=='false';assert len(pages[1].findall(q+'Content/'+q+'Layer'))==4 # template+three source layers
# Binary payloads stay exact and hiding does not remove recoverable XML/Unicode.
assert sorted(hashlib.sha256(b).hexdigest()for n,b in parts.items()if not n.endswith('.xml'))==sorted(hashlib.sha256(b).hexdigest()for n,b in out.items()if n.startswith('Doc_0/Res/'))
run([cli,'convert-pdf',w/'appearance-own-edited.ofd',w/'appearance-own-edited.pdf']);run([cli,'render',w/'appearance-own-edited.ofd',1,800,640,w/'appearance-own-native.png'])
for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',1,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/'appearance-own-edited.pdf',w/('appearance-own-'+tool)])
def composite(rgb,a):return tuple((c*a+255*(255-a)+127)//255 for c in rgb)
windows=[(28,47,38,54,composite((20,160,80),(128*171+127)//255)),(63,47,73,54,composite((117,117,117),181)),(25,69,35,74,(255,255,255)),(66,71,73,78,(255,127,127)),(77,71,83,78,(127,255,127))];errors={};pixels=0
for tool in['native','pdftocairo','pdftoppm']:
 im=np.array(Image.open(w/('appearance-own-'+tool+'.png')).convert('RGB'));maximum=0
 for x0,y0,x1,y1,color in windows:
  a=im[round((y0-20)*8):round((y1-20)*8),round((x0-10)*8):round((x1-10)*8)];maximum=max(maximum,int(np.abs(a.astype(int)-color).max()));
  if tool=='native':pixels+=a.shape[0]*a.shape[1]
 assert maximum<=(0 if tool=='native'else 1),(tool,maximum);errors[tool]=maximum
# Strict invalid patches fail without creating output.
negative=[action(10,fill=[1,2,3]),action(8,stroke=[1,2,3]),action(9,lineWidth=0),action(9,fill=[256,0,0]),action(9,alpha=-1),action(9,visible=None),action(9,fill=[1,2]),action(9,fill=None),action(9),action(99999,visible=False)]
for i,op in enumerate(negative):
 p=w/f'appearance-negative-{i}.json';p.write_text(json.dumps({'operations':[op]}));dest=w/f'appearance-negative-{i}.ofd';run([cli,'edit-ofd',p,dest,w/'appearance-own-source.ofd'],1);assert not dest.exists()
assert hashlib.sha256((w/'appearance-own-source.ofd').read_bytes()).hexdigest()==original
pdf=PdfReader(w/'appearance-own-edited.pdf',strict=True);assert len(pdf.pages)==2
report={'passed':True,'case':'own raw/visual order, GRAY16 documentDefaultCS, explicitPalette fill, inherited3levelRelativeDP, appearance-only originalordinal, lastfieldwins/zero/false,duplicate divergence,affine+rotate,paintflagsunchanged,originalbinary/sourceimmutability,deterministicoutput','safeInteriorPixels':pixels,'safeInteriorMaxChannelError':errors,'explicitRgbResources':1,'invalidPatchesNoOutput':len(negative),'sourceSHA256':original,'commands':checks};(w/'appearance-checks.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
