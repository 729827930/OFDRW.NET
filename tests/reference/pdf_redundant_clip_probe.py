#!/usr/bin/env python3
"""Actual CLI, frozen149 inputs, original zero gates and exact-mask proof negatives."""
import argparse,hashlib,json,os,re,subprocess,sys
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pdf_clip_equivalence import normalized_redundant_masks
from pdf_clip_equivalence_controls import controls
ROOT=Path(__file__).resolve().parents[2]
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def raw_objects(path,reader):
    data=path.read_bytes();xref=int(re.search(rb'startxref\s+(\d+)\s+%%EOF\s*$',data).group(1))
    entries=sorted(((i,o)for i,o in reader.xref[0].items()if i!=0),key=lambda r:r[1])
    return {i:data[start:entries[n+1][1]if n+1<len(entries)else xref]for n,(i,start)in enumerate(entries)}
def run(a):
    out=a.output.resolve();out.mkdir(mode=0o700);calls=[];geometry=[];metrics=[];second_resolution=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    baseline=ROOT/'tests/reference/fixtures/rectangular-clip-149';replay=json.loads((baseline/'replay.json').read_text())
    for angle in[0,90,180,270]:
        if angle==0:ofd=ROOT/'samples/documents/canvas-text/canvas.ofd';old=ROOT/'samples/documents/canvas-text/canvas-149.pdf'
        else:
            b=next(r for r in replay['rows']if r['angle']==angle);ofd=ROOT/b['sourceOFD']['path'];old=baseline/b['oldPDF']['path']
            assert digest(ofd)==b['sourceOFD']['sha256']and digest(old)==b['oldPDF']['sha256']and old.stat().st_size==b['oldPDF']['bytes']
        source_hash=(digest(ofd),digest(old));current=out/f'current-{angle}.pdf'
        p=subprocess.run([a.published.resolve()/'Ofdrw.Cli','convert-pdf',ofd,current],cwd=out,env=env,capture_output=True,timeout=180)
        (out/f'convert-{angle}.stdout').write_bytes(p.stdout);(out/f'convert-{angle}.stderr').write_bytes(p.stderr);calls.append(dict(angle=angle,exitCode=p.returncode));assert p.returncode==0
        with PdfReader(old)as previous,PdfReader(current)as updated:
            old_objects=raw_objects(old,previous);new_objects=raw_objects(current,updated);assert set(old_objects)==set(new_objects)
            contents={p.raw_get('/Contents').idnum for p in previous.pages};assert contents=={p.raw_get('/Contents').idnum for p in updated.pages}
            unchanged=[oid for oid in old_objects if oid not in contents];assert all(old_objects[i]==new_objects[i]for i in unchanged),'Existing mask/other object bytes changed'
            assert len(previous.pages)==len(updated.pages)==2
            for page,(x,y)in enumerate(zip(previous.pages,updated.pages),1):
                before,old_proofs=normalized_redundant_masks(x,previous);after,new_proofs=normalized_redundant_masks(y,updated)
                assert before==after,'Changed drawing beyond independently proved redundant mask uses'
                assert x.extract_text()==y.extract_text()
                geometry.append(dict(angle=angle,page=page,oldProofs=old_proofs,currentProofs=new_proofs,normalizedPageContentExact=True,otherRawObjectBytesExact=len(unchanged)))
        if not a.smoke:
            for version,pdf in [('original149',old),('current150',current)]:
                for backend in['pdftocairo','pdftoppm']:
                    images=[]
                    for page in[1,2]:
                        target=out/f'{version}-{angle}-{backend}-{page}';r=subprocess.run([backend,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',pdf,target],capture_output=True,timeout=120)
                        (out/(target.name+'.stderr')).write_bytes(r.stderr);assert r.returncode==0
                        with Image.open(str(target)+'.png')as im:assert im.size==(400,360);images.append(im.convert('RGB').tobytes())
                    ds=[abs(x-y)for x,y in zip(*images)];row=dict(version=version,angle=angle,backend=backend,channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds));metrics.append(row)
                    if version=='current150'or backend=='pdftoppm'or angle in[0,180]:assert row['zeroTolerancePassed'],row
                    else:assert row['channels']==1728 and row['max']==3 and not row['zeroTolerancePassed']
        if not a.smoke and angle in[90,270]:
            for backend in['pdftocairo','pdftoppm']:
                pixels=[]
                for page in[1,2]:
                    target=out/f'second-{angle}-{backend}-{page}';r=subprocess.run([backend,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','401','-scale-to-y','359',current,target],capture_output=True,timeout=120)
                    (out/(target.name+'.stderr')).write_bytes(r.stderr);assert r.returncode==0
                    with Image.open(str(target)+'.png')as im:assert im.size==(401,359);pixels.append(im.convert('RGB').tobytes())
                ds=[abs(x-y)for x,y in zip(*pixels)];row=dict(angle=angle,backend=backend,size=[401,359],channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds));second_resolution.append(row);assert row['zeroTolerancePassed'],row
        assert source_hash==(digest(ofd),digest(old))
    negatives=controls();assert len(negatives)==9 and all(r['passed']for r in negatives)
    raw=None
    if not a.smoke:
        p=subprocess.run([sys.executable,'-B',Path(__file__).with_name('pdf_redundant_clip_raw_control.py'),'--output',out/'independent-raw'],capture_output=True,timeout=180)
        (out/'raw-control.stdout').write_bytes(p.stdout);(out/'raw-control.stderr').write_bytes(p.stderr);assert p.returncode==0
        raw=json.loads((out/'independent-raw/report.json').read_text())
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=a.smoke,actualCLIReceipts=calls,allFrozenInputsUnchanged=True,actualOtherObjectsIncludingAllMasksRawBytesUnchanged=True,actualOnlyGeometricallyProvedMaskUseDifference=geometry,originalAndCurrentZeroGates=metrics,additionalResolutionZeroGates=second_resolution,independentReferenceProofControls=negatives,actualIndependentFontlessRawPDFControl=raw,renderAndRawReferenceEvidenceInheritedWhenSmoke=a.smoke,allCurrentMeasuredPDFRepresentationPairsZero=True if not a.smoke else'InheritedFromMain',sourceThresholdsUnchanged=True,fullVisualAcceptancePassed=False,otherHistoricalFailureRecordsRetained=True,uniqueCairoInternalCauseProven=False,signature='NOT_VERIFIED',SDKCalls=0,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,smoke=a.smoke,CLIReceipts=len(calls),geometryPairs=len(geometry),metrics=metrics,helperControls=len(negatives),fullVisualAcceptancePassed=False)))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);run(p.parse_args())
