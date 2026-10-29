#!/usr/bin/env python3
"""Append owned/licensed PageBlock evidence while retaining every prior archive payload."""
import argparse,hashlib,json,pathlib,shutil,zipfile,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;base=a.base.resolve()
accepted=json.loads((base/'blocks-verified/acceptance.json').read_text());assert accepted['passed']and accepted['functionalAcceptancePassed']and accepted['treePreservingPageEdits']and len(accepted['checks'])==73 and accepted['fullLibraryVisualAcceptancePassed']is False
tests=E.parse(base/'packaged-guarded/tests.xml').getroot();assert tests.attrib['tests']=='429'and tests.attrib['failures']=='0'
review=json.loads((base/'independent/final-review.json').read_text());assert review['complete']is True and not review['pending']and review['boundedScopeSignoff']and review['fullLibraryVisualAcceptancePassed']is False
legacy=json.loads((base/'legacy-verified/diagnosis.json').read_text());assert legacy['diagnosticCompleted']and legacy['passed']is False and legacy['productPdfByteExactBaseline']and len(legacy['diagnostics'])==180 and len(legacy['originalGates'])==8
assert legacy['coordinateBiasApplied']is False and legacy['hardClipFallback']is False
assert json.loads((base/'legacy-unchanged.json').read_text())['original32PixelRowsAll180ByteHashesAndValuesUnchanged']
prior_clip=json.loads((root/'artifacts/samples/increment-32/diagnostic-delivery/diagnosis.json').read_text())
assert legacy['diagnostics']==prior_clip['diagnostics']and legacy['originalGates']==prior_clip['originalGates']and legacy['fullLibraryVisualAcceptancePassed']is False
assert [(r['backend'],r['maxChannelError'],r['tolerance'],r['passed'])for r in legacy['originalGates']]==[('pdftocairo',0,1,True)]*4+[('pdftoppm',29,1,False)]*4
java=json.loads((base/'upstream/reference-summary.json').read_text());assert java['diagnosticCompleted']and(java['checkCount'],java['passedChecks'])==(15,14)and len(java['failedChecks'])==1
assert json.loads((base/'composites-verified/acceptance.json').read_text())['passed']
target=root/'artifacts/samples/increment-33';target.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 dest=target/name;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,dest);files[name]=dest
for dirname in ['blocks-verified','independent','upstream','legacy-verified']:
 for f in sorted((base/dirname).rglob('*')):
  rel=f.relative_to(base/dirname)
  if not f.is_file()or any(v in ['bin','obj','classes','java-classes','empty-path','home','cache','__pycache__','java-home','jre-home']or v.endswith('-bin')for v in rel.parts):continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.xml','.cs','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=2*1024*1024:keep(f,dirname+'/'+rel.as_posix())
# Minimal owned MIT pre-fix runtime, retained only to reproduce the observed
# declaration-cost gap. No third-party binary or entire intermediate publish.
for name,expected in [('Ofdrw.Core.dll','2ddf0a85d1589750ddd1b4a36b6f9d500ef5045118e8c148be676fa38af47e32'),('HeaderProbe.dll','88cd37134b77002c545d0b065078a7975682a7f5cec108e0b7bd9accf306ef8f'),('HeaderProbe.runtimeconfig.json','9950d4583cfc9a106857c0d5b8a75b53e8774852b57b80bc3823a74d44a4d87f')]:
 source=base/'independent/api-before-header-bin'/name;assert hashlib.sha256(source.read_bytes()).hexdigest()==expected
 keep(source,'independent/retained-before-header/'+name)
for f in base.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','source-archive-verification.json','github-delivery.json','commit.log','push.log','github-upload.log','recovery.log','finalize-local.log']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['packaged','packaged-closed','packaged-final','packaged-delivery','packaged-guarded']:
 for name in ['acceptance.json','tests.xml']:
  if(base/folder/name).is_file():keep(base/folder/name,'publish/'+folder+'/'+name)
keep(base/'composites-verified/acceptance.json','regressions/composites.json')
for f in(root/'samples/documents/page-blocks').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:keep(root/'artifacts'/name,'previous/'+name)
keep(root/'artifacts/local-increment-32/independent/post-recovery.json','previous/increment32-independent-post-recovery.json')
keep(root/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
manifest={'sourceStage':'increment33 bounded structural PageBlock typed/writer/tree-preserving editor; original flattening predates this phase','functionalAcceptancePassed':True,'fullLibraryVisualAcceptancePassed':False,'oldFourSplashPassed':False,'javaNoFontAllBackendsMatchNative':False,'newDependency':False,'files':[{'path':n,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for n,f in sorted(files.items())]}
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=target/'manifest.json';archive=root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive)as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
prior={n:hashlib.sha256(b).hexdigest()for n,b in old.items()if not n.startswith('increment-33/')}
for n in old:
 path=pathlib.PurePosixPath(n);assert not path.is_absolute()and'..'not in path.parts and'\\'not in n
for n,f in files.items():old['increment-33/'+n]=f.read_bytes()
temporary=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):z.writestr(n,data)
with zipfile.ZipFile(temporary)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in manifest['files']:assert hashlib.sha256(z.read('increment-33/'+f['path'])).hexdigest()==f['sha256']
temporary.replace(archive);print(json.dumps({'priorEntriesPreserved':len(prior),'newManifestPayloads':len(manifest['files']),'archiveEntries':len(old),'archiveSHA256':hashlib.sha256(archive.read_bytes()).hexdigest(),'fullLibraryVisualAcceptancePassed':False}))
