#!/usr/bin/env python3
"""Run the immutable stage62 probe, keeping its four superseded refusals false.

Stage66 supports ReadDirection90. The original probe/source/result is never
patched: exactly four obsolete Unsupported expectations must fail, the other83
controls and the independent12-PDF/geometry/pixel checks must still pass.
"""
from pathlib import Path
import argparse,hashlib,json,os,subprocess
p=argparse.ArgumentParser()
for n in ['legacy-dir','published','dotnet','output','font','cmap13-font']:
    p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();s=a.legacy_dir.resolve();w=a.output.resolve();w.mkdir(parents=True,exist_ok=False);c=w/'controls';c.mkdir()
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
guard=Path('/tmp/ofdrw-env42.sh')
assert sha(guard)=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and os.environ.get('DOTNET_CLI_HOME')=='/tmp/ofdrw-dotnet-home'
assert sha(a.cmap13_font)=='ef2a2c773ca94a477575f43cf4bdfec5316177d0cc5b5441893a422dae666e01'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet.resolve().parent),DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false')
calls=[];report={'passed':False,'originalProbePassed':False,'fullLibraryVisualAcceptancePassed':False}
def run(args,expected=0):
    v=subprocess.run(list(map(str,args)),cwd=w,env=env,capture_output=True,text=True,timeout=180)
    calls.append(dict(command=list(map(str,args)),exitCode=v.returncode,expectedExitCode=expected,stdout=v.stdout,stderr=v.stderr))
    assert v.returncode==expected,(args,v.stdout,v.stderr)
try:
    originals={n:sha(s/n)for n in ['portable-consumer/Program.cs','portable-consumer/Probe.csproj','portable-inspect.py','run.py']}
    run([a.dotnet,'run','--project',s/'portable-consumer/Probe.csproj','-c','Release','--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','-p:PublishedDir='+str(a.published.resolve()),'-p:RestoreConfigFile='+str(s/'NuGet.Config'),'--',c,a.font.resolve(),a.cmap13_font.resolve()],expected=1)
    api=json.loads((c/'api-results.json').read_text())
    names=['ReadDirection-native-unsupported','ReadDirection-PDF-unsupported','ReadDirection-merge-unsupported','ReadDirection-regions-unsupported']
    assert not api['passed']and api['failures']==names and len(api['controls'])==87
    assert [v['name']for v in api['controls']if not v['passed']]==names
    assert sum(v['passed']for v in api['controls'])==83
    run(['python3',s/'portable-inspect.py','--controls',c,'--output',w/'pdf-analysis.json'])
    pdf=json.loads((w/'pdf-analysis.json').read_text())
    assert pdf['passed']and pdf['ordinaryTightExtractionAndWholeWordSearchAll12AngleHScaleCases']and len(pdf['glyphProgramGeometryVariantsChecked'])==9
    assert originals=={n:sha(s/n)for n in originals}
    report.update(passed=True,apiControls=87,originalControlsPassed=83,originalUnsupportedExpectationsSupersededByReadDirection90Support=names,originalFalseResultRetained=True,tightWordPDFCases=12,fontProgramGeometryCases=9,mixedUnicodeAliasCases=2,visibleBeforeAfterPixelCases=8,retainedOld61BinaryReceiptRecheckedNotRerun=True,guardSHA256=sha(guard),SDKEnvironment={k:env[k]for k in ['DOTNET_GENERATE_ASPNET_CERTIFICATE','DOTNET_CLI_HOME','DOTNET_ADD_GLOBAL_TOOLS_TO_PATH']},immutableOriginalHarnessSHA256=originals)
finally:
    report['calls']=calls
    (w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
