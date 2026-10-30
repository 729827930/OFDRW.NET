#!/usr/bin/env python3
"""Replay the twelve public sample commands in a new directory; no SDK calls."""
from pathlib import Path
import argparse,hashlib,json,os,subprocess
p=argparse.ArgumentParser();p.add_argument('--published',required=True,type=Path);p.add_argument('--dotnet-root',required=True,type=Path);p.add_argument('--work-dir',required=True,type=Path);a=p.parse_args();root=Path(__file__).resolve().parent.parent;s=root/'samples/documents/packed-png';out=a.work_dir.absolute();out.mkdir(parents=True,exist_ok=False);empty=out/'empty-path';empty.mkdir();env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false'};values={'sample':str(s),'out':str(out),'font':str(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf')};calls=[]
for command in json.loads((s/'commands.json').read_text()):
 args=[str(a.published.resolve()/'Ofdrw.Cli'),*[v.format(**values) for v in command]];v=subprocess.run(args,cwd=out,env=env,capture_output=True,text=True,timeout=240);calls.append({'command':args,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(args,v.stderr)
actual={}
for name,e in json.loads((s/'expected-outputs.json').read_text()).items():
 data=(out/name).read_bytes();assert len(data)==e['bytes'] and hashlib.sha256(data).hexdigest()==e['sha256'];actual[name]=e
assert len(calls)==12 and len(actual)==12
(out/'report.json').write_text(json.dumps({'passed':True,'commands':calls,'outputs':actual,'SDKInvoked':False,'windowsTested':False},indent=2)+'\n')
