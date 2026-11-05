#!/usr/bin/env python3
"""Keep original strict comparisons, then separately test opt-in quadrant sampling."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,subprocess,sys
from pathlib import Path
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(passed=False,calls=[],quadrantPairs=[],defaultWholeVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr)
try:
 command=[sys.executable,str(root/'scripts/acceptance_multi_path_annotations.py'),'--published',str(a.published.resolve()),'--assets',str(a.assets.resolve()),'--work-dir',str(w/'original'),'--dotnet-root',str(a.dotnet_root.resolve())]
 v=subprocess.run(command,cwd=root,capture_output=True,text=True,timeout=600);report['originalProbeExit']=v.returncode;original=json.loads((w/'original/result.json').read_text());report['originalStrict']=original;assert v.returncode in [0,1] and original['semanticPassed']
 files={'source':(a.assets.resolve()/'multi-path-annotations/source.ofd',w/'original/body.ofd'),'edited':(w/'original/edited.ofd',w/'original/edited-body.ofd'),'crop':(w/'original/crop.ofd',w/'original/crop-body.ofd'),'merged':(w/'original/merged-actual.ofd',w/'original/merged-control.ofd'),'baked-geometry':(w/'original/edited.ofd',w/'original/baked-body.ofd')}
 for pair in original['pairs']:
  if pair['backend']!='Native':continue
  label,number=pair['label'].split('/');page=int(number);actual,control=files[label]
  with Image.open(w/f'original/{label}-actual-{page}.png')as image:width,height=image.size
  outputs=[]
  for kind,source in [('actual',actual),('control',control)]:
   path=w/f'{label}-{kind}-{page}.png';run(['render',source,page,width,height,path,'--round-strokes','quadrants']);outputs.append(path)
  with Image.open(outputs[0])as x,Image.open(outputs[1])as y:
   x=x.convert('RGB');y=y.convert('RGB');assert x.size==y.size;delta=[abs(i-j)for i,j in zip(x.tobytes(),y.tobytes())];report['quadrantPairs'].append(dict(label=pair['label'],differentChannels=sum(d!=0 for d in delta),maxChannelError=max(delta),tolerance=0))
 source=files['source'][0];legacy=w/'explicit-legacy.png';run(['render',source,1,200,160,legacy,'--round-strokes','legacy']);assert legacy.read_bytes()==(w/'original/source-actual-1.png').read_bytes()
 for suffix in [['--round-strokes','unknown'],['--round-strokes','quadrants','--round-strokes','legacy'],['--round-strokes']]:
  output=w/'sentinel.png';output.write_bytes(b'unchanged');run(['render',source,1,200,160,output,*suffix],1);assert output.read_bytes()==b'unchanged'
 report['passed']=all(p['differentChannels']==0 for p in report['quadrantPairs']);report['defaultWholeVisualPassed']=original['passed']
finally:(w/'result.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(optInPassed=report['passed'],defaultWholeVisualPassed=report['defaultWholeVisualPassed'],calls=len(report['calls']),pairs=report['quadrantPairs'])));sys.exit(0 if report['passed']else 1)
