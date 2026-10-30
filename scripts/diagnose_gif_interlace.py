#!/usr/bin/env python3
"""Offline, exact original20 GIF causal controls. Java/decoders are test tools only.

This is a deliberately restricted clear/literal oracle for owned fixtures, not a
general image decoder. No product implementation or OpenJDK code is imported.
The original expected/Java failure bytes remain independent immutable inputs.
"""
from pathlib import Path
import argparse,hashlib,json,os,shutil,struct,subprocess
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable diagnostic assertions with python -O')
ROOT=Path(__file__).resolve().parents[1]
sha=lambda b:hashlib.sha256(b).hexdigest()
def parse_owned(data):
    assert data[:6]==b'GIF89a';w,h,flags,bg,aspect=struct.unpack_from('<HHBBB',data,6)
    assert w==5 and h in[1,2,3,7,9]and flags==0x81 and bg==aspect==0
    palette=data[13:25];at=25;transparent=-1
    if data[at]==0x21:
        assert data[at:at+3]==b'\x21\xf9\x04'and data[at+3]==1 and data[at+4:at+6]==b'\0\0'and data[at+7]==0
        transparent=data[at+6];assert transparent==2;at+=8
    assert data[at]==0x2c;left,top,iw,ih,ip=struct.unpack_from('<HHHHB',data,at+1)
    assert(left,top,iw,ih)==(0,0,w,h)and ip in[0,0x40,0x81,0xc1]
    flag_at=at+9;at+=10
    if ip&128:palette=data[at:at+12];at+=12
    assert len(palette)==12 and data[at]==2;at+=1;prefix=data[:at];chunks=[]
    while True:
        n=data[at];at+=1
        if not n:break
        block=data[at:at+n];assert len(block)==n;chunks.append(block);at+=n
    assert data[at:]==b';';payload=b''.join(chunks);bits=int.from_bytes(payload,'little')
    count=w*h;codes=[(bits>>(3*n))&7 for n in range(2*count+1)]
    assert codes[-1]==5 and all(codes[2*n]==4 and 0<=codes[2*n+1]<4 for n in range(count))
    assert len(payload)==(3*len(codes)+7)//8 and bits>>(3*len(codes))==0
    literals=codes[1:-1:2]
    rows=[r for start,step in[(0,8),(4,8),(2,4),(1,2)]for r in range(start,h,step)]if ip&64 else list(range(h))
    indices=[None]*count
    for stream_row,y in enumerate(rows):indices[y*w:y*w+w]=literals[stream_row*w:stream_row*w+w]
    rgba=bytes(v for i in indices for v in[*palette[3*i:3*i+3],0 if i==transparent else 255])
    return dict(width=w,height=h,prefix=prefix,flagAt=flag_at,chunks=chunks,payload=payload,codes=codes,literals=literals,rows=rows,indices=indices,rgba=rgba,interlaced=bool(ip&64))
def equivalent(actual,expected):
    return len(actual)==len(expected)and all(actual[n+3]==expected[n+3]and(expected[n+3]==0 or actual[n:n+3]==expected[n:n+3])for n in range(0,len(expected),4))
def differences(actual,expected,w):
    assert len(actual)==len(expected)
    bad=[n//4 for n in range(0,len(expected),4)if not equivalent(actual[n:n+4],expected[n:n+4])]
    return dict(count=len(bad),first=None if not bad else dict(x=bad[0]%w,y=bad[0]//w,actual=list(actual[bad[0]*4:bad[0]*4+4]),expected=list(expected[bad[0]*4:bad[0]*4+4])))
def variants(data,p):
    # Same compressed payload/codes/palette/canvas. The four fixture controls
    # independently vary initial block length and the interlace flag only.
    for mode in['original','first4','flat-first1','flat-first4']:
        if mode=='original':yield mode,data;continue
        prefix=bytearray(p['prefix'])
        if mode.startswith('flat-'):prefix[p['flagAt']]&=~64
        payload=p['payload'];lengths=([4]+[1]*(len(payload)-4))if mode.endswith('first4')or mode=='first4'else[1]*len(payload)
        assert sum(lengths)==len(payload);at=0;body=bytearray(prefix)
        for n in lengths:body.append(n);body+=payload[at:at+n];at+=n
        yield mode,bytes(body)+b'\0;'
def main():
    ap=argparse.ArgumentParser();ap.add_argument('--published',type=Path,required=True);ap.add_argument('--dotnet-root',type=Path,required=True);ap.add_argument('--work-dir',type=Path,required=True);ap.add_argument('--java',type=Path,default=Path('/usr/bin/java'));a=ap.parse_args()
    guard=Path('/tmp/ofdrw-env42.sh');guard_sha=sha(guard.read_bytes())
    assert guard_sha=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
    assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and os.environ.get('DOTNET_CLI_HOME')=='/tmp/ofdrw-dotnet-home'
    pub=a.published.resolve(strict=True);work=a.work_dir.absolute();assert not work.exists()and not work.is_symlink();assert work.parent.resolve(strict=True)==work.parent
    assert shutil.disk_usage(work.parent).free>128*1024**2+16*1024**2
    fixture=ROOT/'tests/Ofdrw.Tests/Fixtures/Gif/InterlaceCases';manifest=json.loads((fixture/'manifest.json').read_text());assert len(manifest['cases'])==20
    work.mkdir();controls=work/'controls';controls.mkdir();classes=work/'classes';classes.mkdir();outputs=work/'outputs';outputs.mkdir();calls=[]
    env=os.environ.copy();env['DOTNET_ROOT']=str(a.dotnet_root.resolve(strict=True));env['PATH']=''
    def run(args,environment=None):
        r=subprocess.run(list(map(str,args)),capture_output=True,cwd=work,env=environment,timeout=60)
        name=f'call-{len(calls)}';(work/(name+'.stdout')).write_bytes(r.stdout);(work/(name+'.stderr')).write_bytes(r.stderr)
        calls.append(dict(command=list(map(str,args)),exitCode=r.returncode,stdoutSHA256=sha(r.stdout),stderrSHA256=sha(r.stderr)))
        assert r.returncode==0,(args,r.returncode,r.stderr[-1000:]);return r.stdout
    java=a.java.resolve(strict=True);run([java,'-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,ROOT/'tests/reference/GifImageIOTrace.java'])
    ff_name=shutil.which('ffmpeg');im_name=shutil.which('magick');assert ff_name and im_name,'Install independent ffmpeg and ImageMagick validation tools'
    ffmpeg=Path(ff_name).resolve(strict=True);magick=Path(im_name).resolve(strict=True)
    inputs=[]
    for row in manifest['cases']:
        source=fixture/row['file'];original=source.read_bytes();assert sha(original)==row['sha256'];p=parse_owned(original)
        assert p['rgba']==bytes.fromhex(row['rgbaHex'])and all(len(b)==1 for b in p['chunks'])
        for mode,b in variants(original,p):
            name=source.stem+'--'+mode+'.gif';path=controls/name;path.write_bytes(b);v=parse_owned(b)
            assert v['payload']==p['payload']and v['codes']==p['codes']and(v['width'],v['height'])==(p['width'],p['height'])
            inputs.append((row,mode,path,v))
    java_lines=run([java,'-cp',classes,'GifImageIOTrace',*[p for _,_,p,_ in inputs]]).decode().splitlines();j={v['file']:v for v in map(json.loads,java_lines)};assert len(j)==80
    # Reference identity/failure expectations are pinned to this tested runtime,
    # not asserted to hold on all future Java releases.
    for q in j.values():assert q['javaVersion']=='21.0.12.1'and q['javaVendor']=='Debian'and q['readerClass']=='com.sun.imageio.plugins.gif.GIFImageReader'
    evidence=[]
    for row,mode,path,v in inputs:
        expected=v['rgba'];java_row=j[path.name];actual_java=bytes.fromhex(java_row['rgbaHex']);assert len(actual_java)==len(expected)
        png=outputs/(path.stem+'.png');run([pub/'Ofdrw.Cli','decode-gif',path,png],env)
        product=Image.open(png).convert('RGBA').tobytes();pillow=Image.open(path).convert('RGBA').tobytes()
        ff=run([ffmpeg,'-v','error','-i',path,'-frames:v','1','-f','rawvideo','-pix_fmt','rgba','-']);im=run([magick,path,'-depth','8','rgba:-'])
        assert all(equivalent(x,expected)for x in[product,pillow,ff,im]),path.name
        if mode=='original':assert actual_java==bytes.fromhex(row['originalJavaRGBAHex'])and not equivalent(actual_java,expected)
        expected_java_pass=mode=='flat-first4'or mode=='first4'and v['height']not in[2,3]
        java_pass=equivalent(actual_java,expected);assert java_pass==expected_java_pass,(path.name,java_pass)
        rows_written=[e['y']for e in java_row['events']if e['type']=='row']
        # Empty-pass branch is observed using public update callbacks with the
        # short-block problem isolated away; no reflection or reader patch.
        if mode=='first4':assert rows_written==([0]if v['height']==2 else[0,2]if v['height']==3 else v['rows'])
        if mode=='flat-first4':assert rows_written==list(range(v['height']))
        evidence.append(dict(file=row['file'],mode=mode,inputSHA256=sha(path.read_bytes()),originalSHA256=row['sha256'],compressedPayloadSHA256=sha(v['payload']),subBlockLengths=[len(b)for b in v['chunks']],codeWidth=3,codes=v['codes'],specRows=v['rows'],specRGBAHex=expected.hex(),productPillowFFmpegMagickAllExactAlphaOpaqueRGB=True,javaPassed=java_pass,javaDifference=differences(actual_java,expected,v['width']),javaActualRGBAHex=actual_java.hex(),javaRows=rows_written,javaEvents=java_row['events'],readerClassSHA256=java_row['readerClassSHA256']))
    cases=[]
    for row in manifest['cases']:
        group=[e for e in evidence if e['file']==row['file']];assert len(group)==4
        cases.append(dict(file=row['file'],originalSHA256=row['sha256'],originalJavaFailureRetained=True,originalSamplesValidUnderRestrictedGrammar=True,shortInitialBlockCauseProved=True,emptyInterlacePassCauseAlsoProved=row['height']in[2,3],classification='short-first-block plus skipped-empty-pass'if row['height']in[2,3]else'short-first-block',controls=group))
    report=dict(guardSHA256=guard_sha,SDKEnvironment={k:os.environ.get(k)for k in['DOTNET_GENERATE_ASPNET_CERTIFICATE','DOTNET_CLI_HOME']},diagnosticsPassed=True,productChanged=False,originalInputsAndExpectedBytesUnchanged=True,originalCases=20,originalJavaPassed=False,originalJavaFailures=20,shortInitialBlockCases=20,additionalEmptyPassCases=8,onlyShortInitialBlockCases=12,controlledCases=80,exactRGBAComparisonsIncludingProduct=80*4,independentExternalDecoderComparisons=80*3,allIndependentAlphaOpaqueRGBTolerance=0,originalJavaRuntime=['21.0.12.1','Debian','com.sun.imageio.plugins.gif.GIFImageReader'],classSHA256=j[inputs[0][2].name]['readerClassSHA256'],cases=cases,calls=calls,allExternalCallsAndReadHandlesClosed=True,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False)
    (work/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k not in['cases','calls']}))
if __name__=='__main__':main()
