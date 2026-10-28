# Original owned derivative budget control; repository MIT license.
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,subprocess,json,os
w=Path(__file__).resolve().parent;repo=w.parents[2];q='{http://www.ofdspec.org/2016}';cli=w.parent/'packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet')
with zipfile.ZipFile(repo/'artifacts/samples/increment-10/native-text-clips.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
root=E.fromstring(parts['Doc_0/Pages/Page_0/Content.xml']);g=next(e for e in root.iter()if e.find(q+'Clips')is not None);g.find(q+'Clips').set('TransFlag','true');g.set('CTM','65 6.5 10.4 52 1 0');parts['Doc_0/Pages/Page_0/Content.xml']=E.tostring(root);source=w/'unbalanced-true-segment-budget.ofd'
with zipfile.ZipFile(source,'w')as z:
 for n,b in parts.items():z.writestr(n,b)
plan=w/'unbalanced-rotation.json';plan.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':90}]}));rotated=w/'unbalanced-true-rotated.ofd';r=subprocess.run([str(cli),'edit-ofd',str(plan),str(rotated),str(source)],env=env,capture_output=True,text=True);assert r.returncode==0,r.stderr;records=[]
for label,path,width,height in[('source',source,400,300),('rotated',rotated,300,400)]:
 output=w/('unbalanced-'+label+'.png');r=subprocess.run([str(cli),'render',str(path),'1',str(width),str(height),str(output)],env=env,capture_output=True,text=True);assert r.returncode==1 and 'segment limit'in r.stderr and not output.exists();records.append({'case':label,'handledExit':r.returncode,'stderr':r.stderr.strip(),'noOutput':True})
(w/'segment-budget-negative.json').write_text(json.dumps({'passed':True,'scope':'True clip uses original65x52ImageCTM plus shear, deliberately large stroked CJK geometry. Both source and quarter-rotated native renders retain unchanged200ksegment refusal with handled exit1/no output; not claimed supported positive rendering.','records':records},indent=2)+'\n');print(json.dumps(records))
