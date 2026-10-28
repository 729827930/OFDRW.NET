from pathlib import Path
import shutil,subprocess,os,json,hashlib,zipfile
R=Path('/workspace/OFDRW.NET');D=R/'artifacts/local-increment-20/independent';B=R/'artifacts/local-increment-20';S=B/'preservation-review-sandbox';S.mkdir();sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
known=['scripts/preserve_annotation_composition_samples.py','tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt','tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json','LICENSE','samples/documents/annotation-composition/README.md','samples/documents/annotation-composition/manifest.json','artifacts/recovery-manifest.json','artifacts/OFDRW.NET.recovery.tar.gz.sha256','artifacts/OFDRW.NET.samples.zip']
for name in ['composition/acceptance.json','composition/alpha-diagnosis.json','diagnose-alpha.py','awt.py','awt-body.py','annotated-page-regression/acceptance.json','packaged-verified/acceptance.json','readme-repro.json']:known.append('artifacts/local-increment-20/'+name)
for name in known:
 t=S/name;t.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(R/name,t)
archive=R/'artifacts/OFDRW.NET.samples.zip';before=sha(archive)
with zipfile.ZipFile(archive)as z:prior={n:hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.startswith('increment-20/')}
assert len(prior)==1101
binpath=S/'metadata-shim';binpath.mkdir();g=binpath/'git';g.write_text('#!/bin/sh\nprintf "%s\\n" "6582fc9273e1dee71f70da562a1602ef091f92bf"\n');g.chmod(0o700)
cmd=['python3',str(S/'scripts/preserve_annotation_composition_samples.py'),'--work-dir',str(B/'composition-complete'),'--rich-dir',str(B/'rich-regression-final'),'--independent-dir',str(D),'--java-dir',str(B/'original-java-awt')]
p=subprocess.run(cmd,env=dict(os.environ,PATH=str(binpath)+os.pathsep+os.environ['PATH']),capture_output=True,text=True,timeout=120);(D/'preserve-sandbox.log').write_text(p.stdout+p.stderr);assert p.returncode==0,(p.returncode,p.stdout,p.stderr);result=json.loads(p.stdout.strip().splitlines()[-1]);m=json.loads((S/'artifacts/samples/increment-20/manifest.json').read_text())
with zipfile.ZipFile(S/'artifacts/OFDRW.NET.samples.zip')as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for f in m['files']:assert hashlib.sha256(z.read('increment-20/'+f['path'])).hexdigest()==f['sha256']
 current=[n for n in z.namelist()if n.startswith('increment-20/')];assert not any(Path(n).suffix.lower()in['.jar','.dll','.class']for n in current)
 assert not any(set(Path(n).parts)&{'bin','obj','classes','lib','cache','home','tmp','test-assets','empty-path','initial-probe','final-probe'}for n in current)
 for name in ['independent/before-fixes.json','independent/collapsed-viewport.xml','independent/cli-initial-800-budget-false.json','independent/authored-original/InitialProbe.cs','diagnostics/initial-composition-failure.json','diagnostics/alpha-diagnosis.json']:assert 'increment-20/'+name in current
 assert not json.loads(z.read('increment-20/acceptance.json'))['passed'];assert not json.loads(z.read('increment-20/independent/cli-initial-800-budget-false.json'))['passed']
assert sha(archive)==before
assert not m['annotationCompositionVisualPassed']and m['cairoComposedMaxChannel']==2 and m['cairoTolerance']==1 and not m['richVisualAcceptancePassed']and not m['additionalNativeAllByteExact']and not m['originalJavaAwtFullRotationPassed']
report={'passed':True,'helperSHA256':sha(R/'scripts/preserve_annotation_composition_samples.py'),'all1101HistoricalPayloadHashesUnchanged':True,'allCurrentManifestHashesVerified':True,'actualOriginalArchiveUnchanged':True,'originalArchiveSHA256':before,'sandboxOutsideRecursiveInput':True,'onlyGitMetadataStubNoActualGit':True,'noJarDllClassOrExcludedCachesCopied':True,'originalTinyViewportAnd800BudgetAndCairoFalseEvidenceRetained':True,'originalRichNativeTtfJavaFalseRetained':True,'command':cmd,'result':result,'countNote':'Exact copied snapshot; final reviewer reports later added can increase current20 recursive count, all1101older payloads invariant.'};(D/'preserve-script.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
