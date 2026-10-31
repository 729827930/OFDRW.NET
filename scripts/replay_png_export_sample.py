#!/usr/bin/env python3
"""Replay bounded PNG sample commands, raw ZIP hashes and independent PNG decoding."""
from pathlib import Path
import argparse,hashlib,json,subprocess,zipfile,io
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
p.add_argument('--sample',type=Path,default=Path(__file__).resolve().parent.parent/'samples/documents/png-export');a=p.parse_args();sample=a.sample.resolve();work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty';empty.mkdir();env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');spec=json.loads((sample/'replay.json').read_text());report=dict(passed=False,commands=[],outputs={},independentPNGImages=0)
try:
 for name,h in spec['inputs'].items():assert hashlib.sha256((sample/name).read_bytes()).hexdigest()==h
 for item in spec['commands']:
  command=[str(a.published.resolve()/'Ofdrw.Cli'),*[v.replace('$sample',str(sample)).replace('$work',str(work))for v in item['args']]];v=subprocess.run(command,cwd=clean,env=env,capture_output=True,timeout=180);report['commands'].append(dict(command=command,exitCode=v.returncode,stderr=v.stderr.decode()));assert v.returncode==0,(command,v.stderr)
 for name,h in spec['outputs'].items():
  actual=hashlib.sha256((work/name).read_bytes()).hexdigest();assert actual==h;report['outputs'][name]=actual
  with zipfile.ZipFile(work/name)as z:
   assert z.testzip()is None;m=json.loads(z.read('manifest.json'));assert len(m['Pages'])==spec['independentPNGCounts'][name]
   for page in m['Pages']:
    raw=z.read(page['EntryName']);assert hashlib.sha256(raw).hexdigest()==page['SHA256']
    with Image.open(io.BytesIO(raw))as im:im.load();assert im.size==(page['Width'],page['Height'])and im.mode=='RGB';report['independentPNGImages']+=1
 assert not list(clean.iterdir());report['passed']=True
finally:(work/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
