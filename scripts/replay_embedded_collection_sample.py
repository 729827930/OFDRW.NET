#!/usr/bin/env python3
"""Replay the documented owned sample in a clean runtime directory; no SDK or network."""
import argparse,pathlib,json,subprocess,hashlib
p=argparse.ArgumentParser()
for n in ['sample','published','dotnet-root','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
p.add_argument('--record-new-sample',action='store_true');a=p.parse_args();s=a.sample.resolve();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'PATH':str(w/'empty-path'),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','LANG':'C.UTF-8'};checks=[]
for command in json.loads((s/'commands.json').read_text()):
 args=[];stdout=None
 for value in command:
  if value.startswith('=>'):stdout=value[2:];continue
  if value=='@source':value=str(s/'source.ofd')
  elif value.startswith('@sample/'):value=str(s/value[8:])
  elif value.startswith('@out/'):value=str(w/value[5:])
  args.append(value)
 v=subprocess.run([str(exe),*args],cwd=w,env=env,capture_output=True,text=True,timeout=180);checks.append({'command':args,'exitCode':v.returncode,'stderr':v.stderr});assert v.returncode==0,(args,v.stdout,v.stderr)
 if stdout:(w/stdout).write_text(v.stdout)
names=['fonts.json','preview.png','source.pdf','edited.ofd','edited.pdf','replaced.ofd','replaced.pdf','merged.ofd','merged.pdf']
if(w/'aliases.json').is_file():names.append('aliases.json')
hashes={n:hashlib.sha256((w/n).read_bytes()).hexdigest()for n in names};expected=s/'expected-outputs.json'
if a.record_new_sample:
 assert not expected.exists(),'Never overwrite an existing sample baseline via record mode'
 expected.write_text(json.dumps(hashes,indent=2)+'\n')
assert hashes==json.loads(expected.read_text());assert(w/'source.pdf').read_bytes()==(s/'source.pdf').read_bytes()and(w/'preview.png').read_bytes()==(s/'preview.png').read_bytes()
r={'passed':True,'checks':checks,'sha256':hashes,'expectedSHA256':hashes,'sourceOFDsha256':hashlib.sha256((s/'source.ofd').read_bytes()).hexdigest(),'sampleManifestSHA256':hashlib.sha256((s/'manifest.json').read_bytes()).hexdigest()if(s/'manifest.json').exists()else None,'emptyPATH':True,'functionalReplayOnly':True,'fullLibraryVisualAcceptancePassed':False,'sdkInvoked':False,'environment':env};(w/'report.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps({'passed':True,'calls':len(checks),'outputHashes':len(hashes)}))
