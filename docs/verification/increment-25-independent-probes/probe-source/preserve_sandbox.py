# SPDX-License-Identifier: MIT. Exact helper runs only in copied target root/archive.
from pathlib import Path
import shutil,hashlib,json,zipfile,subprocess
r=Path('/workspace/OFDRW.NET');base=r/'artifacts/local-increment-25';ind=base/'independent';box=base/'preserve-sandbox-independent';box.mkdir(exist_ok=False);sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest();archive=r/'artifacts/OFDRW.NET.samples.zip';original=sha(archive);helper=r/'scripts/preserve_attachment_pipeline_samples.py'
for rel in ['scripts/preserve_attachment_pipeline_samples.py','LICENSE','artifacts/OFDRW.NET.samples.zip','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json']:
 target=box/rel;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(r/rel,target)
shutil.copytree(r/'samples/documents/attachment-pipeline',box/'samples/documents/attachment-pipeline')
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.startswith('increment-25/')}
cmd=['python3',str(box/'scripts/preserve_attachment_pipeline_samples.py'),'--base',str(base)];a=subprocess.run(cmd,cwd=box,capture_output=True,text=True);(ind/'preserve-sandbox.log').write_text(a.stdout+a.stderr);assert a.returncode==0,(a.stdout,a.stderr);receipt=json.loads(a.stdout)
with zipfile.ZipFile(box/'artifacts/OFDRW.NET.samples.zip')as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 manifest=json.loads(z.read('increment-25/manifest.json'))
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-25/'+entry['path'])).hexdigest()==entry['sha256']
 fresh=[n for n in z.namelist()if n.startswith('increment-25/')];forbidden=[n for n in fresh if Path(n).suffix.lower()in['.dll','.pdb','.jar','.class','.exe']or any(s in ['bin','obj','classes','java-classes','cache','suite-assets','test-assets']or s.endswith('-bin')for s in Path(n).parts)];assert not forbidden,forbidden
 for n in ['independent/runtime/merged.pdf','independent/zero-stream-before/zero-stream-before.json','independent/runtime-fixed/merged.pdf','independent/pdf-extract-checks.json','independent/budget/budget-checks.json','independent/probe-source/compile-initial.log','independent/probe-source/compile-initial-color.log']:
  assert z.read('increment-25/'+n)==(base/n).read_bytes(),n
 assert json.loads(z.read('increment-25/diagnostics/pipeline/acceptance.json'))['passed']is False
 assert json.loads(z.read('increment-25/reference/access-status.json'))['downloadState'].startswith('not completed')
 assert not manifest['fullLibraryVisualAcceptancePassed']and manifest['zeroFlateEncodingFixed']
 for n in ['increment-11/acceptance.json','increment-12/rich-acceptance.json']:assert json.loads(z.read(n))['passed']is False
 report={'passed':True,'scriptSHA256':sha(helper),'sandboxRoot':str(box),'canonicalArchiveUnchangedSHA256':original,'allPriorPayloadHashesPreserved':len(prior),'manifestFilesAtSnapshot':len(manifest['files']),'archiveEntriesAtSnapshot':len(z.namelist()),'allNewManifestHashesValidated':True,'noDllJarClassCacheBuildOrSuiteAssets':True,'actualZeroFlateBeforeFalseAndPDFFilesRetained':True,'fixedZeroExtractionAndInputBudgetReceiptsRetained':True,'ownCompileHarnessFailuresRetainedSeparately':True,'allOldFalsePayloadHashesRetained':True,'onlyReferenceAccessStatusNotFullDeniedPDFCopied':True,'helperStdout':receipt,'sandboxArchiveSHA256':sha(box/'artifacts/OFDRW.NET.samples.zip'),'scope':'Exact helper copied to separate root; canonical base inputs read only, canonical archive untouched; no product/Git/network action'}
assert sha(archive)==original
(ind/'preserve-sandbox.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False,indent=2))
