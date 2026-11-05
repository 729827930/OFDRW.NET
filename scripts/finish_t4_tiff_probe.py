#!/usr/bin/env python3
"""Finish only affected guards after205probe fixture-name error; no repeated SDK/renderer/Java runs.
Original report/log remain. Strict Java failures still force exit1.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();report=w/'probe.json';original=report.read_bytes();r=json.loads(original);fx=root/'tests/Ofdrw.Tests/Fixtures/T4Tiff';corpus=json.loads((fx/'cases.json').read_text())
assert not r['functionalPassed']and len(r['decoded'])==225 and len(r['pairs'])==36
assert len(r['Magick']['cases'])==225 and all(v['exact']for v in r['Magick']['cases'])
assert len(r['Java']['cases'])==225 and sum(v['exact']for v in r['Java']['cases'])==84
for v in corpus['cases']:
 path=fx/(v['name']+'.tif');assert hashlib.sha256(path.read_bytes()).hexdigest()==v['sha256']
 with Image.open(w/(v['name']+'-decoded.png'))as im:actual=im.convert('RGBA').tobytes();assert im.size==(v['width'],v['height'])and hashlib.sha256(actual).hexdigest()==v['rgbaSHA256']
 with Image.open(path)as im:assert im.convert('RGBA').tobytes()==actual
for row in r['pairs']:
 stem,kind=row['label'].rsplit(' ',1);ext={'Native':'.png','RSVG':'-svg.png','Cairo':'-cairo.png'}[kind]
 with Image.open(w/(stem+ext))as left,Image.open(w/(stem+'-control'+ext))as right:assert left.size==right.size and left.convert('RGBA').tobytes()==right.convert('RGBA').tobytes()
wrong=[i for i,v in enumerate(r['calls'])if any(str(x).endswith('/bad-fill2.tif')for x in v['command'])];assert len(wrong)==1
assert r['calls'][wrong[0]]['exit']==1 and not(w/'bad.ofd').exists()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
def run(args):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append({'command':cmd,'exit':v.returncode,'expected':1,'stderr':v.stderr});assert v.returncode==1 and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
bad=fx/'bad-fill3.tif';out=w/'bad-converter-final.ofd';assert not out.exists();run(['convert-images',out,bad]);assert not out.exists()
carried=w/'bad-resource-final.ofd'
with zipfile.ZipFile(w/'source.ofd')as src,zipfile.ZipFile(carried,'x',zipfile.ZIP_DEFLATED)as dst:
 for name in src.namelist():dst.writestr(name,bad.read_bytes()if name.endswith('.tif')else src.read(name))
for command,out in [(['convert-pdf',carried],w/'bad-resource-final.pdf'),(['render',carried,1,200,160],w/'bad-resource-final.png')]:assert not out.exists();run([*command,out]);assert not out.exists()
assert all(v['exit']==v['expected']for v in r['calls']);r['functionalPassed']=True;r['strictJavaPassed']=all(v['exact']for v in r['Java']['cases']);r['passed']=r['functionalPassed']and r['strictJavaPassed'];r['completionSupplement']={'sourceReportSHA256':hashlib.sha256(original).hexdigest(),'readbackDecodedPNGs':225,'readbackSameBackendPairs':36,'affectedGuardsExecuted':3,'noSDKJavaOrPositiveRasterRepetition':True,'excludedSetupDiagnosticCallIndices':wrong,'functionalCLICalls':len(r['calls'])-len(wrong),'functionalCLISuccess':sum(v['expected']==0 for i,v in enumerate(r['calls'])if i not in wrong),'functionalExpectedRefusals':sum(v['expected']!=0 for i,v in enumerate(r['calls'])if i not in wrong),'allExecutedCLICalls':len(r['calls'])}
(w/'probe-completed.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'functionalPassed':r['functionalPassed'],'strictJavaPassed':r['strictJavaPassed'],'strictProbePassed':r['passed'],**r['completionSupplement']}));raise SystemExit(0 if r['passed']else 1)
