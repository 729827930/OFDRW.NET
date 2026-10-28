# Read-only role-based inventory of the current owned small sample OFDs. Repository MIT.
from pathlib import Path
import zipfile,json,hashlib,posixpath,xml.etree.ElementTree as E
R=Path('/workspace/OFDRW.NET');D=Path(__file__).resolve().parent;Q='{http://www.ofdspec.org/2016}';ttf='bade59d822652f76e6941aa87b40a87c13d1cc70db98ededb5011127efafd1d3';layout='8c207abedb56863bbaa9c4e22efde6fad5e7b6d5150568a306f19b1cd299f703'
def loc(base,x):return posixpath.normpath(x.lstrip('/')if x.startswith('/')else posixpath.join(base,x))
files=[]
for f in sorted((R/'samples/documents').rglob('*.ofd')):
 with zipfile.ZipFile(f)as z:
  parts={n:z.read(n)for n in z.namelist()};root=E.fromstring(parts['OFD.xml']);pages=[]
  for body in root.findall(Q+'DocBody'):
   dp=body.find(Q+'DocRoot').text;doc=E.fromstring(parts[dp]);default=doc.find(Q+'CommonData/'+Q+'PageArea/'+Q+'PhysicalBox')
   for ref in doc.find(Q+'Pages'):
    path=loc(posixpath.dirname(dp),ref.get('BaseLoc'));page=E.fromstring(parts[path]);box=page.find(Q+'Area/'+Q+'PhysicalBox');box=default if box is None else box;v=None if box is None else list(map(float,box.text.split()));paths=[dict(id=o.get('ID'),boundary=o.get('Boundary'),ctm=o.get('CTM'))for o in page.findall('.//'+Q+'PathObject')if o.get('CTM')is not None];pages.append(dict(id=ref.get('ID'),physicalBox=v,nonzeroPhysicalOrigin=v is not None and(v[0]!=0 or v[1]!=0),bodyPathsWithExplicitCTM=paths))
  hashes={hashlib.sha256(v).hexdigest()for v in parts.values()};files.append(dict(path=str(f.relative_to(R)),sha256=hashlib.sha256(f.read_bytes()).hexdigest(),pages=pages,containsSpecificLiberationTTFFixture=ttf in hashes,containsAuditedLayoutCJK=layout in hashes))
assert not any(f['containsSpecificLiberationTTFFixture']for f in files)
out={'readOnlySnapshotBase':'49e43a1, exact current file SHA recorded; no Git/remote action','files':files,'specificNative3PixelTTFFixtureInSmallPublicGroups':False,'interpretation':['The exact Liberation i-dot3pixel fixture lives in retained diagnostics/sample archives, not these small public OFDs. This does not promise all other shapes/fonts are rotation-byte-invariant.','Nonzero PhysicalBox origin pages exercise the original Java origin limitation; explicit Path CTM entries identify possible original Java branch exposure, not a complete per-pixel classification by themselves.','The tracked annotation-composition edited.pdf is the exact phase20composedCairo max2>1 receipt target; parent owns any new candidate fix and sample regeneration.','The specific rich-wide styled Splash .943089 fixture is retained in diagnostic archives, not claimed included among these small workflows; general viewer-dependent AA remains possible on any vector page.'],'noInputMutationOrNetwork':True};(D/'sample-impacts.json').write_text(json.dumps(out,indent=2)+'\n');print(json.dumps({'ofdFiles':len(files),'nonzeroPages':sum(p['nonzeroPhysicalOrigin']for f in files for p in f['pages']),'explicitPathCtm':sum(len(p['bodyPathsWithExplicitCTM'])for f in files for p in f['pages']),'specificTtfPresent':False}))
