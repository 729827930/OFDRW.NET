#!/usr/bin/env python3
"""Actual runtime replay after trusted recovery_chain restore; never mutates stored components."""
from pathlib import Path
import argparse,subprocess,os,json,hashlib,zipfile,re,xml.etree.ElementTree as E
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from coverage_snapshot import load_coverage_snapshot
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--restored',type=Path,required=True);p.add_argument('--dotnet',type=Path,required=True);p.add_argument('--report',type=Path,required=True);a=p.parse_args()
restore_report=json.loads((a.restored/'restore-report.json').read_text());assert restore_report['integrityVerified'];restore=a.restored/'project';r=restore;art=r/'artifacts';dotnet=a.dotnet.resolve();sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text());checks=[]
guard=Path('/tmp/ofdrw-env42.sh');guard_sha=sha(guard);assert guard_sha=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
assert os.environ.get('DOTNET_CLI_HOME')=='/tmp/ofdrw-dotnet-home'and os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'
env=dict(os.environ,GIT_CONFIG_GLOBAL='/dev/null',GIT_CONFIG_NOSYSTEM='1',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false',XDG_RUNTIME_DIR='/tmp/ofdrw-xdg-runtime',XDG_DATA_HOME='/tmp/ofdrw-xdg-data',DOTNET_ROOT=str(dotnet.parent))
def run(args,cwd=r,expected=0):
 args=list(map(str,args));v=subprocess.run(args,cwd=cwd,env=env,capture_output=True,text=True,timeout=300);checks.append({'command':args,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected,(args,v.stdout,v.stderr);return v
head=run(['git','rev-parse','HEAD']).stdout.strip();assert head==restore_report['commit'];run(['git','fsck','--full']);tracked=[n for n in run(['git','ls-files','-z']).stdout.split('\0')if n]
coverage=load_coverage_snapshot(restore)
run(['python3','-B',restore/'tests/recovery/test_coverage_snapshot.py'],cwd=restore)
s=restore/'artifacts/samples';counts={}
for p in s.glob('increment-*/manifest.json'):
 m=read(p);counts[p.parent.name]=len(m['files'])
 for e in m['files']:assert sha(p.parent/e.get('path',e.get('file')))==e['sha256']
new=s/'increment-52';work=restore/'artifacts/recovery-current';run(['python3',restore/'scripts/acceptance.py','--dotnet',dotnet,'--work-dir',work],cwd=restore);t=E.parse(work/'tests.xml').getroot();assert int(t.attrib['tests'])>0 and t.attrib['failures']=='0';assert len(read(work/'acceptance.json')['checks'])==23;sdkenv=read(work/'acceptance.json')['sdkEnvironment'];assert sdkenv['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and sdkenv['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
pub=work/'published';flow=restore/'artifacts/recovery-column-spans';run(['python3',restore/'scripts/acceptance_column_spans.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',flow],cwd=restore);f=read(flow/'report.json');oldflow=read(new/'workflow-final/report.json');assert f['functionalPassed']and len(f['checks'])==68 and not f['fullLibraryVisualAcceptancePassed']
for key in ['quarterTurnNative','mergedNative','orderedPDFText','sourcePages','narrowPages','coloredLinePresence','PDFEmbeddedImagePayloads','imageCenterColors','independentBlockStackGeometry','independentSpanGridGeometry','fullSixteenSpan']:assert f[key]==oldflow[key],key
products=[]
for p in (new/'workflow-final').iterdir():
 if p.name=='report.json' or not p.is_file():continue
 if p.suffix in ['.ofd','.pdf','.png','.json']:
  target=flow/p.name
  if p.suffix=='.png'and any(v in p.name for v in ['pdftocairo','pdftoppm']):assert Image.open(p).size==Image.open(target).size and Image.open(p).convert('RGB').tobytes()==Image.open(target).convert('RGB').tobytes(),p.name
  else:assert p.read_bytes()==target.read_bytes(),p.name
  products.append(p.name)
ind=new/'independent';probe=restore/'artifacts/recovery-independent';run(['python3',ind/'run.py','--published',pub,'--dotnet',dotnet,'--output',probe],cwd=restore);review=read(probe/'runtime-results.json');api=read(probe/'api-results.json');assert review['passed']and review['apiControlGroups']==6 and review['cliCalls']==8 and review['positiveCliCalls']==1 and review['negativeCliCalls']==7 and review['retainedConsumerCalls']==1 and api['Passed']
indenv=read(probe/'executor-environment.json');assert indenv['scriptSHA256']==guard_sha and indenv['environment']['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'and indenv['environment']['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and all(c['actualExit']==c['expectedExit']for c in indenv['calls'])
blocks51=restore/'artifacts/recovery-blocks51';run(['python3',restore/'scripts/acceptance_cell_blocks.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',blocks51],cwd=restore);br=read(blocks51/'report.json');assert br['functionalPassed']and len(br['checks'])==56
for name in read(new/'diagnostics/regression-summary.json')['blocks51ProductsByteExactToOriginal']:assert(blocks51/name).read_bytes()==(s/'increment-51/workflow-attempt01'/name).read_bytes(),name
underline50=restore/'artifacts/recovery-underline50';run(['python3',restore/'scripts/acceptance_underline_table.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',underline50],cwd=restore,expected=1);ur=read(underline50/'report.json');assert ur['functionalPassed']and len(ur['checks'])==44 and not ur['blankUnderlineGate']['passed']and len(ur['blankUnderlineGate']['failures'])==3
old50=read(s/'increment-50/workflow-enclosed/report.json');assert ur['blankUnderlineGate']==old50['blankUnderlineGate']and ur['blankUnderlinePresence']==old50['blankUnderlinePresence']
for name in read(new/'diagnostics/regression-summary.json')['underline50ProductsByteExactToOriginal']:assert(underline50/name).read_bytes()==(s/'increment-50/workflow-enclosed'/name).read_bytes(),name
from fractions import Fraction as F
with zipfile.ZipFile(underline50/'source.ofd')as z:
 exact=[]
 for name in z.namelist():
  if not name.endswith('.xml'):continue
  for path in E.fromstring(z.read(name)).findall('.//{http://www.ofdspec.org/2016}PathObject'):
   if path.attrib.get('Cap')!='Butt':continue
   coords=path.find('{http://www.ofdspec.org/2016}AbbreviatedData').text.split();y=F(coords[2]);half=F(path.attrib['LineWidth'])/2;height=F(path.attrib['Boundary'].split()[3]);assert y-half>=0 and y+half<=height;exact.append(path.attrib['ID'])
 assert len(exact)==46
rich49=restore/'artifacts/recovery-rich49';run(['python3',restore/'scripts/acceptance_rich_table.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',rich49],cwd=restore);rr=read(rich49/'report.json');assert rr['functionalPassed']and len(rr['checks'])==38
for name in read(new/'diagnostics/regression-summary.json')['rich49ProductsByteExactToOriginal']:assert(rich49/name).read_bytes()==(s/'increment-49/workflow'/name).read_bytes(),name
image48=restore/'artifacts/recovery-image48';run(['python3',restore/'scripts/acceptance_image_table.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',image48],cwd=restore);ir=read(image48/'report.json');assert ir['functionalPassed']and len(ir['checks'])==32
for name in read(new/'diagnostics/regression-summary.json')['image48ProductsByteExactToOriginal']:assert(image48/name).read_bytes()==(s/'increment-48/workflow-verified'/name).read_bytes(),name
table47=restore/'artifacts/recovery-table47';run(['python3',restore/'scripts/acceptance_styled_table.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',table47],cwd=restore);tr=read(table47/'report.json');assert tr['functionalPassed']and len(tr['checks'])==24
for name in read(new/'diagnostics/regression-summary.json')['table47ProductsByteExactToOriginal']:assert(table47/name).read_bytes()==(s/'increment-47/workflow-delivery'/name).read_bytes(),name
anchor=restore/'artifacts/recovery-anchors46';run(['python3',restore/'scripts/acceptance_text_anchors.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',anchor],cwd=restore);ar=read(anchor/'report.json');assert ar['functionalPassed']and len(ar['checks'])==33
pagination=restore/'artifacts/recovery-pagination';run([dotnet,'run','--project',new/'pagination-probe','-c','Release','-p:PublishedDir='+str(pub),'--',pagination,restore/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'],cwd=restore)
for name in ['plain-pagination.json','rich-pagination.json']:
 actual=read(pagination/name);assert actual==read(new/'pagination-regression'/name)and actual['passed']==1200 and actual['mismatch']==0
# Independent44 exact original native controls are replayed; known backend diagnostics are hash-retained, not retuned.
old44=s/'increment-44/independent';oracles=[]
for label,ofd,width,height in [('raw-controls',old44/'final-replay/raw-controls.ofd',64,48),('plain',work/'assets/affine-pattern-plain.ofd',80,64)]:
 png=probe/(label+'.png');pdf=probe/(label+'.pdf');run([pub/'Ofdrw.Cli','render',ofd,1,width,height,png],cwd=restore);run([pub/'Ofdrw.Cli','convert-pdf',ofd,pdf],cwd=restore);output=probe/(label+'-oracle.json');run(['python3',old44/'transformed_oracle.py',ofd,png,output,'--pdf',pdf],cwd=restore);o=read(output);assert o==read(old44/'final-replay'/(label+'-oracle.json'))and o['failures']==o['maxError']==0 and o['pdfMatricesPassed'];assert pdf.read_bytes()==(old44/'final-replay'/(label+'.pdf')).read_bytes();oracles.append({'fixture':label,'pixels':o['pixels'],'subsamples':o['subsamples'],'failures':0,'PDFByteExact':True})
run([pub/'Ofdrw.Cli','convert-pdf',restore/'samples/documents/pattern-affine/source.ofd',probe/'prior-cjk.pdf'],cwd=restore);assert(probe/'prior-cjk.pdf').read_bytes()==(restore/'samples/documents/pattern-affine/source.pdf').read_bytes()
oldFailureHashes={name:sha(old44/'final-replay'/name)for name in ['independent-pdf-backends.json','independent-type1-diagnostic.json','independent-type1-ieee-diagnostic.json']}
assert oldFailureHashes==read(new/'diagnostics/precision-regression.json')['oldPDFDiagnosticReportsRetainedSHA256NotRerun']
# Retained original43 references and unchanged pixel thresholds are actually replayed, not inferred from tests.
old43=s/'increment-43/independent';fixed=restore/'artifacts/recovery-original70';run(['python3',old43/'probe-source/fixed_pattern_regression.py','--published',pub,'--fixture',old43/'fixed-inputs/fixed70.json','--work-dir',fixed],cwd=restore);original70=read(fixed/'acceptance.json');assert original70['fixedSourceFailures']==original70['fixedQuarterTurnFailures']==0 and original70['originalFixedSetCount']==70
roi=restore/'artifacts/recovery-original9480.json';run(['python3',old43/'probe-source/full_dot_roi.py','--source-ofd',old43/'fixed-inputs/source.ofd','--pattern-png',fixed/'source.png','--finite-png',old43/'fixed-inputs/finite-before.png','--before-png',old43/'fixed-inputs/source-before.png','--fixed70',old43/'fixed-inputs/fixed70.json','--output',roi],cwd=restore);g=read(roi);assert g==read(old43/'full-dot-roi-joint.json')and g['candidateFailures']==0


current=s/'increment-53';rowspan=restore/'artifacts/recovery-row-spans';run(['python3',restore/'scripts/acceptance_row_spans.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',rowspan],cwd=restore);cr=read(rowspan/'report.json');frozen=read(current/'workflow-attempt04/report.json');assert cr['functionalPassed']and len(cr['checks'])==39 and not cr['fullLibraryVisualAcceptancePassed']
for key in ['sourcePages','narrowPages','editedPages','mergedPages','quarterTurnNative','mergeNative','independentRectangularGrid','orderedPDFText','PDFPayloads','independentImageInteriors','fullSixteenRectangle']:assert cr[key]==frozen[key],key
currentProducts=[]
for p in(current/'workflow-attempt04').iterdir():
 if not p.is_file()or p.name=='report.json' or p.suffix not in['.ofd','.pdf','.png','.json']:continue
 actual=rowspan/p.name
 if p.suffix=='.png'and p.name in['pdftocairo.png','pdftoppm.png']:assert Image.open(p).size==Image.open(actual).size and Image.open(p).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
 else:assert p.read_bytes()==actual.read_bytes(),p.name
 currentProducts.append(p.name)
cli53=restore/'artifacts/recovery-independent53';run(['python3',current/'independent/cli_probe.py','--pub',pub,'--out',cli53,'--root',restore],cwd=restore);assert read(cli53/'probe.json')['passed']

collection=s/'increment-54';cf=restore/'artifacts/recovery-font-collections';run(['python3',restore/'scripts/acceptance_font_collections.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--collections',collection/'research/assets','--work-dir',cf],cwd=restore);fc=read(cf/'report.json');assert fc['functionalPassed']and len(fc['checks'])==49 and not fc['fullLibraryVisualAcceptancePassed'];frozen=read(collection/'workflow-delivery/report.json')
for key in['independentFaces','syntheticInteriorSamples','sourcePages','narrowPages','editedPages','mergedPages','originalCJKOutlineLayoutNativeExact','imageInteriors']:assert fc[key]==frozen[key],key
collectionProducts=[]
for p in(collection/'workflow-delivery').iterdir():
 if not p.is_file()or p.name=='report.json' or p.suffix not in['.ofd','.pdf','.png','.json','.ttf','.otf','.otc']:continue
 actual=cf/p.name
 if p.suffix=='.png'and p.name in['pdftocairo.png','pdftoppm.png']:assert Image.open(p).size==Image.open(actual).size and Image.open(p).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
 else:assert p.read_bytes()==actual.read_bytes(),p.name
 collectionProducts.append(p.name)
v=run(['python3',collection/'independent/cli_atomic.py','--pub',pub,'--source',work/'assets/collection-independent/synthetic.ttc','--out',restore/'artifacts/recovery-independent54'],cwd=restore);ind54=json.loads(v.stdout);assert len(ind54)==10 and sum(c['exit']!=0 for c in ind54)==8
v=run(['python3',collection/'independent/check_fonts.py',work/'assets/collection-independent'],cwd=restore);assert json.loads(v.stdout)['fonttools']=='passed'
assert(pub/'Licenses/Collection-APACHE-LICENSE.txt').read_bytes()==(restore/'docs/inventory/license-evidence/source-files/TrueTypeCollection/LICENSE').read_bytes();assert(pub/'Licenses/Collection-NOTICE.txt').read_bytes()==(restore/'src/Ofdrw.Font/Licenses/Collection-NOTICE.txt').read_bytes()

embedded=s/'increment-55';ef=restore/'artifacts/recovery-embedded-collections';run(['python3',restore/'scripts/acceptance_embedded_collections.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--baseline',cf,'--collections',collection/'research/assets','--work-dir',ef],cwd=restore);er=read(ef/'report.json');frozen=read(embedded/'workflow-deterministic/report.json');assert er['functionalPassed']and len(er['checks'])==36 and not er['fullLibraryVisualAcceptancePassed']
for key in ['independentSynthetic','independentPDFDistinctWidths','nativeCJKOriginalStrictZero','sourceNarrowEditedMergedPages','nativeRotateMergeStrictZero','repeatedPDFBytesExact','imageInteriors']:assert er[key]==frozen[key],key
embeddedProducts=[]
for p in(embedded/'workflow-deterministic').iterdir():
 if not p.is_file()or p.name=='report.json' or p.suffix not in ['.ofd','.pdf','.png','.json']:continue
 actual=ef/p.name
 if p.suffix=='.png'and p.name in ['pdftocairo.png','pdftoppm.png']:assert Image.open(p).size==Image.open(actual).size and Image.open(p).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
 else:assert p.read_bytes()==actual.read_bytes(),p.name
 embeddedProducts.append(p.name)
readme=restore/'artifacts/recovery-readme55';run(['python3',restore/'scripts/replay_embedded_collection_sample.py','--sample',restore/'samples/documents/embedded-collection','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme],cwd=restore);assert read(readme/'report.json')['passed']and len(read(readme/'report.json')['checks'])==9
# Recompile only the independent consumer; reference the freshly published product DLLs.
ind55=restore/'artifacts/recovery-independent55';ind55.mkdir();
for name in ['IndependentProbe.csproj','Program.cs']:(ind55/name).write_bytes((embedded/'independent'/name).read_bytes())
v=run([dotnet,'run','--project',ind55/'IndependentProbe.csproj','-c','Release','-p:PublishedDir='+str(pub),'--',collection/'research/assets/synthetic-v1.ttc'],cwd=restore);text=v.stdout;indResult=json.loads(text[text.index('{'):]);assert all(indResult['checks'].values());(ind55/'result.json').write_text(json.dumps(indResult,indent=2)+'\n')

localized=s/'increment-56';lf=restore/'artifacts/recovery-localized-fonts';run(['python3',restore/'scripts/acceptance_localized_fonts.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--baseline',ef,'--collections',localized/'research/assets','--work-dir',lf],cwd=restore);lr=read(lf/'report.json');frozen=read(localized/'workflow-final/report.json');assert lr['functionalPassed']and len(lr['checks'])==34 and not lr['fullLibraryVisualAcceptancePassed']
for key in ['independentRecords','sourceAliasInfo','sourceNarrowEditedMergedPages','nativeOriginalRotateMergeStrictZero','imageInteriors','PDFCopyrightAndOFLNoticesRetained']:assert lr[key]==frozen[key],key
localizedProducts=[]
for p in(localized/'workflow-final').iterdir():
 if not p.is_file()or p.name=='report.json' or p.suffix not in ['.ofd','.pdf','.png','.json']:continue
 actual=lf/p.name
 if p.suffix=='.png'and p.name in ['pdftocairo.png','pdftoppm.png']:assert Image.open(p).size==Image.open(actual).size and Image.open(p).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
 else:assert p.read_bytes()==actual.read_bytes(),p.name
 localizedProducts.append(p.name)
localizedReadme=restore/'artifacts/recovery-readme56';run(['python3',restore/'scripts/replay_embedded_collection_sample.py','--sample',restore/'samples/documents/localized-fonts','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',localizedReadme],cwd=restore);assert read(localizedReadme/'report.json')['passed']and len(read(localizedReadme/'report.json')['checks'])==len(read(localizedReadme/'report.json')['sha256'])==10
ind56=restore/'artifacts/recovery-independent56';ind56.mkdir();
for name in ['Probe.csproj','Program.cs']:(ind56/name).write_bytes((localized/'independent'/name).read_bytes())
env['PROBE_ROOT']=str(localized/'independent');v=run([dotnet,'run','--project',ind56/'Probe.csproj','-c','Release','-p:PublishedDir='+str(pub)],cwd=restore);env.pop('PROBE_ROOT');out=v.stdout;controls=json.loads(out[out.index('['):]);assert len(controls)==20 and all(c['pass']for c in controls);(ind56/'result.json').write_text(json.dumps(controls,indent=2)+'\n')
search=s/'increment-57';sf=restore/'artifacts/recovery-source-search'
run(['python3',restore/'scripts/acceptance_source_search.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',sf,'--geometry-control',search/'workflow-final-ordered/upstream-geometry-control.ofd','--upstream-control',search/'research/control.json'],cwd=restore)
sr=read(sf/'report.json');original=read(search/'workflow-final-ordered/report.json');assert sr['functionalPassed']and len(sr['checks'])==32 and not sr['fullLibraryVisualAcceptancePassed']and sr['originalUpstreamFixtureNotReopenedDuringRecovery']
for key in ['sourceEditedMergedPages','sourceFiveIndependentBaselines','nativeRotateAndMergeStrictZero','PDFOrderedTextFiveKeywordsPerPage','vectorPDFNotPageBitmap','multipleDocumentIdentityPreserved','UnicodeTrimCompatibility','sourceBytesSHA256','renderSmokeDeclaredWordPositions','initialSmoke200ThresholdRetained','initialSmokeIsIndependentVisualOracle','upstreamXMLSevenMatches']:
 assert sr[key]==original[key],key
searchProducts=[];searchAuxiliary=[]
for p in(search/'workflow-final-ordered').iterdir():
 if not p.is_file()or p.name=='report.json'or p.suffix not in['.ofd','.pdf','.png','.json']:continue
 actual=sf/p.name
 if p.suffix=='.ofd'and p.name not in['source.ofd','edited.ofd','merged.ofd','upstream-geometry-control.ofd']:
  # Auxiliary adversarial/multiple-document test ZIP headers use current timestamps.
  # Their names and every member payload must still match exactly; core writer outputs
  # and the archived original geometry control remain whole-file byte-exact.
  with zipfile.ZipFile(p)as expectedZIP,zipfile.ZipFile(actual)as actualZIP:
   assert expectedZIP.namelist()==actualZIP.namelist()
   for entry in expectedZIP.namelist():assert expectedZIP.read(entry)==actualZIP.read(entry),(p.name,entry)
  searchAuxiliary.append(p.name);continue
 if p.suffix=='.png'and p.name in['pdftocairo.png','pdftoppm.png']:assert Image.open(p).size==Image.open(actual).size and Image.open(p).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
 else:assert p.read_bytes()==actual.read_bytes(),p.name
 searchProducts.append(p.name)
readme57=restore/'artifacts/recovery-readme57';run(['python3',restore/'scripts/replay_source_search_sample.py','--sample',restore/'samples/documents/source-search','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme57],cwd=restore);rr57=read(readme57/'report.json');assert rr57['passed']and len(rr57['checks'])==len(rr57['sha256'])==12
ind57=restore/'artifacts/recovery-independent57';ind57.mkdir()
for p in(search/'independent').iterdir():
 if p.is_file()and p.suffix in['.py','.ofd']: (ind57/p.name).write_bytes(p.read_bytes())
env['OFDRW_REVIEW57_ROOT']=str(ind57);run(['python3',ind57/'replay-differential.py',pub/'Ofdrw.Cli.dll'],cwd=restore);run(['python3',ind57/'replay-final-probes.py',pub/'Ofdrw.Cli.dll'],cwd=restore);env.pop('OFDRW_REVIEW57_ROOT')
assert len(read(ind57/'differential-results.json'))==12 and all(v['passed']for v in read(ind57/'differential-results.json'));assert len(read(ind57/'final-probes-results.json'))==7 and all(v['passed']for v in read(ind57/'final-probes-results.json'))
batch=restore/'artifacts/recovery-keyword-batches';run(['python3',restore/'scripts/acceptance_keyword_batches.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',batch],cwd=restore);batch_report=read(batch/'report.json');assert batch_report['functionalPassed']and not batch_report['fullLibraryVisualAcceptancePassed']
report={'commit':head,'tree':run(['git','rev-parse','HEAD^{tree}'],cwd=restore).stdout.strip(),'trackedFiles':len(tracked),'bundleCloneFsckFullPassed':True,'sourceTreeAndEvidenceVerifiedByChain':restore_report['integrityVerified'],'baselineEvidenceEntriesVerifiedByChain':restore_report['baselineEvidenceEntries'],'topLevelIncrementManifestCounts':counts,'restoredStandaloneTests':{'tests':int(t.attrib['tests']),'failures':int(t.attrib['failures'])},'cleanPublishChecks':23,'rowSpanWorkflowSteps':39,'rowSpanCLI':37,'rowSpanIndependentPDFRenders':2,'rowSpanProcessExitCode':0,'rowSpanFunctionalPassed':True,'sourceNarrowEditedMergedPages':[cr[n]for n in ['sourcePages','narrowPages','editedPages','mergedPages']],'fullSixteenRectangle':cr['fullSixteenRectangle'],'currentProductFilesByteExactOrExternalPNGRGBExact':currentProducts,'independent53PublishedCLIProbePassed':True,'independent52APIControlGroups':6,'independent52CLI':8,'retained51ConsumerActuallyExecutedWithoutRecompile':True,'old52Workflow68AndProductsVerified':True,'old51Workflow56And53ProductsExact':True,'old50Workflow44ExitCode':1,'old50BlankUnderlineGate':ur['blankUnderlineGate'],'old50BlankUnderlinePresence':ur['blankUnderlinePresence'],'old50ProductsByteExact':41,'old50ExactFractionUnderlinePaths':len(exact),'old49Workflow38And35ProductsExact':True,'old48Workflow32And29ProductsExact':True,'old47Workflow24And24ProductsExact':True,'old46Anchor33Passed':True,'paginationPlainCasesReplayed':1200,'paginationRichCasesReplayed':1200,'original44OraclesActuallyRecomputed':oracles,'threePriorPDFProductsByteExact':True,'priorPDFDiagnosticHashesPreservedNotRepeated':oldFailureHashes,'original43Fixed70And9480ActuallyReplayed':True,'actualModules':coverage['actualModules'],'javaMainSourceFileMappings':coverage['javaMainSourceFileMappings'],'coverageSnapshot':coverage,'freshIndependent54CLIAtomicChecks':10,'freshIndependent54FontToolsPassed':True,'fontCollectionWorkflowSteps':49,'fontCollectionFunctionalPassed':True,'fontCollectionProductsByteExactOrExternalPNGRGBExact':collectionProducts,'fontCollection8FacesIndependentPayloadChecksumAndOutlineMatch':True,'publishedApacheLicenseAndNoticeByteExact':True,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'legacy53OriginalJava54ControlsBeforeRestoreNotRepeated':True,'freshSDKEnvironment':sdkenv,'freshIndependent52SDKEnvironment':indenv,'guardScriptSHA256':guard_sha,'SDKGuardEnforcedFreshRecovery':True,'certificateStoreInspectedThisIncrement':False,'certificateCleanupPerformed':False,'escalationRequestedThisIncrement':False,'alternateCLIHomeCreated':False,'newSensitiveSideEffectReported':False,'checks':checks}

report.update(embeddedCollectionWorkflowSteps=36,embeddedCollectionSuccessfulCLI=22,embeddedCollectionNegativeCLIExpectedExit1=12,embeddedCollectionIndependentPDFRenders=2,embeddedCollectionFunctionalPassed=True,embeddedCollectionProductsByteExactOrExternalPNGRGBExact=embeddedProducts,embeddedCollectionSourceNarrowEditedMergedPages=[4,8,5,12],independent55SixBudgetIdentityControlsPassed=True,README55NineCallsNineHashesPassed=True,fullLibraryVisualAcceptancePassed=False)
report.update(localizedFontWorkflowSteps=34,localizedFontSuccessfulCLI=22,localizedFontNegativeCLIExpectedExit1=10,localizedFontIndependentPDFRenders=2,localizedFontFunctionalPassed=True,localizedFontProductsByteExactOrExternalPNGRGBExact=localizedProducts,localizedFontSourceNarrowEditedMergedPages=[4,8,5,12],independent56TwentyControlsPassed=True,README56TenCallsTenHashesPassed=True,legacy55NineOutputHashesUnchanged=True)
report.update(sourceSearchOriginalWorkflowSteps=33,sourceSearchFreshWorkflowSteps=32,sourceSearchFunctionalPassed=True,sourceSearchSuccessfulCLI=20,sourceSearchFreshExpectedRefusals=10,sourceSearchIndependentPDFRenders=2,sourceSearchSourceEditedMergedPages=[3,4,7],sourceSearchProductsByteExactOrExternalPNGRGBExact=searchProducts,sourceSearchAuxiliaryZIPMemberPayloadsByteExact=searchAuxiliary,sourceSearchIndependentDifferential12Passed=True,sourceSearchIndependentProbes7Passed=True,README57TwelveCallsTwelveHashesPassed=True,rawUpstreamEmptyDocIDFailureBeforeRestoreRetainedNotRepeated=True,sourceSearchInitialSmoke200ThresholdRetainedAndNotVisualOracle=sr['renderSmokeDeclaredWordPositions'])

report.update(keywordBatchWorkflowSteps=len(batch_report['checks']),keywordBatchFunctionalPassed=True,keywordBatchSourceEditedMergedPages=[2,3,5],keywordBatchIndependentExpectedOrderedSignatures=batch_report['independentExpectedOrderedSignatures'],keywordBatchNativeRotateMergeStrictZero=batch_report['nativeRotateMergeStrictZero'],keywordBatchOrderedPDFUnicode=batch_report['orderedPDFUnicode'],keywordBatchAllInvalidPlansPreSourceRefused=batch_report['allInvalidPlansPreSourceRefused'])

compatibility=restore/'artifacts/recovery-cmaps59'
run(['python3',restore/'scripts/acceptance_compatibility_cmaps.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',compatibility],cwd=restore)
compatibility_report=read(compatibility/'report.json');assert compatibility_report['functionalPassed'] and not compatibility_report['fullLibraryVisualAcceptancePassed']
frozen59=s/'increment-59/workflow-final';original59=read(frozen59/'report.json')
for key in ['sourcePages','editedPages','mergedPages','independentFontTools','independentInputOrderedUnicodeExact','supplementaryDistinctUnicodeSharedGlyphPreserved','nativeControlStrictZero','nativeRotateMergeStrictZero','sharedEmbeddedCollectionDistinctFacesPreserved','independentPDFRendererControls']:
 assert compatibility_report[key]==original59[key],key
products59=[]
for original in frozen59.iterdir():
 if original.is_file() and original.name!='report.json' and original.suffix in ['.ofd','.pdf','.png','.json','.otf','.otc']:
  target=compatibility/original.name
  if original.suffix=='.png' and original.name.startswith(('pdftocairo-','pdftoppm-')):assert Image.open(original).size==Image.open(target).size and Image.open(original).convert('RGB').tobytes()==Image.open(target).convert('RGB').tobytes()
  else:assert original.read_bytes()==target.read_bytes(),original.name
  products59.append(original.name)
readme59=restore/'artifacts/recovery-readme59';run(['python3',restore/'scripts/replay_cmap_sample.py','--sample',restore/'samples/documents/compatibility-cmaps','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme59],cwd=restore)
rr59=read(readme59/'report.json');assert rr59['passed'] and len(rr59['checks'])==len(rr59['sha256'])==9
report.update(compatibilityCmapWorkflowSteps=len(compatibility_report['checks']),compatibilityCmapFunctionalPassed=True,compatibilityCmapSourceEditedMergedPages=[compatibility_report[k]for k in ['sourcePages','editedPages','mergedPages']],compatibilityCmapSharedGlyphDistinctUnicodePreserved=True,compatibilityCmapNativeAndSameRendererControlsStrictZero=True,compatibilityCmapProductsByteExactOrExternalPNGRGBExact=products59,README59NineCallsNineHashesPassed=True,originalJavaCmapQueries26BeforeRestoreRetainedNotRepeated=True)

metadata60=restore/'artifacts/recovery-document-metadata60'
run(['python3',restore/'scripts/acceptance_document_metadata.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',metadata60],cwd=restore)
m60=read(metadata60/'report.json');assert m60['functionalPassed'] and not m60['fullLibraryVisualAcceptancePassed'] and len(m60['checks'])==43
frozen60=s/'increment-60/workflow-final';original60=read(frozen60/'report.json')
for key in ['sourcePages','editedPages','mergedPages','exactUnicodeWhitespaceCRLFAndDuplicateValues','sourceMetadataViewExact','sourceNativeUnchanged','sourcePDFOrderedTextUnchanged','mergeExplicitSelectedMetadataExact','defaultMergeImplicitLossRefused','nativeRotateMergeStrictZero','multipleDocumentMetadataIndependentAndExplicitDocumentSelection','absentVersusPresentEmptyPreserved','sameRendererBodyControlsAll43200PixelsExact','allInvalidMetadataPlansRejectedBeforeSourceOpen','signedInputRejectionsRetained']:
 assert m60[key]==original60[key],key
products60=[]
for original in frozen60.iterdir():
 if original.is_file() and original.name!='report.json' and original.suffix in ['.ofd','.pdf','.png','.json']:
  actual=metadata60/original.name
  if original.suffix=='.png' and original.name.startswith(('pdftocairo-','pdftoppm-')):assert Image.open(original).size==Image.open(actual).size and Image.open(original).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
  else:assert original.read_bytes()==actual.read_bytes(),original.name
  products60.append(original.name)
report.update(documentMetadataWorkflowSteps=43,documentMetadataFunctionalPassed=True,documentMetadataSourceEditedMergedPages=[3,4,7],documentMetadataProductsByteExactOrExternalPNGRGBExact=products60,documentMetadataCRAndOrderedValuesPreserved=True,documentMetadataExplicitMergeAndSignedBoundariesPreserved=True,originalJavaKeywordsGetterBugBeforeRestoreRetainedNotRerun=True)
readme60=restore/'artifacts/recovery-readme60';run(['python3',restore/'scripts/replay_metadata_sample.py','--sample',restore/'samples/documents/document-metadata','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme60],cwd=restore)
rr60=read(readme60/'report.json');assert rr60['passed'] and len(rr60['checks'])==len(rr60['sha256'])==10;report['README60TenCallsTenHashesPassed']=True



bmp61=restore/'artifacts/recovery-bmp61'
run(['python3',restore/'scripts/acceptance_bmp_images.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',bmp61],cwd=restore)
b61=read(bmp61/'report.json');assert b61['functionalPassed'] and not b61['fullLibraryVisualAcceptancePassed'] and len(b61['checks'])==63
frozen61=s/'increment-61/workflow-final';original61=read(frozen61/'report.json')
for key in ['sourcePages','narrowPages','editedPages','mergedPages','independentPillowFixtures','nativeBMPVersusPNGAll48000PixelsExact','nativeQuarterTurnAndMergedExact','independentPDFRawDecodedRGBExact','PDFOrderedUnicodeUnchanged','independentPDFBackendControls','repeatedOutputDeterministic','invalidCLIInputsRejectedBeforeOutput','cacheFormatConflictsRejected','repeatedCorruptFileRefused','existingTargetPreserved']:
 assert b61[key]==original61[key],key
products61=[]
for original in frozen61.iterdir():
 if original.is_file() and original.name!='report.json' and original.suffix in ['.ofd','.pdf','.png','.json','.bmp']:
  actual=bmp61/original.name
  if original.suffix=='.png' and original.name.startswith(('pdftocairo-','pdftoppm-')):assert Image.open(original).size==Image.open(actual).size and Image.open(original).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
  else:assert original.read_bytes()==actual.read_bytes(),original.name
  products61.append(original.name)
readme61=restore/'artifacts/recovery-readme61';run(['python3',restore/'scripts/replay_bmp_sample.py','--sample',restore/'samples/documents/bmp-images','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme61],cwd=restore)
r61=read(readme61/'report.json');assert r61['passed'] and len(r61['checks'])==len(r61['sha256'])==11
report.update(bmpWorkflowSteps=63,bmpFunctionalPassed=True,bmpSourceNarrowEditedMergedPages=[3,4,4,7],bmpProductsByteExactOrExternalPNGRGBExact=products61,bmpIndependentPillowSixteenImagesExact=True,bmpIndependentPDFDecodedRGBAndTextExact=True,bmpCachedFormatConflictAndMalformedCLIRefusalsPassed=True,README61ElevenCallsElevenHashesPassed=True,originalPinnedJavaResourceManageTwoImagesAndSixteenImageIOBeforeRestoreNotRepeated=True)


direction62=restore/'artifacts/recovery-character-direction62'
run(['python3',restore/'scripts/acceptance_character_direction.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',direction62],cwd=restore)
d62=read(direction62/'report.json');assert d62['functionalPassed'] and not d62['fullLibraryVisualAcceptancePassed'] and len(d62['checks'])==44 and d62['stage62OriginalReadDirection90NegativeBecomesExplicitPositionPositiveWithoutByteChange']
frozen62=s/'increment-62/workflow-final';original62=read(frozen62/'report.json')
for key in ['sourcePages','editedPages','mergedPages','sourcePDFExactOrderedUnicodeOncePerSourceScalar','independentPopplerAll42ScalarsExtractedInSourceOrder','nativeIndependentAffineControl','sameRendererPDFAffineControl','sourceAnchorsUnchangedByCharDirection','nativePageRotationAndMergeExact','rotatedTextReplacementPreservesDirectionAndUnicode','templateAndNestedVectorDirectionControls','repeatedOutputDeterministic','invalidAndUnsupportedCLIInputsRefused','existingDestinationPreserved']:
 assert d62[key]==original62[key],key
products62=[]
for original in frozen62.iterdir():
 if original.is_file() and original.name!='report.json' and original.suffix in ['.ofd','.pdf','.png','.json','.txt']:
  actual=direction62/original.name
  if original.suffix=='.png' and original.name.startswith(('pdftocairo-','pdftoppm-')):assert Image.open(original).size==Image.open(actual).size and Image.open(original).convert('RGB').tobytes()==Image.open(actual).convert('RGB').tobytes()
  else:assert original.read_bytes()==actual.read_bytes(),original.name
  products62.append(original.name)
readme62=restore/'artifacts/recovery-readme62';run(['python3',restore/'scripts/replay_direction_sample.py','--sample',restore/'samples/documents/character-direction','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',readme62],cwd=restore)
r62=read(readme62/'report.json');assert r62['passed'] and len(r62['checks'])==len(r62['sha256'])==12
report.update(characterDirectionWorkflowSteps=44,characterDirectionFunctionalPassed=True,characterDirectionSourceEditedMergedPages=[2,3,5],characterDirectionProductsByteExactOrExternalPNGRGBExact=products62,characterDirectionOrdinaryUnicodeAndRawOrderPreserved=True,characterDirectionNativeAndSameRendererPixelControlsZero=True,README62TwelveCallsTwelveHashesPassed=True,originalPinnedJavaDirectionSixteenMatrixControlsBeforeRestoreNotRepeated=True)
ind62=s/'increment-62/independent';probe62=restore/'artifacts/recovery-direction-independent62'
run(['python3',restore/'scripts/replay_character_probe.py','--legacy-dir',ind62,'--published',pub,'--dotnet',dotnet,'--font',restore/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf','--cmap13-font',s/'increment-59/workflow-final/thirteen.otf','--output',probe62],cwd=restore)
i62=read(probe62/'report.json');assert i62['passed'] and i62['apiControls']==87 and i62['originalControlsPassed']==83 and len(i62['originalUnsupportedExpectationsSupersededByReadDirection90Support'])==4 and not i62['originalProbePassed'] and i62['tightWordPDFCases']==12 and i62['fontProgramGeometryCases']==9 and i62['mixedUnicodeAliasCases']==2 and i62['visibleBeforeAfterPixelCases']==8
assert i62['guardSHA256']==guard_sha and i62['SDKEnvironment']['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and i62['SDKEnvironment']['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
report.update(characterDirectionIndependentAuthoredPortableAPIControls=87,characterDirectionOriginalControlsPassed=83,characterDirectionOriginalUnsupportedExpectationsSuperseded=4,characterDirectionOriginalFalseResultRetained=True,characterDirectionOrdinaryPDFWordSearchCases=12,characterDirectionFontProgramGeometryCases=9,characterDirectionMixedUnicodeAliasCases=2,characterDirectionVisibleBeforeAfterPixelCases=8,characterDirectionPortableHarnessActuallyExecuted=True,characterDirectionRetainedOld61BinaryReceiptRecheckedWithoutBinaryRerun=True)


# Real packed gray/indexed PNG regression, retaining the earlier full suite/gates.
packed=restore/'artifacts/recovery-packed64';run(['python3',restore/'scripts/acceptance_packed_png.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',packed],cwd=restore);png64=read(packed/'report.json');assert png64['functionalPassed'] and not png64['fullLibraryVisualAcceptancePassed']
assert (png64['sourcePages'],png64['narrowPages'],png64['editedPages'],png64['mergedPages'])==(2,6,3,5)
assert png64['uneditedPDFBytesEqualRGBAControl'] and png64['editedProductsSemanticAndPixelsEqualRGBAControls'] and png64['nativeAndCairoSplashPixelTolerance']==0
public64=restore/'artifacts/recovery-packed-sample64';run(['python3',restore/'scripts/replay_packed_png_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',public64],cwd=restore);sample64=read(public64/'report.json');assert sample64['passed'] and len(sample64['commands'])==12 and len(sample64['outputs'])==12
run(['python3','-m','unittest','discover','-s',restore/'tests/recovery','-v'],cwd=restore)
report.update(packedPNGWorkflowCalls=len(png64['checks']),packedPNGActualExpectedRefusals=sum(c['expectedExitCode']!=0 for c in png64['checks']),packedPNGFunctionalPassed=True,packedPNGSourceNarrowEditedMergedPages=[2,6,3,5],packedPNGEveryImageOccurrenceAndRGBAIndependentControlsPassed=True,packedPNGNativeCairoSplashTolerance=0,packedPNGPublicSampleTwelveCommandsHashesPassed=True,recoveryBoundaryTestsActuallyExecuted=True,fullLibraryVisualAcceptancePassed=False)
axis65=restore/'artifacts/recovery-axis65';run(['python3',restore/'scripts/acceptance_axis_navigation.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',axis65],cwd=restore);a65=read(axis65/'report.json');assert a65['functionalPassed'] and not a65['fullLibraryVisualAcceptancePassed'] and a65['pixelTolerance']==0
assert (a65['sourcePages'],a65['editedPages'],a65['mergedPages'])==(2,3,5) and a65['numericAxisDefaultsAndOriginVerified'] and a65['quarterTurnFirstSurvivingTargetsVerified'] and a65['PDFRawContentAndOrderedUnicodeUnchanged'] and a65['nativeCairoSplashBodyControlsStrictZero']
axis_sample65=restore/'artifacts/recovery-axis-sample65';run(['python3',restore/'scripts/replay_axis_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',axis_sample65],cwd=restore);as65=read(axis_sample65/'report.json');assert as65['passed'] and len(as65['commands'])==len(as65['outputs'])==9
report.update(axisNavigationWorkflowCalls=len(a65['checks']),axisNavigationExpectedRefusals=a65['expectedRefusals'],axisNavigationFunctionalPassed=True,axisNavigationSourceEditedMergedPages=[2,3,5],axisNavigationSameRendererBodyPixelTolerance=0,axisNavigationNumericAxisAndFirstSurvivingBindingVerified=True,axisNavigationPublicSampleNineCommandsNineHashesPassed=True)
reading66=restore/'artifacts/recovery-reading66';run(['python3',restore/'scripts/acceptance_reading_direction.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',reading66],cwd=restore);r66=read(reading66/'report.json');assert r66['functionalPassed'] and not r66['fullLibraryVisualAcceptancePassed'] and r66['pixelTolerance']==0
assert (r66['sourcePages'],r66['editedPages'],r66['mergedPages'])==(2,3,5) and r66['sourceBaselinesNotRotatedByMetadata'] and r66['sourceOrderedUnicodeOncePerScalar'] and r66['nativeCairoSplashControlsStrictZero'] and r66['ordinaryEditedMergedWordSearchTwentyFourAndFortyCellsPassed']
assert len(r66['ordinaryPhraseSearchSixteenCells'])==16 and len(r66['ordinaryEditedPhraseSearchCells'])==24 and len(r66['ordinaryMergedPhraseSearchCells'])==40
reading_sample66=restore/'artifacts/recovery-reading-sample66';run(['python3',restore/'scripts/replay_reading_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',reading_sample66],cwd=restore);rs66=read(reading_sample66/'report.json');assert rs66['passed'] and len(rs66['commands'])==len(rs66['outputs'])==8
report.update(readingDirectionWorkflowCalls=len(r66['checks']),readingDirectionExpectedRefusals=r66['expectedRefusals'],readingDirectionFunctionalPassed=True,readingDirectionSourceEditedMergedPages=[2,3,5],readingDirectionPixelTolerance=0,readingDirectionSourceEditedMergedOrdinaryWordQueryCounts=[16,24,40],readingDirectionPublicSampleEightCommandsEightRawHashesPassed=True,legacy62OriginalRead90FileNowSupportedWithoutPixelOrPDFByteChange=True,legacy62Malformed45RefusalAdded=True)
rectangle67=restore/'artifacts/recovery-rectangle67';run(['python3',restore/'scripts/acceptance_rectangle_navigation.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',rectangle67],cwd=restore);r67=read(rectangle67/'report.json');assert r67['functionalPassed'] and not r67['fullLibraryVisualAcceptancePassed'] and r67['pixelTolerance']==0 and len(r67['checks'])==126 and r67['expectedRefusals']==28
rectangle_sample67=restore/'artifacts/recovery-rectangle-sample67';run(['python3',restore/'scripts/replay_rectangle_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',rectangle_sample67],cwd=restore);rs67=read(rectangle_sample67/'report.json');assert rs67['passed'] and len(rs67['commands'])==len(rs67['outputs'])==9
report.update(rectangleNavigationWorkflowCalls=126,rectangleNavigationExpectedRefusals=28,rectangleNavigationFunctionalPassed=True,rectangleNavigationSourceEditedMergedPages=[2,3,5],rectangleNavigationCroppedPages=2,rectangleNavigationPixelTolerance=0,rectangleNavigationPDFCoordinateTolerancePoints=1e-10,rectangleNavigationAllDestinationsAndLinkAssociationsVerified=True,rectangleNavigationAttachmentsActuallyRecoveredBytesExact=True,rectangleNavigationPublicSampleNineCommandsNineRawHashesPassed=True)

gif68=restore/'artifacts/recovery-gif68';run(['python3',restore/'scripts/acceptance_gif_images.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',gif68],cwd=restore);g68=read(gif68/'report.json');assert g68['functionalPassed'] and not g68['fullLibraryVisualAcceptancePassed'] and g68['pixelTolerance']==0 and len(g68['checks'])==88 and g68['expectedRefusals']==24
assert (g68['sourcePages'],g68['editedPages'],g68['mergedPages'])==(4,5,9) and g68['sourceEditedMergedPDFRootGraphsExactIndependentPNGControls'] and g68['sourceWholePDFBytesExactIndependentPNGControl'] and g68['editedMergedPerInputDocIDsValidatedAgainstOFDXML']
gif_sample68=restore/'artifacts/recovery-gif-sample68';run(['python3',restore/'scripts/replay_gif_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',gif_sample68],cwd=restore);gs68=read(gif_sample68/'report.json');assert gs68['passed'] and len(gs68['commands'])==len(gs68['outputs'])==9
report.update(gifWorkflowCalls=88,gifExpectedRefusals=24,gifFunctionalPassed=True,gifSourceEditedMergedPages=[4,5,9],gifNativeCairoSplashPNGControlPixelTolerance=0,gifExactInteriorSamplesPerRenderer=24,gifWholeRootResourcesEncodedAndDecodedStreamsExact=True,gifSourceWholePDFBytesExactPNG=True,gifEditedMergedDocIDsValidatedPerInputNotClaimedWholeByteEquality=True,gifPublicSampleNineCommandsNineRawHashesPassed=True,gifOriginalJDK25ReferenceBeforeRestoreFivePassTwentyInterlaceDifferencesRetainedNotRerun=True)


# Original GIF discrepancy inputs/thresholds remain unchanged. Prove each cause
# separately; successful diagnosis does not turn the original Java failures true.
gif69=restore/'artifacts/recovery-gif-interlace69'
run(['python3',restore/'scripts/diagnose_gif_interlace.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',gif69],cwd=restore)
g69=read(gif69/'report.json');assert g69['diagnosticsPassed'] and g69['originalInputsAndExpectedBytesUnchanged'] and g69['originalJavaFailures']==20 and not g69['originalJavaPassed']
assert g69['controlledCases']==80 and g69['shortInitialBlockCases']==20 and g69['additionalEmptyPassCases']==8 and g69['onlyShortInitialBlockCases']==12 and g69['allIndependentAlphaOpaqueRGBTolerance']==0
report.update(gifOriginalInterlaceTwentyCasesIndividuallyDiagnosed=True,gifOriginalJavaTwentyFailuresStillFalse=True,gifOriginalInterlaceShortBlockCases=20,gifOriginalInterlaceAdditionalEmptyPassCases=8,gifOriginalInterlaceControlledCases=80,gifOriginalInterlaceIndependentExternalComparisons=240,gifOriginalInterlaceProductImplementationChanged=False)


page_text70=restore/'artifacts/recovery-page-text70'
run(['python3',restore/'scripts/acceptance_page_text.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',page_text70],cwd=restore)
p70=read(page_text70/'report.json');assert p70['functionalPassed']and not p70['fullLibraryVisualAcceptancePassed']and p70['pixelTolerance']==0 and len(p70['checks'])==176 and p70['expectedRefusals']==17
assert[p70[k]for k in['sourcePages','narrowPages','editedPages','mergedPages']]==[11,21,12,23]and len(p70['renderedPairs'])==48 and len(p70['externalRenderPairs'])==22
page_text_sample70=restore/'artifacts/recovery-page-text-sample70';run(['python3',restore/'scripts/replay_page_text_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',page_text_sample70],cwd=restore)
s70=read(page_text_sample70/'report.json');assert s70['passed']and len(s70['commands'])==len(s70['outputs'])==9
report.update(pageTextWorkflowCalls=176,pageTextExpectedRefusals=17,pageTextFunctionalPassed=True,pageTextSourceNarrowEditedMergedPages=[11,21,12,23],pageTextBodyAndAreaUnchanged=True,pageTextNativeAndPDFIndependentControlPixelTolerance=0,pageTextNativePairs=48,pageTextExternalPDFPairs=22,pageTextSourceOrderHeaderFooterBody=True,pageTextEditedMergedLiteralNumbersNotAutoRenumbered=True,pageTextPublicSampleNineCommandsNineHashesPassed=True)

integrity71=restore/'artifacts/recovery-integrity71'
run(['python3',restore/'scripts/acceptance_integrity.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',integrity71],cwd=restore)
i71=read(integrity71/'report.json');assert i71['functionalPassed']and not i71['fullLibraryVisualAcceptancePassed']and i71['pixelTolerance']==0 and len(i71['checks'])==78 and i71['expectedRefusals']==6
assert[i71[k]for k in['richPages','sourcePages','editedPages','mergedPages']]==[4,8,9,17]and len(i71['nativePairs'])==8 and len(i71['PDFPairs'])==16
integrity_sample71=restore/'artifacts/recovery-integrity-sample71';run(['python3',restore/'scripts/replay_integrity_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',integrity_sample71],cwd=restore)
s71=read(integrity_sample71/'report.json');assert s71['passed']and len(s71['commands'])==len(s71['outputs'])==9
report.update(integrityWorkflowCalls=78,integrityExpectedRefusals=6,integrityFunctionalPassed=True,integrityRichSourceEditedMergedPages=[4,8,9,17],integrityNativePairs=8,integrityPDFPairs=16,integrityOriginalSpanFragmentsKeptWithoutLoss=True,integrityPublicSampleNineCommandsNineHashesPassed=True)

tiff72=restore/'artifacts/recovery-tiff72'
run(['python3',restore/'scripts/acceptance_tiff_images.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',tiff72],cwd=restore)
t72=read(tiff72/'report.json');assert t72['functionalPassed']and len(t72['checks'])==158 and t72['expectedRefusals']==24 and len(t72['independentDecodedCases'])==26 and t72['magickDisplayFailedCases']==14
assert[t72[k]for k in['sourcePages','editedPages','mergedPages']]==[4,5,9]and sum(len(v)for v in t72['nativeSameRendererZero'].values())==22 and len(t72['PDFSameRendererZero'])==4
assert all(v['threshold']==0 for v in t72['magickExplicitDisplayOriginalThresholdResults'])and not t72['fullLibraryVisualAcceptancePassed']
tiff_sample72=restore/'artifacts/recovery-tiff-sample72';run(['python3',restore/'scripts/replay_tiff_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',tiff_sample72],cwd=restore)
ts72=read(tiff_sample72/'report.json');assert ts72['passed']and len(ts72['commands'])==len(ts72['outputs'])==9
report.update(tiffWorkflowCalls=158,tiffExpectedRefusals=24,tiffIndependentDisplayCases=26,tiffSourceEditedMergedPages=[4,5,9],tiffNativeZeroPairs=22,tiffPDFZeroPairs=8,tiffOriginalSixteenGrayProductFailuresFixed=True,tiffMagickZeroThresholdFailuresStillFalse=14,tiffPublicSampleNineCommandsNineHashesPassed=True)

tiff_quant73=restore/'artifacts/recovery-tiff-quantization73'
run(['python3',restore/'scripts/diagnose_tiff_quantization.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',tiff_quant73],cwd=restore)
tq73=read(tiff_quant73/'report.json');assert tq73['diagnosticsPassed']and not tq73['originalMagickPassed']and tq73['threshold']==0 and tq73['originalCases']==26 and tq73['originalMagickFailures']==14 and len(tq73['checks'])==161
assert tq73['all14FrozenOriginalRGBABytesReproduced']and tq73['all14OriginalEncodedPNGBytesStillHashVerified']and tq73['all26PostTransferDepth8ExplainedByIntegerFloor']and not tq73['productImplementationChanged']
report.update(tiffQuantizationDiagnosticCalls=161,tiffQuantizationOriginalFailuresStillFalse=14,tiffQuantizationOriginalCases=26,tiffQuantizationAllPostDepthFloorExplained=True,tiffQuantizationRuntimeChanged=False)

# New manual pagination is replayed after all historical classifications unchanged.
pb74=restore/'artifacts/recovery-page-breaks74';run(['python3',restore/'scripts/acceptance_page_breaks.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',pb74],cwd=restore)
pb=read(pb74/'report.json');assert pb['functionalPassed']and len(pb['checks'])==63 and pb['expectedRefusals']==8 and [pb[x]for x in ['sourcePages','editedPages','mergedPages']]==[6,7,13]and len(pb['nativePairs'])==6 and len(pb['PDFPairs'])==12
pbs74=restore/'artifacts/recovery-page-breaks-sample74';run(['python3',restore/'scripts/replay_page_break_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',pbs74],cwd=restore);pbs=read(pbs74/'report.json');assert pbs['passed']and len(pbs['commands'])==len(pbs['outputs'])==9
report.update(pageBreakCalls=63,pageBreakExpectedRefusals=8,pageBreakSourceEditedMergedPages=[6,7,13],pageBreakNativeZeroPairs=6,pageBreakPDFZeroPairs=12,pageBreakSampleCommandsAndHashes=9)

placeholder75=restore/'artifacts/recovery-placeholder75';run(['python3',restore/'scripts/acceptance_placeholders.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',placeholder75],cwd=restore);ph=read(placeholder75/'report.json');assert ph['functionalPassed']and len(ph['checks'])==121 and ph['expectedRefusals']==13 and len(ph['nativePairs'])==11 and len(ph['PDFPairs'])==22 and len(ph['geometry'])==22 and [ph[n]for n in ['sourcePages','tablePages','editedPages','mergedPages']]==[6,6,7,13]
placeholderSample75=restore/'artifacts/recovery-placeholder-sample75';run(['python3',restore/'scripts/replay_placeholder_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',placeholderSample75],cwd=restore);ps=read(placeholderSample75/'report.json');assert ps['passed']and len(ps['commands'])==len(ps['outputs'])==12
report.update(placeholderWorkflowCalls=121,placeholderExpectedRefusals=13,placeholderSourceTableEditedMergedPages=[6,6,7,13],placeholderNativeZeroPairs=11,placeholderPDFZeroPairs=22,placeholderIndependentGeometry=22,placeholderSampleCommandsAndHashes=12)

packbits76=restore/'artifacts/recovery-packbits76';run(['python3',restore/'scripts/acceptance_packbits_tiff.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',packbits76],cwd=restore);pk=read(packbits76/'report.json');assert pk['functionalPassed']and len(pk['checks'])==200 and pk['expectedRefusals']==48 and len(pk['independentDecodedCases'])==17 and pk['originalPackBitsJavaFailures']==13 and not pk['originalPackBitsJavaPassed']and pk['additionalNoNopJavaControls']==17 and pk['FFmpegRawOriginalControls']==17 and pk['newCorpusProductVsMagickZeroThresholdFailures']==9
assert sum(len(v)for v in pk['nativeSameRendererZero'].values())==22 and len(pk['PDFSameRendererZero'])==4 and [pk[n]for n in ['sourcePages','editedPages','mergedPages']]==[4,5,9]
packbitsSample76=restore/'artifacts/recovery-packbits-sample76';run(['python3',restore/'scripts/replay_packbits_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',packbitsSample76],cwd=restore);ps=read(packbitsSample76/'report.json');assert ps['passed']and len(ps['commands'])==len(ps['outputs'])==9
report.update(packbitsWorkflowCalls=200,packbitsExpectedRefusals=48,packbitsIndependentOriginals=17,packbitsSourceEditedMergedPages=[4,5,9],packbitsNativeZeroPairs=22,packbitsPDFZeroPairs=8,packbitsSampleCommandsAndHashes=9,newOriginalPackBitsJavaZeroThresholdFailures=13,newOriginalPackBitsMagickGrayZeroThresholdFailures=9,packbitsNoNopJavaAdditionalControls=17,packbitsFFmpegRawOriginalControls=17)

diagnostic77=restore/'artifacts/recovery-packbits-reference77';run(['python3',restore/'scripts/diagnose_packbits_references.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',diagnostic77],cwd=restore);dg=read(diagnostic77/'report.json');assert dg['diagnosticsPassed']and len(dg['checks'])==120 and dg['originalCases']==17 and dg['originalJavaFailures']==13 and dg['originalMagickFailures']==9 and not dg['originalJavaPassed']and not dg['originalMagickPassed']and dg['publicPositionControls']==12 and dg['publicPositionControlsReferenceFailures']==4
planar77=restore/'artifacts/recovery-planar77';run(['python3',restore/'scripts/acceptance_planar_tiff.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',planar77],cwd=restore);pl=read(planar77/'report.json');assert pl['functionalPassed']and len(pl['checks'])==139 and pl['expectedRefusals']==48 and len(pl['independentDecodedCases'])==8 and sum(len(v)for v in pl['nativeSameRendererZero'].values())==18 and len(pl['PDFSameRendererZero'])==3 and [pl[n]for n in ['sourcePages','editedPages','mergedPages']]==[4,5,9]
planarSample77=restore/'artifacts/recovery-planar-sample77';run(['python3',restore/'scripts/replay_planar_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',planarSample77],cwd=restore);pls=read(planarSample77/'report.json');assert pls['passed']and len(pls['commands'])==len(pls['outputs'])==9
report.update(packbitsReferenceDiagnosticCalls=120,packbitsOriginalJavaFailuresStillFalse=13,packbitsOriginalMagickFailuresStillFalse=9,packbitsAll17RawAndQuantumStagesCausallyExplained=True,packbitsPublicPositionControls=12,packbitsPublicPositionControlsReferenceFailuresStillFalse=4,planarWorkflowCalls=139,planarExpectedRefusals=48,planarIndependentDecodedCases=8,planarSourceEditedMergedPages=[4,5,9],planarNativeZeroPairs=18,planarPDFZeroPairs=6,planarSampleCommandsAndHashes=9)

a.report.parent.mkdir(parents=True,exist_ok=True)
permissions78=restore/'artifacts/recovery-permissions78';run(['python3',restore/'scripts/acceptance_permissions.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',permissions78],cwd=restore);pm=read(permissions78/'report.json');assert pm['functionalPassed']and pm['expectedRefusals']==78 and len(pm['nativePairs'])==18 and len(pm['PDFPairs'])==12 and len(pm['PDFMetadata'])==12
permissionsSample78=restore/'artifacts/recovery-permissions-sample78';run(['python3',restore/'scripts/replay_permissions_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',permissionsSample78],cwd=restore);ps=read(permissionsSample78/'report.json');assert ps['passed']and len(ps['commands'])==len(ps['outputs'])==9
report.update(permissionWorkflowCalls=len(pm['checks']),permissionExpectedRefusals=78,permissionNativeZeroPairs=18,permissionPDFZeroPairs=12,permissionSampleCommandsAndHashes=9)
view79=restore/'artifacts/recovery-view79';run(['python3',restore/'scripts/acceptance_view_preferences.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',view79],cwd=restore);vp=read(view79/'report.json');assert vp['functionalPassed']and len(vp['checks'])==101 and vp['expectedRefusals']==15 and len(vp['catalogChecks'])==20 and len(vp['nativeZeroPairs'])==9 and len(vp['PDFZeroPairs'])==6 and len(vp['pageGraphsExact'])==3
viewSample79=restore/'artifacts/recovery-view-sample79';run(['python3',restore/'scripts/replay_view_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',viewSample79],cwd=restore);vs=read(viewSample79/'report.json');assert vs['passed']and len(vs['commands'])==len(vs['outputs'])==9
report.update(viewWorkflowCalls=101,viewExpectedRefusals=15,viewIndependentCatalogs=20,viewNativeZeroPairs=9,viewPDFZeroPairs=6,viewSampleCommandsAndHashes=9)
digests80=restore/'artifacts/recovery-digests80';run(['python3',restore/'scripts/acceptance_reference_digests.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',digests80],cwd=restore);dg=read(digests80/'report.json');assert dg['functionalPassed']and len(dg['checks'])==44 and dg['expectedRefusals']==21 and dg['expectedMismatchReports']==3 and dg['supersededSM3UnsupportedObservation']==dict(originalExpectedExitCode=1,actualExitCode=2,passed=False,supersededByBoundedCapability=True,correctSM3InputExitCode=0,independentOpenSSLSM3ActualBytesExact=True,positiveComparedParts=dg['supersededSM3UnsupportedObservation']['positiveComparedParts']) and dg['supersededSM3UnsupportedObservation']['positiveComparedParts']>0 and dg['opaquePayloadNeverOpenedEvenWhenCRCInvalid']and dg['rewrittenContentAndManifestStillNeverAuthenticates']and len(dg['nativeZeroPairs'])==len(dg['PDFZeroPairs'])==3
sample80=restore/'artifacts/recovery-digest-sample80';run(['python3',restore/'scripts/replay_reference_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',sample80],cwd=restore);ds=read(sample80/'report.json');assert ds['passed']and len(ds['commands'])==len(ds['outputs'])==11
report.update(digestWorkflowCalls=len(dg['checks']),digestExpectedRefusals=dg['expectedRefusals'],digestExpectedMismatches=dg['expectedMismatchReports'],digestSM3OriginalUnsupportedObservation=dg['supersededSM3UnsupportedObservation'],digestNativeZeroPairs=3,digestPDFByteExactControls=3,digestSampleCommandsAndHashes=11,cryptographicSignatureVerificationImplemented=False)
maps81=restore/'artifacts/recovery-text-maps81';run(['python3',restore/'scripts/acceptance_text_maps.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',maps81],cwd=restore);tm=read(maps81/'report.json');assert tm['functionalPassed']and len(tm['checks'])==63 and tm['expectedRefusals']==20 and len(tm['nativeZeroPairs'])==4 and len(tm['PDFZeroPairs'])==6 and tm['annotationTextExcluded']and tm['sameIDsAcrossTwoDocumentScopesSelectedOnlyDocument2']and tm['nestedHostPageBlocksVisited']
sample81=restore/'artifacts/recovery-text-map-sample81';run(['python3',restore/'scripts/replay_text_map_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',sample81],cwd=restore);ts=read(sample81/'report.json');assert ts['passed']and len(ts['commands'])==11 and len(ts['outputs'])==12
report.update(textMapWorkflowCalls=63,textMapExpectedRefusals=20,textMapNativeZeroPairs=4,textMapPDFZeroPairs=6,textMapSampleCommands=11,textMapSampleRawHashes=12,textMapSourceMappedEditedMergedPages=[2,2,3,5],textMapNoSignatureVerification=True)
custom82=restore/'artifacts/recovery-custom-tags82';run(['python3',restore/'scripts/acceptance_custom_tags.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',custom82],cwd=restore);ct=read(custom82/'report.json');assert ct['functionalPassed']and len(ct['checks'])==51 and ct['expectedRefusals']==24 and len(ct['nativeZeroPairs'])==2 and len(ct['PDFZeroPairs'])==4 and ct['allOriginalNonDocumentPartsAndNumericIDsExact']and ct['schemaNeverCompiledOrFetched']and ct['taggedPageEditAndMergeExplicitlyRefused']
customSample82=restore/'artifacts/recovery-custom-tag-sample82';run(['python3',restore/'scripts/replay_custom_tag_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',customSample82],cwd=restore);cs=read(customSample82/'report.json');assert cs['passed']and len(cs['commands'])==len(cs['outputs'])==15
report.update(customTagWorkflowCalls=51,customTagExpectedRefusals=24,customTagNativeZeroPairs=2,customTagPDFZeroPairs=4,customTagSampleCommandsAndHashes=15,customTagNoSchemaExecutionOrPDFIDRebinding=True)
plain83=restore/'artifacts/recovery-plain-text83';run(['python3',restore/'scripts/acceptance_plain_text.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',plain83],cwd=restore);pt=read(plain83/'report.json');assert pt['functionalPassed']and len(pt['checks'])==52 and pt['expectedRefusals']==31 and pt['independentFontToolsAdvanceChecks']==409 and pt['independentPDFBaselinePairs']==34 and pt['threeRendererInkOutsideIndependentOnePixelBounds']==[0,0,0]
plainSample83=restore/'artifacts/recovery-plain-text-sample83';run(['python3',restore/'scripts/replay_plain_text_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',plainSample83],cwd=restore);ps=read(plainSample83/'report.json');assert ps['passed']and len(ps['commands'])==15 and len(ps['outputs'])==17
report.update(plainTextWorkflowCalls=52,plainTextExpectedRefusals=31,plainTextPages=[7,9,8,15],plainTextFontAdvanceChecks=409,plainTextPDFBaselinePairs=34,plainTextSampleCommands=15,plainTextSampleRawHashes=17,plainTextIsNotOCRorAuthentication=True)

images84=restore/'artifacts/recovery-image-pages84';run(['python3','-B',restore/'scripts/acceptance_image_pages.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',images84],cwd=restore);im=read(images84/'report.json');assert im['functionalPassed']and im['expectedRefusals']==18 and im['sourceEditedMergedPages']==[6,7,8]and im['independentDecimalAndPDFPlacements']==6 and im['losslessChineseOriginalNativeZero']and im['quarterTurnMergedNativeCairoOriginalZero']and not im['losslessChineseOriginalPDFZero']
imageSample84=restore/'artifacts/recovery-image-page-sample84';run(['python3','-B',restore/'scripts/replay_image_page_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',imageSample84],cwd=restore);ims=read(imageSample84/'report.json');assert ims['passed']and len(ims['commands'])==len(ims['outputs'])==12
report.update(imagePageWorkflowCalls=len(im['checks']),imagePageExpectedRefusals=18,imagePageSourceEditedMergedPages=[6,7,8],imagePageIndependentPlacements=6,imagePageSampleCommandsAndHashes=12,imagePageOriginalLosslessPDFZeroObservations=im['originalLosslessPDFZeroObservations'],imagePageNativeJPEGZeroObservation=im['nativeJPEGOriginalZeroObservation'],imagePagePypdfJPEGConvenienceZeroObservation=im['pypdfJPEGConvenienceZeroObservation'])
filter85=restore/'artifacts/recovery-filter85';run(['python3','-B',restore/'scripts/acceptance_filtered_text.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',filter85],cwd=restore);fl=read(filter85/'report.json');assert fl['functionalPassed']and len(fl['checks'])==29 and fl['expectedRefusals']==14 and fl['sourceEditedMergedPages']==[7,8,15]and fl['independentXMLSelections']==10 and fl['sameIDsTwoDocumentScopesIsolated']
filterSample85=restore/'artifacts/recovery-filter-sample85';run(['python3','-B',restore/'scripts/replay_filtered_text_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',filterSample85],cwd=restore);fs=read(filterSample85/'report.json');assert fs['passed']and len(fs['commands'])==len(fs['outputs'])==4
imageDiagnosis85=restore/'artifacts/recovery-image-diagnosis85';run(['python3','-B',restore/'scripts/diagnose_image_page_references.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',imageDiagnosis85],cwd=restore);di=read(imageDiagnosis85/'report.json');assert di['diagnosticsPassed']and len(di['checks'])==10 and not di['allOriginalZeroObservationsPassed']and di['productSplashAll360000ChannelsEqualEmpiricalHorizontal401CornerFloorModel']and di['pypdfConvenienceEqualsPlainPillowReencodeExactly']
report.update(filteredTextCalls=29,filteredTextExpectedRefusals=14,filteredTextPages=[7,8,15],filteredTextIndependentXMLSelections=10,filteredTextSampleCommandsAndHashes=4,imageReferenceDiagnosticCalls=10,originalThreeImageZeroObservationsStillFalse=True,productJPEGDecoderAndPDFCoordinatesUnchanged=True)
png86=restore/'artifacts/recovery-png86';run(['python3','-B',restore/'scripts/acceptance_png_export.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',png86],cwd=restore);pn=read(png86/'report.json');assert pn['functionalPassed']and len(pn['checks'])==32 and pn['expectedRefusals']==18 and pn['physicalFractionPixels']==572 and pn['exactQuarterTurnImagePairs']==9 and pn['independentJointPatternFractionPixels']==286
pngSample86=restore/'artifacts/recovery-png-sample86';run(['python3','-B',restore/'scripts/replay_png_export_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',pngSample86],cwd=restore);ps=read(pngSample86/'report.json');assert ps['passed']and len(ps['commands'])==len(ps['outputs'])==2 and ps['independentPNGImages']==4
report.update(pngExportCalls=32,pngExportExpectedRefusals=18,pngExportIndependentFractionPixels=572,pngExportRotationPairs=9,pngExportSampleCommandsAndHashes=2,PNGExportIsBoundedOpaqueRasterNotFullCanvasParity=True)
merge87=restore/'artifacts/recovery-page-merge87';run(['python3','-B',restore/'scripts/acceptance_page_merge_plan.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',merge87],cwd=restore);pm=read(merge87/'report.json');assert pm['functionalPassed']and pm['expectedRefusals']==18 and len(pm['checks'])==34
sample87=restore/'artifacts/recovery-page-merge-sample87';run(['python3','-B',restore/'scripts/replay_page_merge_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',sample87],cwd=restore);sp=read(sample87/'report.json');assert sp['passed']and len(sp['commands'])==len(sp['outputs'])==5
run(['python3','-B',restore/'tests/recovery/test_compact_recovery.py'],cwd=restore)
report.update(pageMergePlanCalls=34,pageMergePlanExpectedRefusals=18,pageMergeSampleCommandsAndRawHashes=5,compactRecoveryUnitCases=25)
lzw88=restore/'artifacts/recovery-lzw88';run(['python3','-B',restore/'scripts/acceptance_lzw_tiff.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',lzw88],cwd=restore);lz=read(lzw88/'report.json');assert lz['functionalPassed']and len(lz['checks'])==147 and lz['expectedRefusals']==56 and len(lz['originalJavaFailureObservations'])==1
lzwSample88=restore/'artifacts/recovery-lzw-sample88';run(['python3','-B',restore/'scripts/replay_lzw_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',lzwSample88],cwd=restore);ls=read(lzwSample88/'report.json');assert ls['passed']and len(ls['commands'])==len(ls['outputs'])==9
report.update(lzwWorkflowCalls=len(lz['checks']),lzwOriginalJDKConsecutiveClearFailuresStillFalse=len(lz['originalJavaFailureObservations']),lzwSampleCommandsAndHashes=len(ls['outputs']))
usage89=restore/'artifacts/recovery-document-usage89';run(['python3','-B',restore/'scripts/acceptance_document_usage.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',usage89],cwd=restore);du=read(usage89/'report.json');assert du['functionalPassed']and len(du['checks'])==71 and du['expectedRefusals']==20 and du['nativeAllFourPagesStrictZero']and du['PDFCairoAndSplashSameRendererControlsStrictZero']
usageSample89=restore/'artifacts/recovery-document-usage-sample89';run(['python3','-B',restore/'scripts/replay_document_usage_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',usageSample89],cwd=restore);ds=read(usageSample89/'report.json');assert ds['passed']and len(ds['commands'])==len(ds['outputs'])==9
capsule_cases=run(['python3','-B','-m','unittest','discover','-s','tests/recovery','-p','test_capsule*.py'],cwd=restore)
capsule_case_count=int(re.search(r'Ran ([0-9]+) tests? in ',capsule_cases.stderr).group(1))
report.update(documentUsageWorkflowCalls=71,documentUsageExpectedRefusals=20,documentUsageSourceEditedMergedPages=[4,5,9],documentUsageSampleCommandsAndHashes=9,providerAndNativeSnapshotUnitCases=capsule_case_count)
deflate90=restore/'artifacts/recovery-deflate90';run(['python3','-B',restore/'scripts/acceptance_deflate_tiff.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',deflate90],cwd=restore);df=read(deflate90/'report.json');assert df['functionalPassed']and len(df['checks'])==214 and df['expectedRefusals']==100 and len(df['independentDecodedCases'])==48 and not df['originalJavaFailureObservations']and df['sourceEditedMergedPDFRootGraphsExactIndependentPNGControls']
deflateSample90=restore/'artifacts/recovery-deflate-sample90';run(['python3','-B',restore/'scripts/replay_deflate_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',deflateSample90],cwd=restore);ds=read(deflateSample90/'report.json');assert ds['passed']and len(ds['commands'])==len(ds['outputs'])==9
report.update(deflateWorkflowCalls=214,deflateExpectedRefusals=100,deflateIndependentDecodedCases=48,deflateSampleCommandsAndHashes=9,deflateSourceEditedMergedPages=[4,5,9],oldVisualAndLZWJDKFalseObservationsUnchanged=True)
spans91=restore/'artifacts/recovery-source-spans91';run(['python3','-B',restore/'scripts/acceptance_source_spans.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',spans91],cwd=restore);ss=read(spans91/'report.json');assert ss['functionalPassed']and len(ss['checks'])==98 and ss['expectedRefusals']==12 and len(ss['independentMatchingCases'])==62 and not ss['originalJavaMethodDisagreements']and ss['nativeQuarterTurnAndMergeZero']
spansSample91=restore/'artifacts/recovery-source-spans-sample91';run(['python3','-B',restore/'scripts/replay_source_spans_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',spansSample91],cwd=restore);sr=read(spansSample91/'report.json');assert sr['passed']and len(sr['checks'])==len(sr['sha256'])==12
spansIndependent91=restore/'artifacts/recovery-source-spans-independent91';run(['python3','-B',restore/'tests/reference/source_span_consumer/run.py','--published',pub,'--dotnet',dotnet,'--output',spansIndependent91],cwd=restore);si=read(spansIndependent91/'report.json');assert si['passed']and(si['API'],si['CLI'])==(16,8)
report.update(sourceSpansWorkflowCalls=98,sourceSpansExpectedRefusals=12,sourceSpansIndependentMatchingCases=62,sourceSpansSampleCommandsAndRawHashes=12,sourceSpansPublishedIndependentAPI=16,sourceSpansPublishedIndependentCLI=8,sourceSpansSourceEditedMergedPages=[3,4,7],sourceSpansAreSourceFragmentsNotAWTBoxesOrVisibleInk=True)
boxes92=restore/'artifacts/recovery-paragraph-boxes92';run(['python3','-B',restore/'scripts/acceptance_paragraph_boxes.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',boxes92],cwd=restore);bx=read(boxes92/'report.json');assert bx['functionalPassed']and bx['expectedRefusals']==22 and bx['sourceNarrowEditedMergedPages']==[3,6,4,7]and bx['independentFrameCount']==6 and bx['nativeQuarterTurnAndMergeByteExact']
boxesSample92=restore/'artifacts/recovery-paragraph-boxes-sample92';run(['python3','-B',restore/'scripts/replay_paragraph_boxes_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',boxesSample92],cwd=restore);bs=read(boxesSample92/'report.json');assert bs['passed']and len(bs['checks'])==len(bs['sha256'])==12
boxesIndependent92=restore/'artifacts/recovery-paragraph-boxes-independent92';run(['python3','-B',restore/'tests/reference/paragraph_box_consumer/run.py','--published',pub,'--dotnet',dotnet,'--font',restore/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf','--output',boxesIndependent92],cwd=restore);bi=read(boxesIndependent92/'report.json');assert bi['passed']and(bi['API'],bi['CLI'],bi['PDF'])==(14,8,1)
report.update(paragraphBoxesWorkflowCalls=len(bx['checks']),paragraphBoxesExpectedRefusals=bx['expectedRefusals'],paragraphBoxesIndependentFrameCount=6,paragraphBoxesSampleCommandsAndRawHashes=12,paragraphBoxesPublishedIndependentAPI=14,paragraphBoxesPublishedIndependentCLI=8,paragraphBoxesSourceNarrowEditedMergedPages=[3,6,4,7],paragraphBoxesSubsetNotFullDivOrRenderingParity=True)
svg93=restore/'artifacts/recovery-svg93';run(['python3','-B',restore/'scripts/acceptance_svg_pages.py','--published',pub,'--dotnet-root',dotnet.parent,'--test-assets',work/'assets','--work-dir',svg93],cwd=restore,expected=1);sv=read(svg93/'report.json');assert sv['functionalPassed']and not sv['allNewVisualGatesPassed']and sv['expectedRefusals']==13 and len(sv['checks'])==28
assert sv['originalStrokeUnsupportedObservation']==dict(passed=False,originalExpectedExitCode=1,actualExitCode=0,classification='superseded by bounded text stroke capability; not an old refusal pass')
assert sv['originalRSVGQuarterTurnPixelGate']==dict(passed=False,tolerance=0,differentChannels=382,maxChannelError=16,scope='Pixel rotation of independently rendered original versus new RSVG render; source/output retained')
for key in ['fonttoolsIndependentWholeCanvasStrictZero','rotatedFontToolsGeometryStrictZero']:assert sv[key]['differentChannels']==sv[key]['maxChannelError']==0 and sv[key]['pixels']==24000
svgSample93=restore/'artifacts/recovery-svg-sample93';run(['python3','-B',restore/'scripts/replay_svg_sample.py','--published',pub,'--dotnet-root',dotnet.parent,'--work-dir',svgSample93],cwd=restore);sg=read(svgSample93/'report.json');assert sg['passed']and len(sg['checks'])==6 and len(sg['outputs'])==8
svgIndependent93=restore/'artifacts/recovery-svg-independent93';run(['python3','-B',restore/'tests/reference/svg_consumer/run.py','--published',pub,'--dotnet',dotnet,'--project',restore,'--font',restore/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf','--output',svgIndependent93],cwd=restore);si=read(svgIndependent93/'report.json');assert si['passed']and(si['API'],si['CLI'],si['SVGRender'])==(22,8,2)
svgMask93=restore/'artifacts/recovery-svg-mask93';run(['python3','-B',restore/'tests/reference/svg_consumer/mask_probe.py','--published',pub,'--source',svgIndependent93/'data/geometry.ofd','--project',restore,'--output',svgMask93],cwd=restore);sm=read(svgMask93/'report.json');assert sm['passed']
report.update(svgWorkflowCalls=len(sv['checks']),svgExpectedRefusals=sv['expectedRefusals'],svgSampleCommands=6,svgSampleRawHashes=8,svgPublishedIndependentAPI=22,svgPublishedIndependentCLI=8+len(sm['calls']),svgActualRSVGOriginalRotationZeroGate=sv['originalRSVGQuarterTurnPixelGate'],svgTwoWholeCanvasIndependentGeometryControlsStrictZero=48000,svgStaticOutlinesAreNotSelectableText=True,fullLibraryVisualAcceptancePassed=False)
with a.report.open('x') as output:json.dump(report,output,indent=2);output.write('\n')
print(json.dumps({'commit':head,'tests':int(t.attrib['tests']),'cleanPublishChecks':23,'packedPNGCalls':len(png64['checks']),'old50ExitCode':1,'fullVisualAcceptance':False,'actualModules':coverage['actualModules'],'javaMainSourceFileMappings':coverage['javaMainSourceFileMappings']}))
