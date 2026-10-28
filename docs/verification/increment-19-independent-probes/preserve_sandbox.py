from pathlib import Path
import shutil,subprocess,os,json,hashlib,zipfile
R=Path('/workspace/OFDRW.NET');D=R/'artifacts/local-increment-19/independent';S=R/'artifacts/local-increment-19/preservation-review-sandbox';S.mkdir()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
known=['scripts/preserve_annotated_page_samples.py','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','LICENSE','samples/documents/annotated-pages/README.md','samples/documents/annotated-pages/manifest.json','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','artifacts/local-increment-19/readme-repro.json','artifacts/local-increment-19/initial-tests.xml','artifacts/OFDRW.NET.samples.zip']
for n in known:
 t=S/n;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(R/n,t)
original=sha(R/'artifacts/OFDRW.NET.samples.zip')
with zipfile.ZipFile(R/'artifacts/OFDRW.NET.samples.zip')as z:prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.startswith('increment-19/')}
assert len(prior)==948
binpath=S/'metadata-shim';binpath.mkdir();g=binpath/'git';g.write_text('#!/bin/sh\nprintf "%s\\n" "4cd45b9214a884c0babd43b0ce5e669f472621e5"\n');g.chmod(0o700)
cmd=['python3',str(S/'scripts/preserve_annotated_page_samples.py'),'--work-dir',str(R/'artifacts/local-increment-19/annotated-pages'),'--rich-dir',str(R/'artifacts/local-increment-19/rich-regression-final'),'--independent-dir',str(D),'--java-dir',str(R/'artifacts/local-increment-19/original-java-awt')]
p=subprocess.run(cmd,env=dict(os.environ,PATH=str(binpath)+os.pathsep+os.environ['PATH']),capture_output=True,text=True,timeout=120);(D/'preserve-sandbox.log').write_text(p.stdout+p.stderr);assert p.returncode==0,(p.returncode,p.stdout,p.stderr);result=json.loads(p.stdout.strip().splitlines()[-1]);m=json.loads((S/'artifacts/samples/increment-19/manifest.json').read_text())
with zipfile.ZipFile(S/'artifacts/OFDRW.NET.samples.zip')as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in m['files']:assert hashlib.sha256(z.read('increment-19/'+f['path'])).hexdigest()==f['sha256']
 current=[n for n in z.namelist()if n.startswith('increment-19/')]
 assert not any(Path(n).suffix.lower()in['.jar','.dll','.class']for n in current)
 assert not any(set(Path(n).parts)&{'bin','obj','lib','classes','cache','test-assets','test-assets-final','empty-path'}for n in current)
 assert 'increment-19/independent/authored-original/RawGraphBefore.cs'in current
assert original==sha(R/'artifacts/OFDRW.NET.samples.zip')
assert not m['richVisualAcceptancePassed']and not m['additionalNativeAllByteExact']and not m['originalJavaAwtFullViewportAgreementPassed']
report={'passed':True,'helperSHA256':sha(R/'scripts/preserve_annotated_page_samples.py'),'all948HistoricalPayloadSHA256Unchanged':True,'allCurrentManifestHashesVerified':True,'originalArchiveSHA256':original,'actualOriginalArchiveUnchanged':True,'sandboxOutsideRecursiveInput':True,'onlyMetadataGitStubNoActualGit':True,'noJarDllClassOrExcludedCachesCopied':True,'originalPreFixProbeSourceRetained':True,'threeKnownVisualFalseStatusesRetained':True,'command':cmd,'result':result,'countNote':'Exact copied snapshot; adding later final reviewer reports can increase recursive current19 counts in main rerun. All948historical payloads remain invariant.'}
(D/'preserve-script.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
