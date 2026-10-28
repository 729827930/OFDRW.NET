# Test-only dependency provenance wrapper, repository MIT. No runtime/product dependency.
from pathlib import Path
import urllib.request,hashlib,json,zipfile,io
w=Path(__file__).resolve().parent;out=w/'awt-tools';lib=out/'lib';lib.mkdir(parents=True,exist_ok=True);records=[]
items=[('org/ujmp/ujmp-core','0.3.0','25602f2d44b64e9560eb47bd59c516795140ad7a2a353da5fff5ba78a2078270'),('org/apache/pdfbox/fontbox','2.0.27','842ad9d8908688272f9b735f64ba663f0a12bcc25183596c9859bbf944bb536e'),('org/apache/commons/commons-lang3','3.18.0',None),('commons-logging/commons-logging','1.2',None)]
def get(url,limit=16*1024*1024):
 with urllib.request.urlopen(url,timeout=25)as r:
  data=r.read(limit+1)
  if len(data)>limit:raise ValueError('Artifact size limit')
  return data
for path,version,sourcePin in items:
 artifact=path.split('/')[-1];base=f'https://repo.maven.apache.org/maven2/{path}/{version}/{artifact}-{version}';binary=get(base+'.jar');sha1=get(base+'.jar.sha1',4096).decode().strip().split()[0];assert hashlib.sha1(binary).hexdigest()==sha1
 sourceHash=None
 if sourcePin:
  source=get(base+'-sources.jar');sourceHash=hashlib.sha256(source).hexdigest();assert sourceHash==sourcePin
 notice=[]
 with zipfile.ZipFile(io.BytesIO(binary))as z:
  for n in z.namelist():
   if n.upper().startswith('META-INF/')and any(k in n.upper().split('/')[-1]for k in['LICENSE','NOTICE','COPYING']):
    b=z.read(n);p=out/'notices'/artifact/n;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(b);notice.append({'entry':n,'bytes':len(b),'sha256':hashlib.sha256(b).hexdigest(),'path':str(p.relative_to(w))})
  assert notice
 dest=lib/f'{artifact}-{version}.jar';dest.write_bytes(binary);records.append({'artifact':artifact,'version':version,'primaryBinaryURL':base+'.jar','primaryPublisherSHA1URL':base+'.jar.sha1','publisherSHA1':sha1,'binarySHA256':hashlib.sha256(binary).hexdigest(),'binaryBytes':len(binary),'pinnedSourceSHA256':sourceHash,'notices':notice})
report={'testOnly':True,'authorisedUJMPReferenceUse':True,'noProductLinkPortOrJarCommit':True,'sourceProvenance':'ExactpinnedupstreamFontBox/UJMPversions;CommonsLang3.18.0fromexistingCommonsCompress1.28.0publishedPOM;CommonsLogging1.2fromPDFBoxparent2.0.27POM.','records':records};(w/'awt-dependencies.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps([{'artifact':r['artifact'],'sha256':r['binarySHA256'],'notices':[n['entry']for n in r['notices']]}for r in records]))
