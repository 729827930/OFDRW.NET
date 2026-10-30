#!/usr/bin/env python3
"""The twelve documented CharDirection sample commands, actual outputs and exact hashes."""
import argparse,json,os,subprocess,shutil,hashlib
from pathlib import Path
p=argparse.ArgumentParser()
for n in ['sample','published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
p.add_argument('--record-initial',action='store_true');a=p.parse_args();root=Path(__file__).resolve().parent.parent;s=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'inputs').mkdir();report={'passed':False,'checks':[]}
try:
 for n in ['edit.json','replace.json']:shutil.copyfile(s/n,w/'inputs'/n)
 commands=json.loads((s/'commands.json').read_text());assert len(commands)==12;env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
 for command in commands:
  args=command['args'];assert args[0]in['create-direction-sample','convert-pdf','render','extract-region','edit-ofd','merge-ofd'];cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*[str(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf')if x=='{font}'else x for x in args]];v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,timeout=180);report['checks'].append({'command':cmd,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if 'stdout'in command:
   name=command['stdout'];assert Path(name).name==name and len(v.stdout.encode())<=2*1024**2;(w/name).write_text(v.stdout)
 names=['source.ofd','source.pdf','preview.png','second.png','anchors.json','edited.ofd','edited.pdf','rotated.png','replaced.ofd','replaced.pdf','merged.ofd','merged.pdf'];report['sha256']={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in names}
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert report['sha256']==json.loads((s/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
