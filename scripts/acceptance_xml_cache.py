#!/usr/bin/env python3
"""Independent raw ZIP-part, XML, PDF and pixel checks for explicit draft XML caching.
No SDK calls, downloads, browser or arbitrary XML execution.
"""
import argparse,hashlib,importlib.metadata,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root','font']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Safe SDK environment required')
env=dict(os.environ,PATH=str(w/'empty'),DOTNET_ROOT=str(a.dotnet_root.resolve()));assets=a.assets.resolve()/'xml-cache';ns={'o':'http://www.ofdspec.org/2016'}
r=dict(passed=False,calls=[],parts=[],pdfPages=0,pairs=[],versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def normalized(data):
 e=E.fromstring(data)
 def walk(x):return(x.tag,dict(x.attrib),x.text,x.tail,[walk(c)for c in x])
 return walk(e)
def pdf(path,text):
 d=PdfReader(path,strict=True);assert len(d.pages)==len(text)
 for page,expected in zip(d.pages,text):assert(page.extract_text()or'').strip()==expected;r['pdfPages']+=1

def cairo(path,page,prefix,width=120,height=80):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(path),str(prefix)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def compare(label,x,y):
 with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
 with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
 assert sx==sy;diff=[abs(a-b)for a,b in zip(bx,by)];row=dict(label=label,differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0);r['pairs'].append(row);assert not any(diff),row
try:
 source=parts(assets/'source.ofd');updated=parts(assets/'updated.ofd');assert source.keys()==updated.keys();changed=[n for n in source if source[n]!=updated[n]];assert sorted(changed)==['Doc_0/Pages/Page_0/Content.xml','OFD.xml'];control=dict(source)
 title=E.fromstring(source['OFD.xml']);title.find('.//o:Title',ns).text='中文容器测试';control['OFD.xml']=E.tostring(title,encoding='utf-8',xml_declaration=True)
 page=E.fromstring(source['Doc_0/Pages/Page_0/Content.xml']);page.find('.//o:TextCode',ns).text='中文表单';page.find('.//o:TextObject',ns).set('Size','6');page.find('.//o:TextCode',ns).set('DeltaX','6 6 6');control['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page,encoding='utf-8',xml_declaration=True)
 for n in changed:assert normalized(control[n])==normalized(updated[n]);r['parts'].append(dict(part=n,updatedSha256=hashlib.sha256(updated[n]).hexdigest(),independentExpectedXml=True))
 for n in source:
  if n not in changed:assert source[n]==updated[n]
 r['unchangedPartCount']=len(source)-len(changed);expected=w/'independent.ofd'
 with zipfile.ZipFile(expected,'w',zipfile.ZIP_DEFLATED)as z:
  for n,data in control.items():z.writestr(n,data)
 # Existing detached snapshot CLI and new explicit cache CLI must be byte-identical.
 baseline=w/'baseline.ofd';snapshot=w/'snapshot.ofd';cached=w/'cached.ofd'
 run(['create-container-sample',a.font.resolve(),baseline,'--baseline']);run(['create-container-sample',a.font.resolve(),snapshot]);trace=json.loads(run(['create-container-sample',a.font.resolve(),cached,'--cached-xml']));assert trace['ExplicitLiveCache']and cached.read_bytes()==snapshot.read_bytes();r['cachedSnapshotArchiveBytesEqual']=True
 cp=parts(cached);bp=parts(baseline);assert'Extra/Empty/'in cp and cp['Extra/Empty/']==b''
 for n in bp:
  if n!='OFD.xml'and not n.rsplit('/',1)[-1].startswith('image-'):assert cp[n]==bp[n]
 assert E.fromstring(cp['OFD.xml']).find('.//o:Title',ns).text=='中文容器测试'
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['create-container-sample',a.font.resolve(),sentinel,'--unknown'],1);assert sentinel.read_bytes()==b'caller sentinel';run(['create-container-sample',a.font.resolve(),sentinel,'--cached-xml'],1);assert sentinel.read_bytes()==b'caller sentinel'
 fixtures=[('actual',assets/'updated.ofd',['中文表单','中文']),('control',expected,['中文表单','中文']),('cached',cached,['中文测试','中文']),('snapshot',snapshot,['中文测试','中文']),('edited',assets/'edited.ofd',['中文表单','中文']),('merged',assets/'merged.ofd',['中文表单','中文','中文表单','中文'])]
 for label,path,text in fixtures:
  run(['convert-pdf',path,w/f'{label}.pdf']);pdf(w/f'{label}.pdf',text)
  for page in range(1,len(text)+1):run(['render',path,page,120,80,w/f'{label}-{page}.png']);cairo(w/f'{label}.pdf',page,w/f'{label}-{page}-cairo')
 for label,other,count in [('actual','control',2),('cached','snapshot',2)]:
  for page in range(1,count+1):
   for backend,suffix in [('Native',''),('Cairo','-cairo')]:compare(f'{label}/{page}/{backend}',w/f'{label}-{page}{suffix}.png',w/f'{other}-{page}{suffix}.png')
 for page,other,sourcepage in [(1,'edited',1),(2,'edited',2),(3,'actual',1),(4,'actual',2)]:
  for backend,suffix in [('Native',''),('Cairo','-cairo')]:compare(f'merged/{page}/{backend}',w/f'merged-{page}{suffix}.png',w/f'{other}-{sourcepage}{suffix}.png')
 with Image.open(assets/'preview.png')as im:
  assert im.format=='PNG'and im.size==(120,80);preview=im.convert('RGB').tobytes()
 with Image.open(w/'actual-1.png')as im:assert preview==im.convert('RGB').tobytes()
 r['samplePreviewPngValidated']=True
 assert not list((w/'clean').iterdir());r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
