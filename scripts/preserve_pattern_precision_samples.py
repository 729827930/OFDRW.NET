#!/usr/bin/env python3
"""Extend the verified complete local evidence archive atomically, retaining every old entry."""
import argparse,pathlib,json,zipfile,hashlib,shutil,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--base',type=pathlib.Path,required=True);a=p.parse_args();r=pathlib.Path(__file__).resolve().parent.parent;b=a.base.resolve();art=r/'artifacts';archive=art/'OFDRW.NET.samples.zip';read=lambda n:json.loads((b/n).read_text());sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
t=E.parse(b/'publish-verified/tests.xml').getroot();assert(t.attrib['tests'],t.attrib['failures'])==('519','0');assert read('publish-verified/acceptance.json')['passed']and len(read('publish-verified/acceptance.json')['checks'])==23
x=read('pattern-final/report.json');assert len(x['checks'])==50 and x['finiteFunctionalAcceptancePassed']and not x['passed']and not x['fullLibraryVisualAcceptancePassed']
assert [(v['maxChannelError'],v['differentChannels'],v['tolerance'],v['passed'])for v in x['independentExplicitCellsPixels']]==[(8,534,0,False),(59,1298,1,False),(72,1980,1,False),(0,0,0,True),(50,120,1,False),(110,2007,1,False)]
assert len(x['nativePageEditGates'])==3 and all(v['passed']and v['tolerance']==v['maxChannelError']==v['differentChannels']==0 for v in x['nativePageEditGates']);assert len(x['independentIntegerCenterAndGapPixels'])==12 and all(v['passed']for v in x['independentIntegerCenterAndGapPixels'])
f=read('independent/fixed-final/acceptance.json');assert f['diagnosticCompleted']and f['originalFixedSetCount']==len(f['rows'])==70 and f['fixedSourceFailures']==f['fixedQuarterTurnFailures']==0 and all(v['sourcePassed']and v['quarterTurnPassed']and v['tolerance']==0 for v in f['rows'])
assert f['immutableOriginalQuarterTurnGate']=={'maxChannelError':8,'differentChannels':291,'tolerance':0,'passed':False};assert f['currentAgainstImmutableOldQuarterTurnReference']=={'maxChannelError':8,'differentChannels':654,'tolerance':0,'passed':False};assert f['currentQuarterTurnCovarianceAdditionalGate']=={'maxChannelError':0,'differentChannels':0,'tolerance':0,'passed':True};assert not f['fullLibraryVisualAcceptancePassed']
g=read('independent/full-dot-roi-joint.json');assert g['coordinateSetSelectedBeforeCandidateDiffs']and g['pixels']==len(g['rows'])==9480 and g['subsamplePoints']==606720 and g['candidateFailures']==g['candidateMaxError']==0 and g['beforeFailures']==218 and g['finiteFailures']==178 and all(v['candidateError']==v['tolerance']==0 for v in g['rows'])
p=read('independent/perturbed-final/acceptance.json');assert p['completed']and len(p['rows'])==3 and all(v['strict0Failures']==v['maxError']==0 for v in p['rows']);q=read('independent/budget-final/acceptance.json');assert q['passed']and len(q['checks'])==4 and q['exactCacheFailureActuallyReachedRatherThanEarlierInputGuard']and q['allFailureOutputsAbsent']
review=read('independent/final-review.json');assert review['complete']and review['boundedScopeSignoff']and not review['pending']and not review['fullLibraryVisualAcceptancePassed'];assert read('regressions.json')['expectedExitCalls']==801 and read('readme-replay.json')['passed']
with zipfile.ZipFile(b/'previous/OFDRW.NET.samples.zip')as z:assert z.testzip()is None;old={n:z.read(n)for n in z.namelist()}
replay=read('independent/native-replay-manifest.json');oldReviewBytes=old['increment-42/independent/final-review.json'];assert hashlib.sha256(oldReviewBytes).hexdigest()==replay['beforeReviewSHA256'];oldReview=json.loads(oldReviewBytes)
for e in replay['beforeFiles']:
 if e['name'].startswith('Ofdrw.'):assert oldReview['publishedOwnedDLLSHA256'][e['name']]==e['sha256']
assert len(old)==9420;prior={n:hashlib.sha256(v).hexdigest()for n,v in old.items()};out=art/'samples/increment-43';out.mkdir(parents=True,exist_ok=True);files={}
def keep(source,name):
 target=out/name;target.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(source,target);files[name]=target
for folder in ['pattern-final','upstream','independent']:
 for f in sorted((b/folder).rglob('*')):
  rel=f.relative_to(b/folder)
  if not f.is_file()or any(v in ['bin','obj','classes','empty','empty-path','clean','home','cache','__pycache__','published']or v.endswith('-bin')for v in rel.parts):continue
  if folder=='upstream'and rel.parts[0].startswith('history')and f.suffix in ['.pdf','.png','.rgb']:continue
  if f.suffix in ['.ofd','.pdf','.png','.json','.jsonl','.xml','.cs','.csproj','.py','.java','.log','.txt','.md','.rgb','.rsp']and f.stat().st_size<=8*1024*1024:keep(f,folder+'/'+rel.as_posix())
# The final reviewer enumerates the minimal owned MIT before/consumer closure. Frameworks excluded.
replay=read('independent/native-replay-manifest.json');assert len(replay['beforeFiles'])==8 and replay['minimalBeforeDirectory']=='native-before-bin'and {e['name']for e in replay['beforeFiles']}=={'NativeRGBProbe.dll','NativeRGBProbe.runtimeconfig.json',*{'Ofdrw.'+n+'.dll'for n in ['Core','Reader','Packaging','Font','Graphics','Imaging']}}
for e in replay['beforeFiles']:
 f=b/'independent'/replay['minimalBeforeDirectory']/e['name'];assert sha(f)==e['sha256']and f.stat().st_size==e['bytes'];keep(f,'independent/'+replay['minimalBeforeDirectory']+'/'+e['name'])
for folder in ['pattern-rational','pattern-joint','pattern-joint-charged']:
 for name in ['report.json','manifest.json']:
  if(b/folder/name).exists():keep(b/folder/name,'attempts/'+folder+'/'+name)
for f in b.iterdir():
 if f.is_file()and f.suffix in ['.json','.xml','.log','.py']and f.name not in ['preservation-result.json','github-delivery.json','github-repository-confirmation.json','source-archive-verification.json','commit.log','push.log','recovery.log','final-delivery.json']and f.stat().st_size<=2*1024*1024:keep(f,'diagnostics/'+f.name)
for folder in ['composites','blocks','grouped_content','styles','precision','axial','nested_composites','radial','multistop']:keep(b/('regression-'+folder)/'acceptance.json','regressions/'+folder+'.json')
for name in ['tests.xml','acceptance.json']:keep(b/'publish-verified'/name,'publish/'+name)
for f in (r/'samples/documents/pattern-precision').iterdir():
 if f.is_file():keep(f,'public-sample/'+f.name)
for name in ['RECOVERY.txt','recovery-manifest.json','recovery-verification.json']:keep(b/'previous'/name,'previous/'+name)
keep(r/'LICENSE','licenses/MIT-LICENSE')
for name in ['OFL.txt','COPYRIGHT.txt','provenance.json']:keep(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,'licenses/'+name)
m={'stage':'increment43 native bounded rational Pattern and joint straight eligibility; original references retained','original60FailuresFixed':60,'original10PassesRetained':10,'wholeFixedROIPixels':9480,'wholeFixedROIFailuresBefore':218,'wholeFixedROIFailuresCurrent':0,'fullLibraryVisualAcceptancePassed':False,'priorArchiveEntries':len(prior),'files':[{'path':n,'bytes':f.stat().st_size,'sha256':sha(f)}for n,f in sorted(files.items())]};(out/'manifest.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');files['manifest.json']=out/'manifest.json'
for name,f in files.items():old['increment-43/'+name]=f.read_bytes()
tmp=archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(tmp,'w',zipfile.ZIP_DEFLATED)as z:
 for n,data in sorted(old.items()):
  p=pathlib.PurePosixPath(n);assert not p.is_absolute()and'..'not in p.parts and'\\'not in n;z.writestr(n,data)
with zipfile.ZipFile(tmp)as z:
 assert z.testzip()is None
 for n,h in prior.items():assert hashlib.sha256(z.read(n)).hexdigest()==h
 for e in m['files']:assert hashlib.sha256(z.read('increment-43/'+e['path'])).hexdigest()==e['sha256']
tmp.replace(archive);receipt={'priorEntriesPreserved':len(prior),'newManifestPayloads':len(m['files']),'archiveEntries':len(old),'archiveBytes':archive.stat().st_size,'archiveSHA256':sha(archive),'fullLibraryVisualAcceptancePassed':False};(b/'preservation-result.json').write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt))
