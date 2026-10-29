#!/usr/bin/env python3
"""Preserve all preceding evidence and add finite owned increment41 controls. No external upload."""
import argparse,pathlib,json,hashlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();archive=r/'artifacts/OFDRW.NET.samples.zip';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(n):return json.loads((b/n).read_text())
t=E.parse(b/'publish-frozen/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('507','0');assert read('publish-frozen/acceptance.json')['passed']and len(read('publish-frozen/acceptance.json')['checks'])==23
x=read('affine-final/acceptance.json');assert x['finiteFunctionalAcceptancePassed']and not x['passed']and not x['fullLibraryVisualAcceptancePassed']and len(x['checks'])==75
assert len(x['independentFlatPixels'])==6 and all(v['maxChannelError']==0 and v['passed']for v in x['independentFlatPixels'])and x['objectWorldRotationNativeMatchesIndependentFlatExactly']
assert [(v['maxChannelError'],v['differentChannels'],v['tolerance'],v['passed'])for v in x['objectWorldRotationPDFPixels']]==[(4,3,1,False),(5,5,1,False)]
assert read('regressions.json')['expectedExitCalls']==801 and read('regressions.json')['radial48RowsUnchanged']and read('regressions.json')['multistop120RowsUnchanged']and read('readme-replay.json')['passed']
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed']
native=read('independent/affine-geometry/acceptance.json');assert native['passed']and len(native['checks'])==8 and len(native['rows'])==6000 and all(v['tolerance']==0 and v['passed']for v in native['rows'])
raw=read('independent/raw-controls/diagnosis.json');assert raw['diagnosticCompleted']and not raw['passed']and not raw['fullLibraryVisualAcceptancePassed']and raw['coordinatesReferencesThresholdsUnchanged']and raw['pages']==17 and len(raw['rows'])==3520 and len(raw['constantAlphaControls'])==6 and all(v['tolerance']==0 for v in raw['rows'])
splash=next(v for v in raw['summary']if v['backend']=='Splash'and v['variant']=='alpha'and v['category']=='all');assert(splash['rows'],splash['rawAlphaMatchesProduct'],splash['failures'],splash['maxError'])==(880,880,877,25)
edge=read('independent/object-edge-raw/diagnosis.json');assert edge['diagnosticCompleted']and not edge['fullLibraryVisualAcceptancePassed']and edge['originalMainTol1StillFalse']and len(edge['controls'])==3 and len(edge['checks'])==6 and [v['sampleCounts']['joint']for v in edge['exactFractionalGeometry']]==[3,18]
with zipfile.ZipFile(archive)as z:assert z.testzip()is None and len(z.namelist())==len(set(z.namelist()));old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()if not n.startswith('increment-41/')};assert len(prior)==8540
out=r/'artifacts/samples/increment-41';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):dest=out/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for folder in ['affine-final','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0]in ['history-audit','history-final']and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=3*1024*1024:keep(f,folder+'/'+rel.as_posix())
# Only independently enumerated owned MIT before-test closures, never SDK or system assemblies.
# Manifest explicitly enumerates each owned caller/before closure and hashes. No SDK/framework/third-party assemblies.
manifest=read('independent/replay-manifest.json');assert len(manifest['ownedClosures'])==2 and {v['directory']for v in manifest['ownedClosures']}=={'wrapper-before-bin','probe-callers'}
for closure in manifest['ownedClosures']:
 directory=closure['directory'];allowed=set(closure['allowedNames']);entries=closure['files'];assert len(allowed)==len(entries)and {e['name']for e in entries}==allowed
 assert directory in ['wrapper-before-bin','probe-callers']
 if directory=='wrapper-before-bin':assert allowed=={'WrapperAtomicProbe.dll','WrapperAtomicProbe.runtimeconfig.json',*{'Ofdrw.'+n+'.dll'for n in ['Core','Writer','Packaging','Font','Imaging']}}
 else:assert allowed=={n+suffix for n in ['AffineApiProbe','WrapperCostProbe']for suffix in ['.dll','.runtimeconfig.json']}
 before=b/'independent'/directory;assert {p.name for p in before.iterdir()}==allowed
 for entry in entries:
  f=before/entry['name'];assert sha(f)==entry['sha256'];keep(f,'independent/'+directory+'/'+f.name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-repository-confirmation.json','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for name in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites','radial','multistop']:keep(b/('regression-'+name)/'acceptance.json','regressions/'+name+'.json')
for folder in ['affine-initial','affine-verified','affine-guarded']:
 if(b/folder/'acceptance.json').exists():keep(b/folder/'acceptance.json','harness-attempts/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-frozen'/name,'publish/'+name)
for f in (r/'samples/documents/affine-composites').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'sourceStage':'increment41 general affine vectors and atomically validated wrapper insertion; numeric failures isolated','finiteFunctionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'newObjectWorldRotationPDFStrictPassed':False,'originalThresholdsAndReferencesRetained':True,'priorArchiveEntries':8540,'redundantHistoricalPdfNativeOutputsNotCopied':True,'files':[{'path':n,'bytes':p.stat().st_size,'sha256':sha(p)}for n,p in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for n,f in files.items():old['increment-41/'+n]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):
  path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n;z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in m['files']:assert hashlib.sha256(z.read('increment-41/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':8540,'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
