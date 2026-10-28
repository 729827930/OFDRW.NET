# Original bounded algebraically equivalent diagnostic; repository MIT license.
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,subprocess,os,json,math,hashlib,numpy as np
from PIL import Image
repo=Path('/workspace/OFDRW.NET');old=repo/'artifacts/local-increment-13/independent';work=Path(__file__).resolve().parent;cli=repo/'artifacts/local-increment-13/packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';source=old/'own-rotate-90.ofd';part='Doc_0/Pages/Page_0/Content.xml';expected=np.rot90(np.array(Image.open(old/'above-native.png').convert('RGB')),-1);records=[]
with zipfile.ZipFile(source)as z:parts={n:z.read(n)for n in z.namelist()}
for label,factor in[('baseline',None),('baseline-y-zero',None),('one-code-per-scalar',None),('size-times2',2),('size-times-half',.5),('size-times3',3),('size-times7',7)]:
 data=dict(parts);root=E.fromstring(data[part]);text=next(t for t in root.iter(q+'TextObject')if ''.join(c.text or ''for c in t.findall(q+'TextCode'))=='AV office');code=text.find(q+'TextCode');matrix=list(map(float,text.attrib['CTM'].split()));before=[matrix[:],dict(text.attrib),dict(code.attrib)]
 if label=='baseline-y-zero':
  y=float(code.attrib['Y']);code.set('Y','0');matrix[4]+=matrix[2]*y;matrix[5]+=matrix[3]*y;text.set('CTM',' '.join(repr(v)for v in matrix))
 elif label=='one-code-per-scalar':
  chars=code.text;x=float(code.attrib['X']);y=float(code.attrib['Y']);dx=list(map(float,code.attrib['DeltaX'].split()));at=list(text).index(code);text.remove(code)
  for i,ch in enumerate(chars):
   c=E.Element(q+'TextCode',{'X':repr(x),'Y':repr(y)});c.text=ch;text.insert(at+i,c)
   if i<len(dx):x+=dx[i]
 elif factor is not None:
  text.set('Size',repr(float(text.attrib['Size'])*factor));matrix[:4]=[v/factor for v in matrix[:4]];text.set('CTM',' '.join(repr(v)for v in matrix))
  for c in text.findall(q+'TextCode'):
   for name in['X','Y','DeltaX','DeltaY']:
    if name in c.attrib:c.set(name,' '.join(repr(float(v)*factor)for v in c.attrib[name].split()))
 assert ''.join(c.text or ''for c in text.findall(q+'TextCode'))=='AV office'
 clips=text.find(q+'Clips');assert clips is None or clips.attrib.get('TransFlag','false')=='false'
 data[part]=E.tostring(root);path=work/(label+'.ofd')
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
  for name,b in data.items():z.writestr(name,b)
 png=work/(label+'.png');r=subprocess.run([str(cli),'render',str(path),'1','300','400',str(png)],env=env,capture_output=True,text=True);assert r.returncode==0,r.stderr;actual=np.array(Image.open(png).convert('RGB'));delta=np.abs(actual.astype(int)-expected.astype(int));native_diff=np.abs(actual.astype(int)-np.array(Image.open(old/'own-rotate-90.png').convert('RGB')).astype(int));record={'case':label,'factor':factor,'byteExactIndependentSourceRotation':bool(np.array_equal(actual,expected)),'changedPixelsVsIndependentSourceRotation':int(np.count_nonzero(delta.max(2))),'maxChannelVsIndependentSourceRotation':int(delta.max()),'rgbMAEVsIndependentSourceRotation':float(delta.mean()),'changedPixelsVsOriginalRotatedNative':int(np.count_nonzero(native_diff.max(2))),'maxChannelVsOriginalRotatedNative':int(native_diff.max()),'textLiteralPreserved':True,'ctm':matrix,'codes':[{'text':c.text,'attributes':c.attrib}for c in text.findall(q+'TextCode')]};records.append(record)
report={'scope':'Frozen increment13 native renderer, six bounded ideal-algebra-equivalent CTM/text-code regroupings plus exact baseline; same Boundary, fonts, clips, colors/alpha, page and originalreference. No coordinateepsilon or product/source/Git edits.','records':records,'originalExactControlNotOverwritten':True,'cliSHA256':hashlib.sha256(cli.read_bytes()).hexdigest()};(work/'grouping-controls.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps([{k:v for k,v in r.items()if k not in['ctm','codes']}for r in records],indent=2))
