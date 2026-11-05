#!/usr/bin/env python3
"""Final coordinate-guard regression and exact normal-output replay; not a visual reclassification."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess
from pathlib import Path
p=argparse.ArgumentParser()
for n in ['published','old-published','dotnet-root','source','overflow','original-work','legacy-dir','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.legacy_dir=a.legacy_dir.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home';env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,calls=[],normalOutputs=[],legacyOutputs=[],originalStrictPairsReclassified=False,browserCalls=0,push=False,deployment=False);h=lambda b:hashlib.sha256(b).hexdigest()
def run(root,args,expected):
 cmd=[str(root.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr);return v
try:
 previous=json.loads((a.original_work/'report.json').read_text());assert h(a.source.read_bytes())==previous['sourceSHA256'];r['oldAssemblySHA256']=h((a.old_published/'Ofdrw.Converter.dll').read_bytes());r['newAssemblySHA256']=h((a.published/'Ofdrw.Converter.dll').read_bytes());r['overflowInputSHA256']=h(a.overflow.read_bytes())
 run(a.old_published,['export-svg',a.overflow,1,2,w/'old-overflow.svg'],0);v=run(a.published,['export-svg',a.overflow,1,2,w/'new-overflow.svg'],1);assert not(w/'new-overflow.svg').exists()and'coordinate precision'in v.stderr
 out=w/'existing.svg';out.write_bytes(b'preserved');run(a.published,['export-svg',a.overflow,1,2,out],1);assert out.read_bytes()==b'preserved';r['newTransformedEnclosureGuardPassed']=True;r['preGuardAcceptedSameInput']=True
 for label,count,ofd in [('source',2,a.source),('merged',5,a.original_work/'merged.ofd')]:
  for page in range(1,count+1):
   name=f'{label}-{page}.svg';out=w/name;run(a.published,['export-svg',ofd,page,2,out],0);assert out.read_bytes()==(a.original_work/name).read_bytes();r['normalOutputs'].append(dict(name=name,exactBytes=True,sha256=h(out.read_bytes())))
 for file,page,frozen in [('source.ofd',1,'page-1.svg'),('source.ofd',2,'page-2.svg'),('merged.ofd',5,'merged.svg')]:
  out=w/('legacy-'+frozen);run(a.published,['export-svg',a.legacy_dir/file,page,2,out],0);assert out.read_bytes()==(a.legacy_dir/frozen).read_bytes();r['legacyOutputs'].append(dict(file=file,page=page,exactBytes=True,sha256=h(out.read_bytes())))
 assert not list((w/'clean').iterdir());r.update(passed=True,inheritedOriginalStrictPairs=previous['pairs'],inheritedProbeExit=1,scope='Final guard version rejects transformed padded extent above existing precision bound before output; old version accepted same actual OFD.7 normal and3 legacy SVG byte streams unchanged, so original two20/max5 strict failures stay false. No new rendering or visual gate pass is claimed by byte replay.')
finally:(w/'report.json').write_text(json.dumps(r,indent=2)+'\n')
print(json.dumps(dict(guardPassed=r['passed'],calls=len(r['calls']),normalByteMatches=len(r['normalOutputs']),legacyByteMatches=len(r['legacyOutputs']))))
