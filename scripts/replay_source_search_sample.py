#!/usr/bin/env python3
"""Replay only the documented local source-search sample commands in a new directory."""
import argparse,pathlib,json,hashlib,subprocess,os,shutil
p=argparse.ArgumentParser();p.add_argument('--sample',type=pathlib.Path,required=True);p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);p.add_argument('--record-initial',action='store_true');a=p.parse_args();sample=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'inputs').mkdir();report={'checks':[],'passed':False};sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
try:
 for n in ['source.ofd','edit.json']:shutil.copyfile(sample/n,w/'inputs'/n)
 commands=json.loads((sample/'commands.json').read_text());assert len(commands)==12
 for item in commands:
  args=item['args'];assert isinstance(args,list)and len(args)<=32 and all(isinstance(v,(str,int,float))for v in args)and args[0]in['search-source','convert-pdf','render','edit-ofd','merge-ofd']
  cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin'),capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if 'stdout'in item:
   out=item['stdout'];assert pathlib.Path(out).name==out and len(v.stdout.encode())<=2*1024*1024;(w/out).write_text(v.stdout)
 names=['direct.json','expanded.json','region.json','source.pdf','preview.png','edited.ofd','edited-search.json','edited.pdf','merged.ofd','merged-search.json','merged.pdf','absent.json'];actual={name:sha(w/name)for name in names};report['sha256']=actual
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert actual==json.loads((sample/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
