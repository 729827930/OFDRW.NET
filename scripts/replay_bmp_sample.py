#!/usr/bin/env python3
"""Run the eleven documented owned BMP sample commands from fresh output directory."""
from pathlib import Path
import argparse,json,os,subprocess,shutil,hashlib
p=argparse.ArgumentParser()
for n in ['sample','published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
p.add_argument('--record-initial',action='store_true');a=p.parse_args();r=Path(__file__).resolve().parent.parent;s=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'inputs').mkdir();report={'passed':False,'checks':[]}
try:
 for n in ['logo.bmp','bgrx.bmp','input.json','narrow-input.json','edit.json']:shutil.copyfile(s/n,w/'inputs'/n)
 env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');commands=json.loads((s/'commands.json').read_text());assert len(commands)==11
 for args in commands:
  assert args[0]in['decode-bmp','layout-table','convert-pdf','render','edit-ofd','merge-ofd'];cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*[str(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf')if arg=='{font}'else arg for arg in args]];v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,timeout=180);report['checks'].append({'command':cmd,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(cmd,v.stdout,v.stderr)
 names=['logo.png','bgrx.png','source.ofd','narrow.ofd','source.pdf','narrow.pdf','preview.png','edited.ofd','edited.pdf','merged.ofd','merged.pdf'];report['sha256']={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in names}
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert report['sha256']==json.loads((s/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
