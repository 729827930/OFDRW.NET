#!/usr/bin/env python3
"""Execute the nine published-CLI axis sample commands and verify raw hashes."""
import argparse,hashlib,json,os,pathlib,subprocess
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);p.add_argument('--sample',type=pathlib.Path,default=pathlib.Path(__file__).resolve().parent.parent/'samples/documents/axis-navigation');a=p.parse_args()
sample=a.sample.resolve(strict=True);work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false'};spec=json.loads((sample/'replay.json').read_text());report={'passed':False,'commands':[],'outputs':{}}
try:
    for args in spec['commands']:
        command=[str(a.published.resolve()/'Ofdrw.Cli'),*[v.replace('$sample',str(sample)).replace('$work',str(work))for v in args]];r=subprocess.run(command,cwd=clean,env=env,capture_output=True,text=True,timeout=120);report['commands'].append({'command':command,'exitCode':r.returncode,'stderr':r.stderr});assert r.returncode==0,(command,r.stderr)
    for name,h in spec['outputs'].items():
        actual=hashlib.sha256((work/name).read_bytes()).hexdigest();assert actual==h,(name,actual,h);report['outputs'][name]=actual
    assert not list(clean.iterdir());report['passed']=True
finally:(work/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'commands':len(report['commands']),'outputs':len(report['outputs'])}))
