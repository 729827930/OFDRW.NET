# Small bounded output-amplification probe, repository MIT license.
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,subprocess,os,json
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=repo/'artifacts/local-increment-14/packaged-bounded/published/Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';uri='urn:owned:'+('x'*32768);E.register_namespace('foreign',uri)
with zipfile.ZipFile(repo/'artifacts/local-increment-13/independent/tie-exact-sample-center.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
r=E.fromstring(parts['Doc_0/Pages/Page_0/Content.xml']);layer=r.find(q+'Content/'+q+'Layer');layer.clear();layer.set('ID','2')
for i in range(64):layer.append(E.Element('{'+uri+'}Unknown',{'ID':str(100+i)}))
parts['Doc_0/Pages/Page_0/Content.xml']=E.tostring(r);path=w/'inspect-large-shared-namespace.ofd'
with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
 for n,b in parts.items():z.writestr(n,b)
r=subprocess.run([str(cli),'inspect-objects',str(path),'1'],env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet'),capture_output=True,timeout=30);report={'exit':r.returncode,'inputPageXMLBytes':len(parts['Doc_0/Pages/Page_0/Content.xml']),'sharedNamespaceCharacters':len(uri),'objects':64,'stdoutBytes':len(r.stdout),'stderr':r.stderr.decode(errors='replace'),'scope':'Only64nodes/32KiBURI bounded control; no huge/OOM case executed. New inspect cap4096objects does not bound expanded namespace output.'};(w/'inspect-namespace-output-fixed.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
