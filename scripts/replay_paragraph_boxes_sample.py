#!/usr/bin/env python3
"""Replay the licensed Chinese paragraph-box sample in an otherwise fresh directory."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,json,os,shutil,subprocess
p=argparse.ArgumentParser()
for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
p.add_argument('--sample',type=Path,default=Path(__file__).resolve().parents[1]/'samples/documents/paragraph-boxes');p.add_argument('--record-initial',action='store_true');a=p.parse_args();root=Path(__file__).resolve().parents[1];sample=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'inputs').mkdir();font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';report=dict(passed=False,checks=[])
try:
 for name in['input.json','narrow-input.json','edit.json']:shutil.copyfile(sample/name,w/'inputs'/name)
 commands=json.loads((sample/'commands.json').read_text());assert len(commands)==12
 for item in commands:
  args=[str(font)if v=='@FONT@'else str(v)for v in item['args']];assert args[0]in['layout-rich','convert-pdf','render','edit-ofd','merge-ofd','search-source-spans'];cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*args];v=subprocess.run(cmd,cwd=w,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin'),capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=v.returncode,stderr=v.stderr));assert v.returncode==0,(cmd,v.stdout,v.stderr)
  if 'stdout'in item:
   n=item['stdout'];assert Path(n).name==n;(w/n).write_text(v.stdout)
 names=['generated.ofd','source.pdf','source.png','narrow.ofd','narrow.pdf','edited.ofd','rotated.png','edited.pdf','merged.ofd','merged.pdf','merged.png','matches.json'];hashes={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in names};report['sha256']=hashes
 if a.record_initial:report['initialHashesOnlyNotReplayAcceptance']=True
 else:assert hashes==json.loads((sample/'expected-outputs.json').read_text());report['passed']=True
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
