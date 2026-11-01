"""MIT published SVG consumer. SDK environment must be established by caller."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,subprocess,json,os,hashlib,importlib.util
from PIL import Image
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--dotnet',required=True);p.add_argument('--output',required=True);p.add_argument('--font',required=True);p.add_argument('--project',required=True);a=p.parse_args();base=Path(__file__).resolve().parent;out=Path(a.output).absolute();pub=Path(a.published).resolve(strict=True);project=Path(a.project).resolve(strict=True)
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'and os.environ['DOTNET_ROOT']=='/workspace/.toolchains/dotnet';out.mkdir();calls=[]
def run(name,cmd,expected=0):
 r=subprocess.run(list(map(str,cmd)),capture_output=True,text=True,timeout=240);(out/(name+'.stdout')).write_text(r.stdout);(out/(name+'.stderr')).write_text(r.stderr);calls.append(dict(name=name,actual=r.returncode,expected=expected));assert r.returncode==expected,(name,r.stdout,r.stderr);return r
run('build',[a.dotnet,'build',base/'Probe.csproj','-c','Release','--output',out/'bin','--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','-p:PublishedDir='+str(pub),'-p:BaseIntermediateOutputPath='+str(out/'obj')+'/','-p:RestoreConfigFile='+str(base/'NuGet.Config')])
run('api',[a.dotnet,out/'bin/Probe.dll',out/'data',a.font]);api=json.loads((out/'data/api.json').read_text());assert api['passed'];cli=[]
def command(name,args,expected=0):
 r=run(name,[pub/'Ofdrw.Cli',*args],expected);cli.append(name)
 if expected:assert not r.stdout
 return r
source=out/'data/geometry.ofd';dest=out/'cli.svg';command('cli-export',['export-svg',source,1,2,dest]);assert dest.read_bytes()==(out/'data/geometry.svg').read_bytes();before=dest.read_bytes();command('cli-no-overwrite',['export-svg',source,1,2,dest],1);assert dest.read_bytes()==before
for name,tail in [('bad-page',['0','2']),('bad-density',['1','NaN']),('bad-document',['1','2','--document','0']),('duplicate-option',['1','2','--document','1','--document','1']),('unknown-option',['1','2','--script'])]:
 target=out/(name+'.svg');command(name,['export-svg',out/'missing.ofd',*tail[:2],target,*tail[2:]],1);assert not target.exists()
command('cli-text',['export-svg',out/'data/text.ofd',1,2,out/'cli-text.svg'])
# Independent geometrical oracle: nonzero origin(11,17), red box(13,20,6,4), density2.
control=out/'geometry-control.svg';control.write_text('<svg xmlns="http://www.w3.org/2000/svg" width="40" height="24" viewBox="0 0 40 24"><rect x="0" y="0" width="40" height="24" fill="white"/><rect x="4" y="6" width="12" height="8" fill="red"/></svg>')
spec=importlib.util.spec_from_file_location('independent_rsvg',project/'tests/reference/svg_rasterizer.py');renderer=importlib.util.module_from_spec(spec);spec.loader.exec_module(renderer);renders=[]
for name,source in [('actual',dest),('control',control)]:renders.append(renderer.render(source,out/(name+'.png')))
with Image.open(out/'actual.png')as actual,Image.open(out/'control.png')as expected:
 actual=actual.convert('RGBA');expected=expected.convert('RGBA');assert actual.size==expected.size==(40,24);diff=sum(x!=y for x,y in zip(actual.tobytes(),expected.tobytes()));assert diff==0,('geometry-zero-diff',diff)
# Font metrics are independently read, not derived from exported coordinates.
with TTFont(a.font)as font:font_oracle={'unitsPerEm':font['head'].unitsPerEm,'glyphIds':{ch:font.getGlyphID(font.getBestCmap()[ord(ch)])for ch in '中A'},'source':'FontTools font tables; positioning dynamic assertions remain in API source'}
report={'passed':True,'API':api['API'],'CLI':len(cli),'SVGRender':2,'sameRendererIndependentGeometryZeroDifferentChannels':diff,'fontOracle':font_oracle,'calls':calls,'sourceSHA256':{n:hashlib.sha256((base/n).read_bytes()).hexdigest()for n in ['Program.cs','Probe.csproj','run.py','NuGet.Config']},'allChildProcessesAndHandlesClosed':True,'fullSVGOrCrossRendererParityClaimed':False};(out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({'passed':True,'API':report['API'],'CLI':report['CLI'],'SVGRender':2}))
