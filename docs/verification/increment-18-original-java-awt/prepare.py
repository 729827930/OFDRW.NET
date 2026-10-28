# Isolated test-only artifact audit. No product linkage or redistribution of JARs.
from pathlib import Path
import urllib.request,hashlib,json,zipfile,io,xml.etree.ElementTree as E
w=Path(__file__).resolve().parent;lib=w/'lib';lib.mkdir(exist_ok=True);notice=w/'notices';notice.mkdir(exist_ok=True);records=[]
def get(url,limit=16*1024*1024):
 with urllib.request.urlopen(url,timeout=25)as r:
  b=r.read(limit+1);assert len(b)<=limit;return b
def keep(name,b):
 p=notice/name;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(b);return {'path':str(p.relative_to(w)),'bytes':len(b),'sha256':hashlib.sha256(b).hexdigest()}
# GNU full-text fetch already returned proxy403; do not retry or claim obtained.
# Exact publisher POM/source AGPL headers below identify test-only dependency terms.
# No JAR redistribution or product incorporation; no full legal/provenance clearance.
for group,artifact,version,sourcepin in [('com/itextpdf','kernel','7.2.6','959ee2045c9cf516f38b72ed8457613670d714a4fce83413527299ab34c0f2fd'),('com/itextpdf','io','7.2.6',None),('com/itextpdf','commons','7.2.6',None),('org/apache/pdfbox','pdfbox','2.0.27',None)]:
 base=f'https://repo.maven.apache.org/maven2/{group}/{artifact}/{version}/{artifact}-{version}';pom=get(base+'.pom');ph=keep(artifact+'/pom.xml',pom);binary=get(base+'.jar');s=get(base+'.jar.sha1',4096).decode().strip().split()[0];assert hashlib.sha1(binary).hexdigest()==s
 source=get(base+'-sources.jar');ss=get(base+'-sources.jar.sha1',4096).decode().strip().split()[0];assert hashlib.sha1(source).hexdigest()==ss
 if sourcepin:assert hashlib.sha256(source).hexdigest()==sourcepin
 ev=[]
 with zipfile.ZipFile(io.BytesIO(binary))as z:
  for n in z.namelist():
   if any(v in n.upper().split('/')[-1]for v in ['LICENSE','NOTICE','COPYING'])and not n.endswith('.class'):ev.append(keep(artifact+'/binary/'+n,z.read(n)))
 with zipfile.ZipFile(io.BytesIO(source))as z:
  entries=[n for n in z.namelist()if n.endswith('.java')];headers=[]
  for n in entries:
   b=z.read(n);start=b.find(b'/*');end=b.find(b'*/',start+2)
   if start>=0 and end>start and(b'AGPL'in b[start:end]or b'Licensed to the Apache Software Foundation'in b[start:end]):headers.append((n,b[start:end+2]))
  assert headers,artifact
  n,h=headers[0];ev.append(keep(artifact+'/source-header.txt',h));print(artifact,n,h.decode('utf-8')[:180],flush=True)
  if group=='com/itextpdf':assert b'AGPL'in h and b'Copyright'in h
  else:assert b'Apache Software Foundation'in h
  # No assets/fonts from either archive are extracted or adopted.
 (lib/f'{artifact}-{version}.jar').write_bytes(binary);records.append({'coordinate':group.replace('/','.')+':'+artifact+':'+version,'primaryURL':base+'.jar','binarySHA256':hashlib.sha256(binary).hexdigest(),'publisherSHA1':s,'sourceSHA256':hashlib.sha256(source).hexdigest(),'sourcePublisherSHA1':ss,'sourceHeaderEntry':n,'license':'AGPL-3.0 with publisher additional terms in retained header'if group=='com/itextpdf'else'Apache-2.0','evidence':ev,'pom':ph,'noBinaryLicenseEntry':not any('/binary/'in e['path']for e in ev)})
(w/'dependencies.json').write_text(json.dumps({'testOnly':True,'productDependenciesAdded':False,'fontAssetsExtracted':False,'jarRedistribution':False,'officialAGPLURL':'https://www.gnu.org/licenses/agpl-3.0.txt','officialFullTextFetch':'proxy403; stopped, not obtained; exact source/publisher declarations retained separately','records':records},indent=2)+'\n')
