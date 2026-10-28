# Authored independent cache/style regression; repository MIT license.
from pathlib import Path
import copy,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
import numpy as np
from PIL import Image
from pypdf import PdfReader
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=repo/'artifacts/local-increment-14/packaged-reviewed/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';checks=[]
def run(args,expected=0):
 r=subprocess.run(list(map(str,args)),cwd=w,env=env,capture_output=True,text=True,timeout=90);checks.append({'command':list(map(str,args)),'exit':r.returncode,'expected':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr);return r
with zipfile.ZipFile(w/'object-alpha-reflection-source.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
page='Doc_0/Pages/Page_0/Content.xml';pg=E.fromstring(parts[page]);layer=pg.find(q+'Content/'+q+'Layer');old=layer.find(q+'ImageObject')
def image(id,x,y,alpha,clip=False):
 a=copy.deepcopy(old);a.attrib.update(ID=str(id),Boundary=f'{x} {y} 20 10',CTM='20 0 0 10 0 0',Alpha=str(alpha))
 if clip:
  cs=E.SubElement(a,q+'Clips',{'TransFlag':'false'});c=E.SubElement(cs,q+'Clip');area=E.SubElement(c,q+'Area');p=E.SubElement(area,q+'Path',{'Stroke':'false','Fill':'true'});E.SubElement(p,q+'AbbreviatedData').text='M 0 0 L 12 0 L 12 10 L 0 10 C'
 return a
layer.insert(0,image(905,20,70,255));layer.append(image(906,20,82,191,True));layer.append(image(907,45,82,128));parts[page]=E.tostring(pg);doc=E.fromstring(parts['Doc_0/Document.xml']);doc.find(q+'CommonData/'+q+'MaxUnitID').text='907';parts['Doc_0/Document.xml']=E.tostring(doc)
def write(name,ps):
 with zipfile.ZipFile(w/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in ps.items():z.writestr(n,b)
write('shared-image-source.ofd',parts);run([cli,'edit-ofd',w/'object-alpha-reflection-plan.json',w/'shared-image-fixed.ofd',w/'shared-image-source.ofd']);run([cli,'convert-pdf',w/'shared-image-fixed.ofd',w/'shared-image-fixed.pdf']);run([cli,'render',w/'shared-image-fixed.ofd',1,800,640,w/'shared-image-fixed-native.png'])
for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/'shared-image-fixed.pdf',w/('shared-image-fixed-'+tool)])
# Safe interior windows, all share one actual PNG asset; clipped cases occur between unclipped uses.
windows=[(21,71,28,78,(255,0,0)),(31,71,38,78,(0,255,0)),(21,83,28,90,(255,64,64)),(30.5,83,31.5,90,(64,255,64)),(33,83,38,90,(255,255,255)),(46,83,53,90,(255,127,127)),(56,83,63,90,(127,255,127))]
errors={};count=0
for tool in['native','pdftocairo','pdftoppm']:
 im=np.array(Image.open(w/('shared-image-fixed-'+tool+'.png')).convert('RGB'));err=0
 for x0,y0,x1,y1,color in windows:
  a=im[round((y0-20)*8):round((y1-20)*8),round((x0-10)*8):round((x1-10)*8)];err=max(err,int(np.abs(a.astype(int)-color).max()));
  if tool=='native':count+=a.shape[0]*a.shape[1]
 assert err<=(0 if tool=='native'else 1),(tool,err);errors[tool]=err
pdf=PdfReader(w/'shared-image-fixed.pdf',strict=True);xs=pdf.pages[0]['/Resources']['/XObject'];raw=[v for v in xs.values()if v.get_object().get('/Subtype')=='/Image'];groups=[v for n,v in xs.items()if str(n).startswith('/ImGroup')];assert len(raw)==1 and len(groups)==1
assert groups[0].get_object()['/Resources']['/XObject'].raw_get('/RawImage').idnum==raw[0].idnum
# Valid PNG is encountered before a second descriptor of the same canonical path.
neg=[]
for fmt in['GIF','JPEG']:
 ps=dict(parts);r=E.fromstring(ps['Doc_0/DocumentRes.xml']);a=copy.deepcopy(r.find(q+'MultiMedias/'+q+'MultiMedia'));a.attrib.update(ID='908',Format=fmt);r.find(q+'MultiMedias').append(a);ps['Doc_0/DocumentRes.xml']=E.tostring(r);p=E.fromstring(ps[page]);next(e for e in p.iter(q+'ImageObject')if e.attrib['ID']=='907').attrib['ResourceID']='908';ps[page]=E.tostring(p);d=E.fromstring(ps['Doc_0/Document.xml']);d.find(q+'CommonData/'+q+'MaxUnitID').text='908';ps['Doc_0/Document.xml']=E.tostring(d);name='shared-image-cached-'+fmt.lower();write(name+'.ofd',ps);out=w/(name+'.pdf');run([cli,'convert-pdf',w/(name+'.ofd'),out],1);assert not out.exists();neg.append({'format':fmt,'noOutput':True})
report={'passed':True,'safeInteriorPixels':count,'maxChannelError':errors,'rawImages':len(raw),'isolatedGroups':len(groups),'sameRawImageReference':True,'cacheDeclaredTypeNegatives':neg,'commands':checks};(w/'shared-image-cache.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
