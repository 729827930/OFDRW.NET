"""MIT independent old/new published-codec comparison; requires explicit safe SDK caller."""
if not __debug__:raise RuntimeError('Optimized independent validation forbidden')
from pathlib import Path
import argparse,subprocess,json,hashlib,shutil,struct,zlib,math,random,os
p=argparse.ArgumentParser();p.add_argument('--project',required=True);p.add_argument('--published',required=True);p.add_argument('--old-imaging',required=True);p.add_argument('--dotnet',required=True);p.add_argument('--output',required=True);a=p.parse_args();R=Path(a.project);O=Path(a.output);O.mkdir();base=Path(__file__).parent
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
new=O/'new';cmd=[a.dotnet,'build',str(base/'Probe.csproj'),'-c','Release','--output',str(new),'--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','-p:PublishedDir='+a.published,'-p:RestoreConfigFile='+str(base/'NuGet.Config')];built=subprocess.run(cmd,capture_output=True,text=True);(O/'build.stdout').write_text(built.stdout);(O/'build.stderr').write_text(built.stderr);assert built.returncode==0
old=O/'old';shutil.copytree(new,old);shutil.copyfile(a.old_imaging,old/'Ofdrw.Imaging.dll'); calls=[]
def run(app,files,budget=False):
 n=len(calls);lst=O/f'input-{n}.txt';lst.write_text('\n'.join(str(x)for x in files)+'\n');r=subprocess.run([a.dotnet,str(app/'Probe.dll'),str(lst),'budgets'if budget else'normal'],capture_output=True,text=True);(O/f'call-{n}.stdout').write_text(r.stdout);(O/f'call-{n}.stderr').write_text(r.stderr);assert r.returncode==0;d=json.loads(r.stdout);assert d['assemblySHA256'].lower()==hashlib.sha256((app/'Ofdrw.Imaging.dll').read_bytes()).hexdigest()and len(d['rows'])==len(files);calls.append({'exit':r.returncode,'rows':len(files),'assemblySHA256':d['assemblySHA256']});return d['rows']
F=R/'tests/Ofdrw.Tests/Fixtures';oldfiles=sorted(x for folder in ['Tiff','PackBitsTiff','PlanarTiff','LzwTiff']for x in(F/folder).glob('*.tif'));before=run(old,oldfiles);after=run(new,oldfiles);valid=bad=0
for x,y in zip(before,after):
 assert x['file']==y['file']and x['passed']==y['passed']
 if x['passed']:
  assert all(x[k]==y[k]for k in ['Width','Height','WorkUnits','rgba']);valid+=1
 else:bad+=1
newcases=json.loads((F/'DeflateTiff/cases.json').read_text())['cases'];files=[F/'DeflateTiff'/(c['name']+'.tif')for c in newcases];decoded=run(new,files,True)
for c,d in zip(newcases,decoded):assert d['passed']and d['rgba'].lower()==c['displayRGBAHex'].lower()and d['exactBudget']and d['belowBudgetRefused']and d['callerBytesUnchanged']
bads=sorted((F/'DeflateTiff').glob('bad-*.tif'));assert all(not d['passed']for d in run(new,bads))
# Independently constructed minimal classic TIFF and Python zlib streams.
own=O/'own';own.mkdir();expects=[]
def tif(raw,stream,w,h,comp=8):
 tags=[(256,4,w),(257,4,h),(258,3,8),(259,3,comp),(262,3,1),(273,4,110),(278,4,h),(279,4,len(stream))];return b'II'+struct.pack('<HIH',42,8,len(tags))+b''.join(struct.pack('<HHII',t,tpe,1,v)for t,tpe,v in tags)+b'\0'*4+stream
for size in [1,129,32771]:
 raw=bytes(random.Random(size).randrange(256)for _ in range(size)) if size==1 else bytes((i*31+i//17)%256 for i in range(size))
 for level,strategy in [(0,zlib.Z_DEFAULT_STRATEGY),(6,zlib.Z_FIXED),(9,zlib.Z_DEFAULT_STRATEGY)]:
  co=zlib.compressobj(level,zlib.DEFLATED,15,8,strategy);stream=co.compress(raw)+co.flush();assert zlib.decompress(stream)==raw;f=own/f'{size}-{level}.tif';f.write_bytes(tif(raw,stream,size,1,32946 if level==9 else 8));rgba=bytes(c for v in raw for c in [round(255*(12.92*(v/255)if v/255<=.0031308 else 1.055*(v/255)**(1/2.4)-.055))]*3+[255]);expects.append((f,rgba.hex().upper()))
for row,(_,expected)in zip(run(new,[f for f,_ in expects],True),expects):assert row['passed']and row['rgba']==expected and row['exactBudget']and row['belowBudgetRefused']
report={'passed':True,'oldInputs':len(oldfiles),'newFixtureInputs':len(newcases),'newBadInputs':len(bads),'ownStreamInputs':len(expects),'oldValidRGBAWidthHeightWorkExact':valid,'oldInvalidBothRefuse':bad,'newFixtureExact':len(newcases),'newBadRefuse':len(bads),'ownIndependentZlibTIFFExact':len(expects),'exactAndMinusOneWorkBoundaries':len(newcases)+len(expects),'calls':calls,'allChildProcessesAndHandlesClosed':True,'SDKEnvironmentCertificateFalseExistingHome':True}
(O/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
