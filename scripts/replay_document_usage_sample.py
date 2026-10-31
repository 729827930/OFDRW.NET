#!/usr/bin/env python3
"""Replay nine published DocUsage metadata sample calls and raw hashes."""
from pathlib import Path
import argparse,hashlib,json,subprocess
if not __debug__:raise RuntimeError('Do not disable acceptance assertions with python -O')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
p.add_argument('--sample',type=Path,default=Path(__file__).resolve().parent.parent/'samples/documents/document-usage');a=p.parse_args();sample=a.sample.resolve();work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty';empty.mkdir();font=Path(__file__).resolve().parent.parent/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'};spec=json.loads((sample/'replay.json').read_text());report={'passed':False,'commands':[],'outputs':{}}
try:
 for item in spec['commands']:
  command=[str(a.published.resolve()/'Ofdrw.Cli'),*[v.replace('$font',str(font)).replace('$sample',str(sample)).replace('$work',str(work))for v in item['args']]];r=subprocess.run(command,cwd=clean,env=env,capture_output=True,timeout=180);report['commands'].append({'command':command,'exitCode':r.returncode,'stderr':r.stderr.decode()});assert r.returncode==0,(command,r.stderr)
  if'stdout'in item:(work/item['stdout']).write_bytes(r.stdout)
 for name,h in spec['outputs'].items():
  actual=hashlib.sha256((work/name).read_bytes()).hexdigest();assert actual==h,(name,actual,h);report['outputs'][name]=actual
 from pypdf import PdfReader
 for name,count in spec['expectedPages'].items():
  pdf=PdfReader(work/(name+'.pdf'));assert len(pdf.pages)==count
  import xml.etree.ElementTree as E
  expected='EBook'if name=='source'else'EMagzine'
  assert E.fromstring(pdf.metadata['/OfdDocumentInfo0']).find('{http://www.ofdspec.org/2016}DocUsage').text==expected
  info=json.loads((work/(name+'-info.json')).read_text());assert info['Info']['DocUsage']==expected and info['DocUsageEffective']==expected
 assert not list(clean.iterdir());report['passed']=True
finally:(work/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'commands':len(report['commands']),'outputs':len(report['outputs'])}))
