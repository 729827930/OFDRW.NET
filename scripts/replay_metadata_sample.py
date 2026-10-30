#!/usr/bin/env python3
"""Consume the small owned business-metadata sample in a fresh directory."""
import argparse, json, subprocess, os, hashlib, shutil
from pathlib import Path
p=argparse.ArgumentParser()
for name in ['sample','published','dotnet-root','work-dir']:p.add_argument('--'+name,type=Path,required=True)
p.add_argument('--record-initial',action='store_true');a=p.parse_args();sample=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'inputs').mkdir()
report={'passed':False,'checks':[]}
try:
 for name in ['source.ofd','edit.json']:shutil.copyfile(sample/name,w/'inputs'/name)
 commands=json.loads((sample/'commands.json').read_text());assert len(commands)==10
 env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
 for command in commands:
  args=command['args'];assert args[0]in['inspect-metadata','inspect','convert-pdf','render','edit-ofd','merge-ofd']and len(args)<=12
  cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*args];v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,timeout=120)
  report['checks'].append({'command':cmd,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if 'stdout'in command:
   path=command['stdout'];assert Path(path).name==path and len(v.stdout.encode())<=2*1024*1024;(w/path).write_text(v.stdout)
 names=['source-info.json','source.pdf','preview.png','edited.ofd','edited-info.json','edited.pdf','rotated.png','merged.ofd','merged-info.json','merged.pdf']
 report['sha256']={name:hashlib.sha256((w/name).read_bytes()).hexdigest()for name in names}
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert report['sha256']==json.loads((sample/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
