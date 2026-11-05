#!/usr/bin/env python3
"""Independent ZIP subtree oracle and published CLI/PDF/native workflow.
No SDK, browser, downloads or Java dependency. Run DraftDirectoryRemovalTests first.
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
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,PATH=str(w/'empty'),DOTNET_ROOT=str(a.dotnet_root.resolve()))
assets=a.assets.resolve()/'directory-removal'
r=dict(passed=False,calls=[],removed=[],retained=[],pdfPages=0,pairs=[],versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']},wholeLibraryVisualPassed=False)
def run(args,ok=True):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120)
 r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expectedSuccess=ok,stderr=v.stderr));assert(v.returncode==0)==ok,(args,v.stdout,v.stderr);return v.stdout
def parts(p):
 with zipfile.ZipFile(p)as z:
  assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()))
  return {n:z.read(n)for n in z.namelist()}
def write(p,rows):
 with zipfile.ZipFile(p,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in rows.items():z.writestr(n,b)
def compare(label,x,y):
 with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
 with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
 assert sx==sy;diff=[abs(i-j)for i,j in zip(bx,by)];row=dict(label=label,differentChannels=sum(d!=0 for d in diff),maxChannelError=max(diff),tolerance=0);r['pairs'].append(row);assert not any(diff),row
try:
 source=parts(assets/'source.ofd');actual=parts(assets/'updated.ofd');prefix='废弃资源/'
 expected={n:b for n,b in source.items()if not n.startswith(prefix)}
 assert actual==expected
 r['removed']=[dict(path=n,bytes=len(b),sha256=hashlib.sha256(b).hexdigest())for n,b in source.items()if n not in expected]
 r['retained']=[dict(path=n,sha256=hashlib.sha256(b).hexdigest())for n,b in actual.items()]
 assert any(n.startswith('废弃资源2/')for n in actual)
 control=w/'control.ofd';write(control,expected)
 report=json.loads(run(['remove-draft-directory',assets/'source.ofd','','废弃资源',w/'cli.ofd']))
 assert parts(w/'cli.ofd')==expected and (w/'cli.ofd').read_bytes()==(assets/'updated.ofd').read_bytes()
 removal=report['removal'];assert removal['Location']=='废弃资源'
 assert removal['RemovedParts']==sorted(n for n in source if n.startswith(prefix)and not n.endswith('/'))
 assert removal['RemovedExplicitDirectories']==sorted(n[:-1]for n in source if n.startswith(prefix)and n.endswith('/'))
 assert removal['BytesRemoved']==sum(len(source[n])for n in removal['RemovedParts'])
 assert report['referencesRepaired'] is False and report['secureErasure'] is False and report['arbitraryOFDGraphValidated'] is False
 for i,name in enumerate(['missing','OFD.xml','..','/废弃资源','废弃资源/层','废弃资源2/','']):
  dest=w/f'refused-{i}.ofd';run(['remove-draft-directory',assets/'source.ofd','',name,dest],False);assert not dest.exists()
 # Existing destination and malformed/signed source must fail without replacing sentinel bytes.
 sentinel=w/'exists.ofd';sentinel.write_bytes(b'caller-owned');run(['remove-draft-directory',assets/'source.ofd','','废弃资源',sentinel],False);assert sentinel.read_bytes()==b'caller-owned'
 ns='{http://www.ofdspec.org/2016}';signed=dict(source);xml=E.fromstring(signed['OFD.xml']);E.SubElement(xml.find(ns+'DocBody'),ns+'Signatures').text='Signatures.xml';signed['OFD.xml']=E.tostring(xml);write(w/'signed.ofd',signed)
 run(['remove-draft-directory',w/'signed.ofd','','废弃资源',w/'signed-output.ofd'],False);assert not(w/'signed-output.ofd').exists()
 # The API is deliberately raw: deleting a required subtree succeeds but cannot claim a valid OFD graph.
 run(['remove-draft-directory',assets/'source.ofd','Doc_0','Pages',w/'broken.ofd'])
 run(['convert-pdf',w/'broken.ofd',w/'broken.pdf'],False);assert not(w/'broken.pdf').exists()
 texts=['中文测试','中文表单']
 for name,path,expectedtext in [('source',assets/'source.ofd',texts),('actual',assets/'updated.ofd',texts),('control',control,texts),('edited',assets/'edited.ofd',texts),('merged',assets/'merged.ofd',texts*2)]:
  pdf=w/f'{name}.pdf';run(['convert-pdf',path,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(expectedtext)
  for i,(page,text)in enumerate(zip(reader.pages,expectedtext),1):
   assert(page.extract_text()or'').strip()==text,(name,i,page.extract_text());r['pdfPages']+=1
   run(['render',path,i,120,80,w/f'{name}-{i}.png'])
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','120','-scale-to-y','80',str(pdf),str(w/f'{name}-{i}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  for suffix in ['', '-cairo']:
   compare(f'actual/control/{page}{suffix}',w/f'actual-{page}{suffix}.png',w/f'control-{page}{suffix}.png')
   compare(f'actual/source/{page}{suffix}',w/f'actual-{page}{suffix}.png',w/f'source-{page}{suffix}.png')
 for page,other,index in [(1,'edited',1),(2,'edited',2),(3,'actual',1),(4,'actual',2)]:
  for suffix in ['', '-cairo']:compare(f'merge/{page}{suffix}',w/f'merged-{page}{suffix}.png',w/f'{other}-{index}{suffix}.png')
 assert not list((w/'clean').iterdir());r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
