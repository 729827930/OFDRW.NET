from pathlib import Path
import zipfile,xml.etree.ElementTree as E,json,subprocess,os
w=Path(__file__).resolve().parent;cli=w.parent/'packaged/published/Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');cases=[]
def mutated(label,part,change):
 with zipfile.ZipFile(w/'source-a.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
 r=E.fromstring(parts[part]);change(r);parts[part]=E.tostring(r);path=w/(label+'.ofd')
 with zipfile.ZipFile(path,'w')as z:
  for n,b in parts.items():z.writestr(n,b)
 return path
signed=mutated('signed','OFD.xml',lambda r:r.find(q+'DocBody').append(E.Element(q+'Signatures')))
actions=mutated('actions','Doc_0/Document.xml',lambda r:r.append(E.Element(q+'Actions')))
def run(label,plan,inputs):
 if isinstance(plan,bytes):(w/'extra-plan.json').write_bytes(plan)
 else:(w/'extra-plan.json').write_text(json.dumps(plan))
 target=w/(label+'-output.ofd');cmd=[str(cli),'edit-ofd',str(w/'extra-plan.json'),str(target),*map(str,inputs)];r=subprocess.run(cmd,capture_output=True,text=True,env=env);assert r.returncode==1 and not target.exists() and 'Unhandled exception'not in r.stderr,(label,r.returncode,r.stderr);cases.append({'case':label,'exit':r.returncode,'stderr':r.stderr.strip(),'noOutput':True})
run('signed-base',{'operations':[]},[signed]);run('signed-unused-input',{'operations':[]},[w/'source-a.ofd',signed]);run('unsupported-doc-actions',{'operations':[]},[actions]);run('bad-utf8',b'\xff',[w/'source-a.ofd']);run('unknown-metadata',{'operations':[],'metadata':{'signatures':None}},[w/'source-a.ofd']);run('duplicate-operation-property',b'{"operations":[{"action":"move","page":1,"to":2,"to":3}]}',[w/'source-a.ofd']);run('nested-plan-depth',b'{"operations":'+b'['*40+b']'*40+b'}',[w/'source-a.ofd']);run('large-plan',b' '*1048577,[w/'source-a.ofd'])
asset=w.parent/'packaged/assets/raster-work-limit.ofd';target=w/'work-cap.png';r=subprocess.run([str(cli),'render',str(asset),'1','513','513',str(target)],env=env,capture_output=True,text=True);assert r.returncode==1 and 'work limit'in r.stderr and not target.exists();cases.append({'case':'unchanged-global64Mi-work-cap','stderr':r.stderr.strip(),'noOutput':True});(w/'additional-negatives.json').write_text(json.dumps({'passed':True,'cases':cases},indent=2)+'\n');print(len(cases),'negative checks passed')
