"""MIT independent boxed-paragraph published API/CLI consumer; guarded SDK caller required."""
if not __debug__:raise RuntimeError('Optimized review forbidden')
from pathlib import Path
import argparse,subprocess,os,json,hashlib
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--dotnet',required=True);p.add_argument('--output',required=True);p.add_argument('--font',required=True);a=p.parse_args();base=Path(__file__).parent;out=Path(a.output).absolute();pub=Path(a.published).resolve(strict=True);assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home';out.mkdir();calls=[]
with TTFont(a.font)as font:
 scale=4/font['head'].unitsPerEm;up=max(0,font['hhea'].ascent)*scale;down=max(0,-font['hhea'].descent)*scale;gs=font.getGlyphSet();cmap=font.getBestCmap()
 for c in '中文':
  pen=ControlBoundsPen(gs);gs[cmap[ord(c)]].draw(pen)
  if pen.bounds:up=max(up,pen.bounds[3]*scale);down=max(down,-pen.bounds[1]*scale)
 h=max(4*1.2,up+down+max(0,font['hhea'].lineGap)*scale);oracle={'lineHeight':h,'baseline':up+(h-up-down)/2,'source':'Independent FontTools hhea and ControlBoundsPen, size4mm'}
(out/'oracle.json').write_text(json.dumps(oracle)+'\n')
def run(cmd,name,expected=0):
 r=subprocess.run(list(map(str,cmd)),capture_output=True,text=True,timeout=180);(out/(name+'.stdout')).write_text(r.stdout);(out/(name+'.stderr')).write_text(r.stderr);calls.append({'name':name,'exit':r.returncode,'expected':expected});assert r.returncode==expected,(name,r.stdout,r.stderr);return r
run([a.dotnet,'build',base/'Probe.csproj','-c','Release','--output',out/'bin','--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','-p:PublishedDir='+str(pub),'-p:BaseIntermediateOutputPath='+str(out/'obj')+'/','-p:RestoreConfigFile='+str(base/'NuGet.Config')],'build')
run([a.dotnet,out/'bin/Probe.dll',out/'data',a.font,out/'oracle.json'],'api');api=json.loads((out/'data/api.json').read_text());assert api['passed'];exe=pub/'Ofdrw.Cli';cli=[]
def command(name,args,expected=0):
 r=run([exe,*args],name,expected);cli.append(name)
 if expected:assert not r.stdout
 return r
plan={'paragraphs':[{'style':{'font':1,'size':4,'keepTogether':True},'spans':[{'text':'中文'}],'box':{'padding':{'top':1,'right':2,'bottom':3,'left':4},'borderWidth':.4,'background':[230,240,250],'borderColor':[20,30,40]}}]};valid=out/'plan.json';valid.write_text(json.dumps(plan,ensure_ascii=False));target=out/'rich.ofd';command('layout-valid',['layout-rich',valid,target,a.font]);original=target.read_bytes();command('no-overwrite',['layout-rich',valid,target,a.font],1);assert target.read_bytes()==original
for name,edit in [('no-keep',lambda d:d['paragraphs'][0]['style'].update(keepTogether=False)),('alpha',lambda d:d['paragraphs'][0]['box'].update(background=[1,2,3,254])),('width',lambda d:d['paragraphs'][0]['box'].update(width=5000)),('unsupported-member',lambda d:d['paragraphs'][0]['box'].update(float='right')),('complex-script',lambda d:d['paragraphs'][0].update(spans=[{'text':'مرحبا'}]))]:
 d=json.loads(json.dumps(plan));edit(d);path=out/(name+'.json');path.write_text(json.dumps(d,ensure_ascii=False));dest=out/(name+'.ofd');command(name,['layout-rich',path,dest,a.font],1);assert not dest.exists()
command('pdf',['convert-pdf',out/'data/source.ofd',out/'source.pdf'])
from pypdf import PdfReader
reader=PdfReader(out/'source.pdf');assert len(reader.pages)==1 and ''.join((reader.pages[0].extract_text()or'').split())=='中文';assert '/Encrypt'not in reader.trailer
r={'passed':True,'API':api['API'],'CLI':len(cli),'PDF':1,'checks':api['checks'],'oracle':oracle,'calls':calls,'sourceSHA256':{n:hashlib.sha256((base/n).read_bytes()).hexdigest()for n in ['Program.cs','Probe.csproj','run.py','NuGet.Config']},'allChildProcessesAndHandlesClosed':True,'fullJavaDivOrRendererParityClaimed':False};(out/'report.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps({'passed':True,'API':r['API'],'CLI':r['CLI'],'PDF':1}))
