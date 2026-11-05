#!/usr/bin/env python3
"""Independent ZIP/XML control + published PDF/native checks for scoped XML flush.
No SDK, browser, downloads or external XML execution. Run after XmlDirectoryFlushTests.
"""
import argparse,hashlib,importlib.metadata,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Safe environment required')
env=dict(os.environ,PATH=str(w/'empty'),DOTNET_ROOT=str(a.dotnet_root.resolve()))
assets=a.assets.resolve()/'directory-flush';ns={'o':'http://www.ofdspec.org/2016'}
r=dict(passed=False,calls=[],changedParts=[],unchangedParts=[],pdfPages=0,pairs=[],versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120)
 r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def parts(p):
 with zipfile.ZipFile(p)as z:
  assert z.testzip()is None
  return {n:z.read(n)for n in z.namelist()}
def model(data):
 def walk(x):return x.tag,dict(x.attrib),x.text,x.tail,[walk(c)for c in x]
 return walk(E.fromstring(data))
def cairo(pdf,page,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','120','-scale-to-y','80',str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
def compare(label,x,y):
 with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
 with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
 assert sx==sy;diff=[abs(i-j)for i,j in zip(bx,by)];row=dict(label=label,differentChannels=sum(d!=0 for d in diff),maxChannelError=max(diff),tolerance=0);r['pairs'].append(row);assert not any(diff),row
try:
 source=parts(assets/'source.ofd');actual=parts(assets/'updated.ofd');assert source.keys()==actual.keys()
 changed=[f'First/Doc_0/Pages/Page_{i}/Content.xml'for i in range(2)]
 assert sorted(k for k in source if source[k]!=actual[k])==changed
 control=dict(source)
 for part in changed:
  xml=E.fromstring(source[part]);xml.find('.//o:TextObject',ns).set('Size','5');xml.find('.//o:TextCode',ns).set('DeltaX','5 5 5');control[part]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
  assert model(control[part])==model(actual[part]);r['changedParts'].append(dict(path=part,sha256=hashlib.sha256(actual[part]).hexdigest(),independentXml=True))
 for part in source:
  if part not in changed:
   assert source[part]==actual[part];r['unchangedParts'].append(dict(path=part,sha256=hashlib.sha256(actual[part]).hexdigest()))
 expected=w/'control.ofd'
 with zipfile.ZipFile(expected,'w',zipfile.ZIP_DEFLATED)as z:
  for part,data in control.items():z.writestr(part,data)
 texts=['中文测试','中文表单']
 for name,path,expectedtext in [('source',assets/'source.ofd',texts*2),('actual',assets/'updated.ofd',texts*2),('control',expected,texts*2),('edited',assets/'edited.ofd',texts),('merged',assets/'merged.ofd',texts*2)]:
  pdf=w/f'{name}.pdf';run(['convert-pdf',path,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(expectedtext)
  for i,(page,text)in enumerate(zip(reader.pages,expectedtext),1):
   assert(page.extract_text()or'').strip()==text,(name,i,page.extract_text());r['pdfPages']+=1
   # Native export selects documents explicitly (CLI one-based document numbers).
   multi=name in ['source','actual','control'];document=(i-1)//2+1 if multi else 1;local=(i-1)%2+1 if multi else i
   pngzip=w/f'{name}-{i}.zip';run(['export-png',path,pngzip,'--document',document,'--pages',local,'--ppm','2'])
   with zipfile.ZipFile(pngzip)as z:
    assert z.testzip()is None;manifest=json.loads(z.read('manifest.json'));assert len(manifest['Pages'])==1
    info=manifest['Pages'][0];data=z.read(info['EntryName']);assert hashlib.sha256(data).hexdigest()==info['SHA256']
    (w/f'{name}-{i}.png').write_bytes(data)
   cairo(pdf,i,w/f'{name}-{i}-cairo')
 for page in range(1,5):
  for backend,suffix in [('Native',''),('Cairo','-cairo')]:compare(f'actual/control/{page}/{backend}',w/f'actual-{page}{suffix}.png',w/f'control-{page}{suffix}.png')
 for page in [3,4]:
  for backend,suffix in [('Native',''),('Cairo','-cairo')]:compare(f'outside/source/{page}/{backend}',w/f'actual-{page}{suffix}.png',w/f'source-{page}{suffix}.png')
 for page,other,index in [(1,'edited',1),(2,'edited',2),(3,'actual',3),(4,'actual',4)]:
  for backend,suffix in [('Native',''),('Cairo','-cairo')]:compare(f'merge/{page}/{backend}',w/f'merged-{page}{suffix}.png',w/f'{other}-{index}{suffix}.png')
 assert not list((w/'clean').iterdir());r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
