#!/usr/bin/env python3
"""Replay documented source-span sample commands in a fresh local directory."""
if not __debug__:raise RuntimeError('Optimized replay forbidden')
from pathlib import Path
import argparse,hashlib,json,os,shutil,subprocess
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--dotnet-root',type=Path,required=True);p.add_argument('--work-dir',type=Path,required=True);p.add_argument('--sample',type=Path,default=Path(__file__).resolve().parent.parent/'samples/documents/source-spans');p.add_argument('--record-initial',action='store_true');a=p.parse_args();sample=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'inputs').mkdir();report=dict(passed=False,checks=[])
try:
 for name in['source.ofd','edit.json']:shutil.copyfile(sample/name,w/'inputs'/name)
 commands=json.loads((sample/'commands.json').read_text());assert len(commands)==12
 for item in commands:
  args=item['args'];assert isinstance(args,list)and 1<len(args)<=16 and all(type(v)in[str,int,float]for v in args)and args[0]in['search-source','search-source-spans','convert-pdf','render','edit-ofd','merge-ofd']
  cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin'),capture_output=True,text=True,encoding='utf-8',timeout=120);report['checks'].append(dict(command=cmd,exitCode=v.returncode,stderr=v.stderr));assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if'stdout'in item:
   name=item['stdout'];assert Path(name).name==name and len(v.stdout.encode())<=2*1024*1024;(w/name).write_text(v.stdout)
 names=['expanded.json','source.pdf','source.png','edited.ofd','edited-search.json','edited.pdf','rotated.png','merged.ofd','merged.pdf','merged.png','legacy.json','direct.json'];hashes={name:hashlib.sha256((w/name).read_bytes()).hexdigest()for name in names};report['sha256']=hashes
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert hashes==json.loads((sample/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
