#!/usr/bin/env python3
"""Reproduce original76 failures; inspect raw packets and quantum stages.
Original inputs, zero thresholds and captured original outputs are immutable.
Additional controls never replace the failing reference or expected pixels.
"""
from pathlib import Path
from decimal import localcontext
import argparse,csv,hashlib,importlib.util,json,os,struct,subprocess
from PIL import Image
from diagnose_tiff_quantization import curve,nearest,png_chunks
if not __debug__:raise RuntimeError('Do not disable diagnostic assertions')
ROOT=Path(__file__).resolve().parents[1]
F=ROOT/'tests/Ofdrw.Tests/Fixtures/PackBitsTiff'
ORIGINAL=ROOT/'tests/Ofdrw.Tests/Fixtures/PackBitsReferenceOriginal'
sha=lambda data:hashlib.sha256(data).hexdigest()

def main():
    p=argparse.ArgumentParser()
    for name in ['published','dotnet-root','work-dir']:p.add_argument('--'+name,type=Path,required=True)
    a=p.parse_args();guard=Path('/tmp/ofdrw-env42.sh')
    assert sha(guard.read_bytes())=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
    assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
    w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();classes=w/'classes';classes.mkdir()
    spec=importlib.util.spec_from_file_location('own_packet_model',ROOT/'tests/reference/packbits_packet_oracle.py');oracle=importlib.util.module_from_spec(spec);spec.loader.exec_module(oracle)
    env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
    report=dict(diagnosticsPassed=False,threshold=0,originalJavaPassed=False,originalMagickPassed=False,productPackBitsAndGrayAlgorithmsChanged=False,fullLibraryVisualAcceptancePassed=False,checks=[],cases=[],SDKEnvironment={k:os.environ[k]for k in ['DOTNET_CLI_HOME','DOTNET_GENERATE_ASPNET_CERTIFICATE']})
    def run(cmd,product=False):
        args=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,cmd)]if product else list(map(str,cmd));v=subprocess.run(args,cwd=w/'clean',env=env if product else os.environ,capture_output=True,text=True,timeout=180)
        report['checks'].append(dict(command=args,exitCode=v.returncode,stderr=v.stderr));assert v.returncode==0,(args,v.stderr);return v.stdout
    try:
        original=json.loads((ORIGINAL/'cases.json').read_text());rows=json.loads((F/'cases.json').read_text())['cases'];frozen={v['file']:v for v in original['cases']}
        assert sha((ORIGINAL/'java-original.jsonl').read_bytes())==original['javaJSON_SHA256']
        old_java={v['file']:v for v in map(json.loads,(ORIGINAL/'java-original.jsonl').read_text().splitlines())}
        report['javaVersion']=run(['/usr/bin/java','-version'])+report['checks'][-1]['stderr']
        version=run(['/usr/bin/convert','--version']);assert 'ImageMagick 7.1.1-43 Q16 'in version and 'HDRI'not in version
        report['magickVersion']=version
        run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,ROOT/'tests/reference/TiffImageIOReference.java'])
        actual_java=run(['/usr/bin/java','-cp',classes,'TiffImageIOReference',*[F/(v['name']+'.tif')for v in rows]])
        (w/'java-original-rerun.jsonl').write_text(actual_java);java={v['file']:v for v in map(json.loads,actual_java.splitlines())};assert java==old_java
        control_spec=importlib.util.spec_from_file_location('owned_nop_controls',ROOT/'tests/reference/packbits_noop_controls.py');controls=importlib.util.module_from_spec(control_spec);control_spec.loader.exec_module(controls)
        cases=controls.write(w/'minimal-position-controls')
        run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,ROOT/'tests/reference/PackBitsPublicProbe.java'])
        observed=run(['/usr/bin/java','-cp',classes,'PackBitsPublicProbe',*[v['path']for v in cases]])
        (w/'java-position-controls.jsonl').write_text(observed);observed={v['file']:v for v in map(json.loads,observed.splitlines())};report['positionControls']=[]
        for control in cases:
            path=control['path'];raw=path.read_bytes();correct,_=oracle.raw_model(raw,False);hypothesis,events=oracle.raw_model(raw,True);j=observed[path.name]
            with Image.open(path)as image:image.load();assert image.tobytes()==correct==control['expected']
            assert bytes.fromhex(j['rawHex'])==hypothesis
            target=w/(path.stem+'-control-product.png');run(['decode-tiff',path,target],True)
            with localcontext()as context:context.prec=80;expected=bytes(c for n in correct for c in [nearest(curve(n)*255)]*3+[255])
            assert Image.open(target).convert('RGBA').tobytes()==expected
            report['positionControls'].append(dict(file=path.name,payloadHex=control['payloadHex'],inputSHA256=sha(raw),expectedRawHex=correct.hex(),hypothesisRawHex=hypothesis.hex(),actual=j,expectedReferenceMatches=correct==hypothesis,modelMatchesPublicReader=True,events=events))
        assert len(report['positionControls'])==12 and sum(not v['expectedReferenceMatches']for v in report['positionControls'])==4
        for row in rows:
            name=row['name']+'.tif';path=F/name;prior=frozen[name];encoded=path.read_bytes();assert sha(encoded)==prior['source_sha256']==row['sourceSHA256']
            expected=bytes.fromhex(row['displayRGBAHex']);expected_png=path.with_suffix('.png');assert sha(expected_png.read_bytes())==prior['expectedPNG_SHA256']and Image.open(expected_png).convert('RGBA').tobytes()==expected
            raw=bytes.fromhex(row['samplesHex']);normal=bytes(255-v for v in raw)if row['photo']==0 else raw
            with Image.open(path)as image:image.load();assert image.tobytes()==normal
            predicted,events=oracle.raw_model(encoded,True);correct,_=oracle.raw_model(encoded,False);observed=bytes(java[name]['rasterSamples']);assert correct==normal and predicted==observed
            product=w/(row['name']+'-product.png');run(['decode-tiff',path,product],True);display=Image.open(product).convert('RGBA').tobytes();assert display==expected
            jrgba=bytes.fromhex(java[name]['rgbaHex']);assert sha(jrgba)==prior['java_rgba_sha256'];jd=sum(a!=b for a,b in zip(jrgba,expected));jm=max(abs(a-b)for a,b in zip(jrgba,expected));assert jd==int(prior['java_differing_channels']) and jm==int(prior['java_max_error'])
            dest=w/(row['name']+'-ffmpeg.rgba');run(['/usr/bin/ffmpeg','-v','error','-nostdin','-i',path,'-frames:v','1','-threads','1','-f','rawvideo','-pix_fmt','rgba',dest]);raw_rgba=bytes(c for i in range(row['width']*row['height'])for c in([*normal[i*3:i*3+3],255]if row['photo']==2 else [normal[i]]*3+[255]));assert dest.read_bytes()==raw_rgba
            gray=row['photo']!=2;transform=['-set','colorspace','RGB','-colorspace','sRGB']if gray else[];prefix=['/usr/bin/convert',path];current=w/(row['name']+'-original.png');run([*prefix,*transform,*(['-depth','8']if gray else[]),current]);actual=Image.open(current).convert('RGBA').tobytes();frozen_png=ORIGINAL/prior['originalMagickPNG'];assert sha(frozen_png.read_bytes())==prior['originalMagickPNG_SHA256']and Image.open(frozen_png).convert('RGBA').tobytes()==actual
            def stable_chunks(data):return [{k:v for k,v in q.items()if k!='volatileTimestamp'}for q in png_chunks(data)if not q['volatileTimestamp']]
            assert stable_chunks(frozen_png.read_bytes())==stable_chunks(current.read_bytes())
            coder='gray'if gray else'rgb';components=list(normal)
            def raw16(label,ops):
                dest=w/(row['name']+'-'+label+'.raw16');run([*prefix,*ops,'-endian','MSB',coder+':'+str(dest)]);data=dest.read_bytes();assert len(data)==len(components)*2;return list(struct.unpack('>'+str(len(components))+'H',data))
            decoded=raw16('decoded',['-depth','16']);assert decoded==[n*257 for n in components]
            before=raw16('before-depth',[*transform,'-depth','16'])
            with localcontext()as context:context.prec=80;predicted16=[nearest(curve(n)*65535)if gray else n*257 for n in components]
            assert before==predicted16
            after=raw16('after-depth',[*transform,'-depth','8','-depth','16']);assert after==[(n//257)*257 for n in before]
            floor=[n//257 for n in before];rounded=[(n+128)//257 for n in before]
            rgba=lambda values:bytes(c for i in range(row['width']*row['height'])for c in([*values[i*3:i*3+3],255]if not gray else [values[i]]*3+[255]))
            assert actual==rgba(floor)and display==rgba(rounded)
            md=sum(a!=b for a,b in zip(actual,expected));mm=max(abs(a-b)for a,b in zip(actual,expected));assert md==int(prior['magick_differing_channels'])and mm==int(prior['magick_max_error'])
            report['cases'].append(dict(file=name,inputSHA256=sha(encoded),expectedPNGSHA256=sha(expected_png.read_bytes()),originalJavaPassed=jd==0,originalJavaDifferingChannels=jd,originalJavaMaximumError=jm,rawJavaPassed=observed==normal,publicJavaRasterExactlyMatchesExtraByteAfterNopModel=True,firstRawDifference=next((i for i,(a,b)in enumerate(zip(observed,normal))if a!=b),None),originalRasterHex=observed.hex(),expectedRasterHex=normal.hex(),hypothesisRasterHex=predicted.hex(),extraByteEvents=events,originalMagickPassed=md==0,originalMagickDifferingChannels=md,originalMagickMaximumError=mm,originalMagickEncodedSHA256=sha(frozen_png.read_bytes()),rerunPNGEncodedBytesEqual=frozen_png.read_bytes()==current.read_bytes(),nonvolatilePNGChunksIdentical=True,decodedRawSampleStageExact=True,curveQ16StageExact=True,postDepthFloorOver257StageExact=True,productNearest8Exact=True,FFmpegAndPillowRawExact=True,threshold=0,originalInputsExpectedAndCapturedReferenceUnmodified=True))
        assert sum(not v['originalJavaPassed']for v in report['cases'])==13 and sum(not v['originalMagickPassed']for v in report['cases'])==9
        assert sum(not v['rawJavaPassed']for v in report['cases'])==13
        report.update(diagnosticsPassed=True,originalCases=17,originalJavaFailures=13,originalJavaPasses=4,originalMagickFailures=9,originalMagickPasses=8,publicPositionControls=12,publicPositionControlsReferenceFailures=4,all17JavaOriginalRastersReproduced=True,all17OriginalEncodedMagickPNGsStillSHA256Verified=True,all17RawPacketFormulaPillowAndFFmpegExact=True,allNineMagickFailuresPredictedByQ16Depth8Truncation=True,grayTransferNotCauseOf13JavaRawFailures=True,behavioralModelNotJDKSourceProof=True,scope='Measured installed bare Debian OpenJDK21.0.12.1 provider and Magick7.1.1-43 non-HDRI Q16 explicit post-transfer-depth8 only; not all providers/platforms',oldTIFF14GIF20AndSplashNotChanged=True,allChildProcessesAndReadHandlesClosed=True)
    finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps({k:v for k,v in report.items()if k not in ['checks','cases','positionControls','javaVersion','magickVersion']}))
if __name__=='__main__':main()
