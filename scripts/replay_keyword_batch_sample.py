#!/usr/bin/env python3
"""Replay the small owned keyword-array sample from a clean directory."""
import argparse,pathlib,json,subprocess,os,hashlib,shutil
p=argparse.ArgumentParser();p.add_argument('--sample',type=pathlib.Path,required=True);p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);p.add_argument('--record-initial',action='store_true');a=p.parse_args();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'inputs').mkdir();report={'checks':[],'passed':False};sample=a.sample.resolve()
try:
 for name in ['source.ofd','expanded.json','direct.json','region.json','rotated.json','merged.json','edit.json']:shutil.copyfile(sample/name,w/'inputs'/name)
 commands=json.loads((sample/'commands.json').read_text());assert len(commands)==11
 for command in commands:
  args=command['args'];assert args[0]in['search-source-many','convert-pdf','render','edit-ofd','merge-ofd']and len(args)<=16;cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin'),capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if 'stdout'in command:
   out=command['stdout'];assert pathlib.Path(out).name==out and len(v.stdout.encode())<=2*1024*1024;(w/out).write_text(v.stdout)
 names=['expanded-matches.json','direct-matches.json','region-matches.json','source.pdf','preview.png','edited.ofd','rotated-matches.json','edited.pdf','merged.ofd','merged-matches.json','merged.pdf'];report['sha256']={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in names}
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert report['sha256']==json.loads((sample/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
