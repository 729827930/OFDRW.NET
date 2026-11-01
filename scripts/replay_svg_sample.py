#!/usr/bin/env python3
"""Reproduce owned OFD/SVG/PDF/native sample and independent SVG previews."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,json,hashlib,subprocess,os,sys
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];s=root/'samples/documents/svg-pages';w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render
r=dict(passed=False,checks=[])
try:
 commands=json.loads((s/'commands.json').read_text());assert len(commands)==6
 for c in commands:
  c=[str(s/'source.ofd')if v=='@SOURCE@'else str(s/'edit.json')if v=='@EDIT@'else str(v)for v in c];cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*c];v=subprocess.run(cmd,cwd=w,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty')),capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,stderr=v.stderr));assert v.returncode==0,(cmd,v.stdout,v.stderr)
 for name in ['source','rotated']:render(w/(name+'.svg'),w/(name+'.png'))
 hashes={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in json.loads((s/'expected-outputs.json').read_text())};assert hashes==json.loads((s/'expected-outputs.json').read_text());r.update(passed=True,outputs=hashes,independentSVGPreviews=2,fullVisualAcceptanceClaimed=False)
finally:(w/'report.json').write_text(json.dumps(r,indent=2)+'\n')
