from pathlib import Path
import json,hashlib,zipfile,shutil,subprocess,os
R=Path('/workspace/OFDRW.NET');B=R/'artifacts/local-increment-21';D=B/'independent';S=B/'preservation-review-sandbox-canonical';S.mkdir();sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
known=['scripts/preserve_render_reliability_samples.py','samples/documents/render-reliability/README.md','samples/documents/render-reliability/manifest.json','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','artifacts/OFDRW.NET.samples.zip','LICENSE','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json']
for n in ['product-source-unchanged.json','packaged/tests.xml','reliability/acceptance.json','annotation-regression/acceptance.json','packaged-final/acceptance.json']:known.append('artifacts/local-increment-21/'+n)
# Copy the exact explicit diagnostic input sets the helper enumerates; no directories of binaries/tools.
excluded={'preservation-result.json','github-delivery.json','source-archive-verification.json','delivery-scan.json','recovery.log','commit.log','push.log','github-clone.log'}
for f in B.iterdir():
 if f.is_file()and f.name not in excluded and f.suffix in['.py','.diff','.json','.pdf','.png','.log']and f.stat().st_size<=2*1024*1024:known.append(str(f.relative_to(R)))
for name in ['pdf-controls','pdf-alpha-controls','pdf-group-controls','real-controls']:
 for f in(B/name).glob('*'):
  if f.is_file()and f.suffix in['.json','.pdf','.png']:known.append(str(f.relative_to(R)))
for name in dict.fromkeys(known):
 t=S/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(R/name,t)
archive=R/'artifacts/OFDRW.NET.samples.zip';original=sha(archive)
with zipfile.ZipFile(archive)as z:prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.startswith('increment-21/')}
assert len(prior)==1373
shim=S/'metadata-shim';shim.mkdir();g=shim/'git';g.write_text('#!/bin/sh\nprintf "%s\\n" "49e43a142ed51d02fcb0f9a2e443e86d244a419c"\n');g.chmod(0o700)
cmd=['python3',str(S/'scripts/preserve_render_reliability_samples.py'),'--work-dir',str(B/'readme-canonical'),'--independent-dir',str(D)];p=subprocess.run(cmd,env=dict(os.environ,PATH=str(shim)+os.pathsep+os.environ['PATH']),capture_output=True,text=True,timeout=120);(D/'preserve-sandbox.log').write_text(p.stdout+p.stderr);assert p.returncode==0,(p.returncode,p.stdout,p.stderr);result=json.loads(p.stdout.strip().splitlines()[-1]);m=json.loads((S/'artifacts/samples/increment-21/manifest.json').read_text())
with zipfile.ZipFile(S/'artifacts/OFDRW.NET.samples.zip')as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in m['files']:assert hashlib.sha256(z.read('increment-21/'+f['path'])).hexdigest()==f['sha256']
 current=[n for n in z.namelist()if n.startswith('increment-21/')];assert not any(Path(n).suffix.lower()in['.dll','.jar','.class']for n in current)
 assert not any(set(Path(n).parts)&{'bin','obj','cache','classes','lib','home','tmp','test-assets','empty-path'}for n in current)
 for n in ['diagnostics/rejected-candidates.json','diagnostics/rejected-all-translucent-path-groups.diff','diagnostics/rejected-tight-group-bbox.diff','diagnostics/rejected-loose-group-bbox.diff','independent/cairo-truth-checks.json','independent/native-ttf-replay.json','independent/java-path-controls.json','diagnostics/initial-helper-scope-failure.json']:assert 'increment-21/'+n in current
 receipt=json.loads(z.read('increment-21/acceptance.json'));assert receipt['diagnosticChecksPassed']and not receipt['visualAcceptancePassed']and not receipt['passed']
 assert not json.loads(z.read('increment-21/diagnostics/rejected-candidates.json'))['acceptedProductFix']
 assert not any(n.endswith('/preservation-result.json')or n.endswith('/github-delivery.json')for n in current)
assert original==sha(archive);assert m['diagnosticChecksPassed']and not m['allVisualAcceptancePassed']and not m['acceptedProductFix']and m['rejectedCandidatesRetained']
report={'passed':True,'helperSHA256':sha(R/'scripts/preserve_render_reliability_samples.py'),'all1373HistoricalPayloadHashesUnchanged':True,'allCurrentManifestHashesVerified':True,'originalArchiveSHA256':original,'actualOriginalArchiveUnchanged':True,'sandboxOutsideRecursiveInput':True,'onlyGitMetadataShimNoActualGit':True,'noJarDllClassesOrExcludedCachesCopied':True,'candidateDiffsAndActualCandidateOutputsRetained':True,'allOriginalFalseGatesAndInitialHelperFailureRetained':True,'selfAndPostGitReceiptsExcluded':True,'command':cmd,'result':result,'countNote':'Exact copied snapshot; subsequent final reviewer report updates can increase current21 count. All1373historical payload hashes remain invariant.'};(D/'preserve-script.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
