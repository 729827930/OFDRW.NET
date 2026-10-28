# Authored isolated preservation replay; repository MIT license.
from pathlib import Path
import hashlib,json,os,shutil,subprocess,zipfile
w=Path(__file__).resolve().parent;repo=w.parents[2];sandbox=w/'preserve-sandbox';sandbox.mkdir();(sandbox/'scripts').mkdir();script=repo/'scripts/preserve_object_samples.py';shutil.copyfile(script,sandbox/'scripts/preserve_object_samples.py')
paths=['LICENSE','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright','docs/verification/increment-13-test-tool-notices/numpy-2.3.5-LICENSE.txt','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','artifacts/local-increment-14/library-save-retry.json','artifacts/OFDRW.NET.samples.zip']
for name in paths:
 out=sandbox/name;out.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(repo/name,out)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
archive=repo/'artifacts/OFDRW.NET.samples.zip';original=sha(archive)
with zipfile.ZipFile(archive)as z:before={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()}
# The exact helper's only Git operation is metadata lookup. Stub it in the copied root;
# reviewer never executes Git or changes original repo/archive.
bin=sandbox/'shim';bin.mkdir();git=bin/'git';git.write_text('#!/bin/sh\nprintf "%s\\n" "f22345c1d0361561052285d9777186916fa022e1"\n');git.chmod(0o755)
cmd=['python3',str(sandbox/'scripts/preserve_object_samples.py'),'--work-dir',str(repo/'artifacts/local-increment-14/objects-reviewed'),'--rich-dir',str(repo/'artifacts/local-increment-14/rich-reviewed'),'--independent-dir',str(w)];r=subprocess.run(cmd,cwd=sandbox,env=dict(os.environ,PATH=str(bin)+':'+os.environ['PATH']),capture_output=True,text=True,timeout=90);assert r.returncode==0,r.stderr;result=json.loads(r.stdout)
with zipfile.ZipFile(sandbox/'artifacts/OFDRW.NET.samples.zip')as z:
 after={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()};manifest=json.loads(z.read('increment-14/manifest.json'));assert z.testzip()is None
 assert all(after[n]==v for n,v in before.items()if not n.startswith('increment-14/'));assert len([n for n in before if not n.startswith('increment-14/')])==408
 assert all(hashlib.sha256(z.read('increment-14/'+e['path'])).hexdigest()==e['sha256']for e in manifest['files']);assert manifest['richVisualAcceptancePassed']is False and manifest['additionalNativeAllByteExact']is False
 assert json.loads(z.read('increment-14/diagnostics/object-alpha-checks.json'))['passed']is False
assert sha(archive)==original and sha(script)==sha(sandbox/'scripts/preserve_object_samples.py')
report={'passed':True,'exactScriptSHA256':sha(script),'originalArchiveSHA256':original,'originalArchiveUnchanged':True,'copiedArchiveResult':result,'all408PriorEntryHashesUnchanged':True,'allManifestEntryHashesVerified':True,'originalAlphaFailureRetained':True,'richAndNativeFalseRetained':True,'gitMetadataLookupStubbedOnly':True,'stubBase':'f22345c1d0361561052285d9777186916fa022e1','noGitNetworkInstallOrActualSampleMutation':True,'command':cmd};(w/'preserve-script.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(result))
