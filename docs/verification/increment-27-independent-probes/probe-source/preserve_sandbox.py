# SPDX-License-Identifier: MIT. Exact unchanged helper runs against a copied target root/archive only.
from pathlib import Path
import shutil,hashlib,json,zipfile,subprocess
r=Path('/workspace/OFDRW.NET');base=r/'artifacts/local-increment-27';ind=base/'independent';box=base/'preserve-sandbox-independent-final';box.mkdir(exist_ok=False);sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest();archive=r/'artifacts/OFDRW.NET.samples.zip';original=sha(archive);helper=r/'scripts/preserve_link_samples.py'
for rel in ['scripts/preserve_link_samples.py','LICENSE','artifacts/OFDRW.NET.samples.zip','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json']:
 target=box/rel;target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(r/rel,target)
shutil.copytree(r/'samples/documents/links',box/'samples/documents/links')
with zipfile.ZipFile(archive)as z:
 assert z.testzip()is None
 prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.startswith('increment-27/')}
cmd=['python3',str(box/'scripts/preserve_link_samples.py'),'--base',str(base)];a=subprocess.run(cmd,cwd=box,capture_output=True,text=True);(ind/'preserve-sandbox.log').write_text(a.stdout+a.stderr);assert a.returncode==0,(a.stdout,a.stderr);receipt=json.loads(a.stdout)
with zipfile.ZipFile(box/'artifacts/OFDRW.NET.samples.zip')as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 manifest=json.loads(z.read('increment-27/manifest.json'))
 for entry in manifest['files']:assert hashlib.sha256(z.read('increment-27/'+entry['path'])).hexdigest()==entry['sha256']
 fresh=[n for n in z.namelist()if n.startswith('increment-27/')];forbidden=[n for n in fresh if Path(n).suffix.lower()in['.dll','.pdb','.jar','.class','.exe','.pyc']or any(s in ['bin','obj','classes','java-classes','cache','suite-assets','test-assets']or s.endswith('-bin')for s in Path(n).parts)];assert not forbidden,forbidden
 for n in ['independent/polygon-validation-before.json','independent/polygon-invalid-target.png','independent/polygon-validation-fixed.json','independent/budgets/failure-alias.ofd','independent/budgets/budget-checks.json','independent/budgets/scope-final-checks.json','independent/pdf-final-checks.json','independent/cli-final-checks.json','independent/java-reference-checks.json','independent/probe-source/initial-harness-failure.json']:
  assert z.read('increment-27/'+n)==(base/n).read_bytes(),n
 assert manifest['polygonTargetValidationFixed'] and manifest['scopeBudgetFailureCacheFixed']and not manifest['fullLibraryVisualAcceptancePassed']
 for n in ['increment-11/acceptance.json','increment-12/rich-acceptance.json']:assert json.loads(z.read(n))['passed']is False
 assert not any(n.startswith('increment-27/reference/')and n.endswith('.pdf')for n in fresh)
 report={'passed':True,'scriptSHA256':sha(helper),'sandboxRoot':str(box),'canonicalArchiveUnchangedSHA256':original,'allPriorPayloadHashesPreserved':len(prior),'manifestFilesAtSnapshot':len(manifest['files']),'archiveEntriesAtSnapshot':len(z.namelist()),'allNewManifestHashesValidated':True,'noDllJarClassCacheBuildOrSuiteAssets':True,'originalPolygonBeforeSourceReceiptAndBadPngRetained':True,'fixedPolygonScopeBudgetsPDFCLIAndJavaReceiptsRetained':True,'ownSyntaxHarnessCorrectionRetainedSeparately':True,'allOldFalsePayloadHashesRetained':True,'noStandardPdfOrFullDeniedReferenceCopied':True,'helperStdout':receipt,'sandboxArchiveSHA256':sha(box/'artifacts/OFDRW.NET.samples.zip'),'scope':'Exact helper in copied root/archive; canonical base read only and canonical archive untouched; no product/Git/network action'}
assert sha(archive)==original
(ind/'preserve-sandbox.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False,indent=2))
