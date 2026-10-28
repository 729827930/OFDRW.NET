# Independent effective-alpha/wire snapshot control; repository MIT license.
from pathlib import Path
import json,subprocess,os,zipfile,xml.etree.ElementTree as E
import numpy as np
from PIL import Image
w=Path(__file__).resolve().parent/'final-wire';repo=Path('/workspace/OFDRW.NET');cli=repo/'artifacts/local-increment-18/canonical-final/published/Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';ids=json.loads((w/'api-checks.json').read_text())['ids'];env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');commands=[]
with zipfile.ZipFile(w/'scope-alias.ofd')as z:p={n:z.read(n)for n in z.namelist()}
changed=False
for name,b in list(p.items()):
 if name.startswith('Doc_0/Annots/')and name not in['Doc_0/Annots/OfdrwNet-Annotations.xml','Doc_0/Annots/OfdrwNet-RGB.xml']:
  try:r=E.fromstring(b)
  except E.ParseError:continue
  if r.tag!=q+'PageAnnot':continue
  for a in r:
   path=a.find(q+'Appearance/'+q+'PathObject');assert path is not None and int(path.attrib['Alpha'])in[128,255];assert int(path.find(q+'FillColor').attrib.get('Alpha',255))==255
   if int(a.attrib['ID'])==ids['red']:path.attrib['Alpha']='128';path.find(q+'FillColor').attrib['Alpha']='128';changed=True
  p[name]=E.tostring(r)
assert changed
with zipfile.ZipFile(w/'dual-alpha.ofd','w',zipfile.ZIP_DEFLATED)as z:
 for name,b in p.items():z.writestr(name,b)
def run(args):
 r=subprocess.run(list(map(str,args)),env=env,cwd=w,capture_output=True,text=True,timeout=90);assert r.returncode==0,(args,r.stderr);commands.append({'command':list(map(str,args)),'exit':r.returncode});return r
r=json.loads(run([cli,'inspect-annots',w/'dual-alpha.ofd']).stdout);target=next(a for d in r for page in d['Pages']for a in page['Annotations']if a['ID']==ids['red']);assert target['Rectangle']['Color']['Alpha']==64
run([cli,'render',w/'dual-alpha.ofd',1,800,640,w/'dual-alpha-native.png']);run([cli,'convert-pdf',w/'dual-alpha.ofd',w/'dual-alpha.pdf','--flatten-annotations'])
for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/'dual-alpha.pdf',w/('dual-alpha-'+tool)])
expected=[(c*64+255*191+127)//255 for c in[200,20,60]];errors={}
for tool in['native','pdftocairo','pdftoppm']:
 image=np.array(Image.open(w/('dual-alpha-'+tool+'.png')).convert('RGB'));error=int(np.abs(image[160:180,160:180].astype(int)-expected).max());assert error<=1,(tool,error);errors[tool]=error
report={'passed':True,'producerFillAlpha255AndPathAlphaEffectiveVerified':True,'inputColorAlpha':128,'inputPathAlpha':128,'apiEffectiveAlpha':64,'expectedRGB':expected,'checkedInteriorPixels':400,'maxChannelError':errors,'noEffectiveAlphaDoubleApplied':True,'commands':commands};(w/'dual-alpha-check.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
