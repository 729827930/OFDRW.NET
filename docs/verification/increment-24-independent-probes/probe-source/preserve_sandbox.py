# SPDX-License-Identifier: MIT
# Exact current helper runs only against copied archive and copied target-root inputs.
from pathlib import Path
import shutil,subprocess,json,zipfile,hashlib
r=Path('/workspace/OFDRW.NET');base=r/'artifacts/local-increment-24';ind=base/'independent';box=base/'preserve-sandbox-independent';box.mkdir(exist_ok=False)
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();archive=r/'artifacts/OFDRW.NET.samples.zip';originalsha=sha(archive)
helper=r/'scripts/preserve_attachment_samples.py'
for rel in ['scripts/preserve_attachment_samples.py','LICENSE','artifacts/OFDRW.NET.samples.zip','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json']:
 dst=box/rel;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(r/rel,dst)
shutil.copytree(r/'samples/documents/attachments',box/'samples/documents/attachments')
with zipfile.ZipFile(archive) as z:
 assert z.testzip() is None
 prior={n:hashlib.sha256(z.read(n)).hexdigest() for n in z.namelist() if not n.startswith('increment-24/')}
commands=['python3',str(box/'scripts/preserve_attachment_samples.py'),'--base',str(base)]
a=subprocess.run(commands,cwd=box,text=True,capture_output=True);(ind/'preserve-sandbox.log').write_text(a.stdout+a.stderr);assert a.returncode==0,(a.stdout,a.stderr);receipt=json.loads(a.stdout)
with zipfile.ZipFile(box/'artifacts/OFDRW.NET.samples.zip') as z:
 assert z.testzip() is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h,n
 manifest=json.loads(z.read('increment-24/manifest.json'))
 for entry in manifest['files']:
  assert hashlib.sha256(z.read('increment-24/'+entry['path'])).hexdigest()==entry['sha256']
 new=[n for n in z.namelist() if n.startswith('increment-24/')]
 forbidden=[n for n in new if Path(n).suffix.lower() in ['.dll','.pdb','.jar','.class','.exe'] or any(s in ['bin','obj','api-bin','api-crc-bin','cache','suite-assets','test-assets','classes','java-classes']for s in Path(n).parts)]
 assert not forbidden,forbidden
 # The independent genuine before failure and two actual stale-CRC exported bytes must remain unchanged.
 for name in ['stored','deflated']:
  for suffix in ['-stale-crc.ofd','-valid.ofd','-export.bin']:
   n='independent/crc-before/'+name+suffix;assert z.read('increment-24/'+n)==(ind/'crc-before'/(name+suffix)).read_bytes()
 assert not manifest['fullLibraryVisualAcceptancePassed']
 assert json.loads(z.read('increment-24/independent/original-java/noncanonical-folder-reader.json'))['passed'] is False
 assert json.loads(z.read('increment-24/independent/original-java/reader-checks.json'))['passed'] is True
 oldfalse=[n for n in prior if n.endswith('rich-acceptance.json')]
 assert oldfalse
 assert all(json.loads(z.read(n)).get('passed') is False for n in oldfalse)
 assert sha(archive)==originalsha
 report={'passed':True,'scriptSHA256':sha(helper),'sandboxRoot':str(box),'command':commands,'canonicalArchiveUntouchedSHA256':originalsha,'allPriorPayloadHashesPreserved':len(prior),'allManifestPayloadHashesValidated':True,'manifestFiles':len(manifest['files']),'archiveEntries':len(z.namelist()),'noBuildOutputsJarsDllsClassesCacheSuiteAssets':True,'beforeCRCInvalidArchivesAndIncorrectExportsRetained':True,'originalJavaFolderFalseRetained':True,'currentJavaFivePayloadSuccessRetained':True,'oldRichFalseRetained':True,'helperStdout':receipt,'sandboxArchiveSHA256':sha(box/'artifacts/OFDRW.NET.samples.zip'),'scope':'Exact unchanged helper; copied root and archive only; original base evidence read-only; no Git/network/product action'}
(ind/'preserve-sandbox.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False,indent=2))
