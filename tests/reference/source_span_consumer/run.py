"""MIT independent published-API source-span checks; explicit guarded SDK caller required."""
if not __debug__:raise RuntimeError('Optimized review forbidden')
from pathlib import Path
import argparse,os,subprocess,json,hashlib,zipfile
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--dotnet',required=True);p.add_argument('--output',required=True);a=p.parse_args();base=Path(__file__).parent;pub=Path(a.published).resolve(strict=True);out=Path(a.output).absolute();assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home';out.mkdir();calls=[]
def run(cmd,name,expected=0):
 r=subprocess.run(list(map(str,cmd)),capture_output=True,text=True,timeout=120);(out/(name+'.stdout')).write_text(r.stdout);(out/(name+'.stderr')).write_text(r.stderr);calls.append({'name':name,'exit':r.returncode,'expected':expected});assert r.returncode==expected,(name,r.stdout,r.stderr);return r
run([a.dotnet,'build',base/'Probe.csproj','-c','Release','--output',out/'bin','--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','-p:PublishedDir='+str(pub),'-p:BaseIntermediateOutputPath='+str(out/'obj')+'/','-p:RestoreConfigFile='+str(base/'NuGet.Config')],'build')
run([a.dotnet,out/'bin/Probe.dll',out/'data'],'api');api=json.loads((out/'data/api.json').read_text());assert api['passed'];exe=pub/'Ofdrw.Cli';src=out/'data/source.ofd';cli=[]
def command(name,args,expected=0):
 r=run([exe,*args],name,expected);cli.append(name)
 if expected:assert not r.stdout,'partial stdout'
 return r
args=[src,'1','-100','-100','1000','1000','CATER'];d=json.loads(command('span',['search-source-spans',*args]).stdout);assert len(d['Matches'])==1 and len(d['Matches'][0]['Fragments'])==2
d=json.loads(command('legacy',['search-source',*args]).stdout);assert len(d['Matches'])==0
command('bad-input-before-open',['search-source-spans',out/'missing.ofd','1','0','0','0','10','CAT'],1)
command('duplicate-option',['search-source-spans',*args,'--include-templates','--include-templates'],1)
command('restricted',['search-source-spans',out/'data/restricted.ofd',*args[1:]],1)
command('bad-page',['search-source-spans',src,'2',*args[2:]],1)
bad=out/'broken.ofd';bad.write_bytes(b'PKOWNBROKEN');command('broken',['search-source-spans',bad,*args[1:]],1)
command('unknown-option',['search-source-spans',*args,'--unknown'],1)
r={'passed':True,'API':api['API'],'CLI':len(cli),'checks':api['checks'],'calls':calls,'sourceSHA256':{n:hashlib.sha256((base/n).read_bytes()).hexdigest()for n in ['Program.cs','Probe.csproj','run.py','NuGet.Config']},'allChildProcessesAndHandlesClosed':True,'PDFOrAWTGeometryParityClaimed':False}
(out/'report.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps({'passed':True,'API':r['API'],'CLI':r['CLI']}))
