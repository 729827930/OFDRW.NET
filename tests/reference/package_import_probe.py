#!/usr/bin/env python3
"""Offline independent decoded-payload and real CJK publication checks, no HTML/browser."""
import argparse,hashlib,io,json,os,struct,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

def run(published,output):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    cli=published/'Ofdrw.Cli';font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    def call(label,args,expected=0):
        r=subprocess.run([str(cli),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr)
        calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr
        return r
    call('sample',['create-container-sample',font,output/'source.ofd'])
    # Retain raw XML and unknown payloads without interpreting or executing them.
    with zipfile.ZipFile(output/'source.ofd')as src,zipfile.ZipFile(output/'input.ofd','w',zipfile.ZIP_DEFLATED)as dst:
        for info in reversed(src.infolist()):dst.writestr(info.filename,src.read(info))
        dst.writestr('Opaque/foreign.xml',b'<!DOCTYPE r SYSTEM "https://invalid.example/never"><r/>')
        dst.writestr('Opaque/empty/',b'');dst.writestr('Opaque/\U0001f600.bin',b'\x00\xffpayload')
    call('repack',['repack-ofd',output/'input.ofd',output/'repacked.ofd'])
    receipt=json.loads((output/'repack.stdout').read_bytes());assert receipt['allPayloadsChecked']and receipt['decodedPartBytesPreserved']and receipt['explicitEmptyDirectoriesPreserved']and receipt['cryptographicSignatureStatus']=='NOT_VERIFIED'and not receipt['ZIPEncodingAndTimestampsPreserved']and not receipt['arbitraryOFDGraphValidated']
    def payloads(path):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None
            return {i.filename:z.read(i)for i in z.infolist()}
    expected=payloads(output/'input.ofd');assert payloads(output/'repacked.ofd')==expected
    call('twice',['repack-ofd',output/'repacked.ofd',output/'twice.ofd']);assert(output/'repacked.ofd').read_bytes()==(output/'twice.ofd').read_bytes()
    original=sha(output/'repacked.ofd');call('no-overwrite',['repack-ofd',output/'input.ofd',output/'repacked.ofd'],1);assert sha(output/'repacked.ofd')==original
    input_sha=sha(output/'input.ofd');call('same-target',['repack-ofd',output/'input.ofd',output/'input.ofd'],1);assert sha(output/'input.ofd')==input_sha
    for label,name in [('before','input.ofd'),('after','repacked.ofd')]:
        call(label+'-pdf',['convert-pdf',output/name,output/(label+'.pdf')])
        call(label+'-native',['render',output/name,1,240,160,output/(label+'.png')])
    assert(output/'before.pdf').read_bytes()==(output/'after.pdf').read_bytes()
    texts=[]
    with PdfReader(output/'after.pdf')as pdf:
        assert len(pdf.pages)==2
        texts=[(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages];assert texts==['中文测试','中文']
    before=Image.open(output/'before.png').convert('RGB');after=Image.open(output/'after.png').convert('RGB');assert before.size==after.size==(240,160)and before.tobytes()==after.tobytes()and after.getpixel((60,100))==(0,0,255)
    # Changing the second DocBody proves the default document is not the whole guard.
    ns='{http://www.ofdspec.org/2016}'
    def altered(name,fn):
        with zipfile.ZipFile(output/'input.ofd')as src,zipfile.ZipFile(output/name,'w',zipfile.ZIP_DEFLATED)as dst:
            for info in src.infolist():dst.writestr(info.filename,fn(info.filename,src.read(info)))
    def signed(n,b):
        if n!='OFD.xml':return b
        x=E.fromstring(b);last=E.fromstring(E.tostring(list(x)[0]));E.SubElement(last,ns+'Signatures').text='MUST-NOT-FOLLOW.xml';x.append(last);return E.tostring(x,encoding='utf-8')
    altered('signed.ofd',signed);call('signed-refuse',['repack-ofd',output/'signed.ofd',output/'signed-out.ofd'],1);assert not(output/'signed-out.ofd').exists()
    def restricted(n,b):
        if not n.endswith('Document.xml'):return b
        x=E.fromstring(b);p=E.SubElement(x,ns+'Permissions');E.SubElement(p,ns+'Edit').text='false';return E.tostring(x,encoding='utf-8')
    altered('restricted.ofd',restricted);call('permissions-refuse',['repack-ofd',output/'restricted.ofd',output/'restricted-out.ofd'],1);assert not(output/'restricted-out.ofd').exists()
    with zipfile.ZipFile(output/'bad-crc.ofd','w',zipfile.ZIP_STORED)as z:
        for n,b in expected.items():z.writestr(n,b)
    bad=bytearray((output/'bad-crc.ofd').read_bytes());at=0;damaged=False
    with zipfile.ZipFile(io.BytesIO(bad))as z:
        info=z.getinfo('Opaque/\U0001f600.bin');at=info.header_offset;length,extra=struct.unpack_from('<HH',bad,at+26);bad[at+30+length+extra]^=1;damaged=True
    assert damaged;(output/'bad-crc.ofd').write_bytes(bad);call('crc-refuse',['repack-ofd',output/'bad-crc.ofd',output/'crc-out.ofd'],1);assert not(output/'crc-out.ofd').exists()
    assert not list(output.glob('.*.tmp'))and not list(clean.iterdir())
    report=dict(passed=True,actualPublishedCLI=True,browserCalls=0,HTMLProbeCalls=0,allDecodedPayloadsExact=True,explicitEmptyDirectoriesPreserved=True,
        deterministicSecondRepack=True,noOverwriteAndSameTargetProtected=True,unreferencedCRCRefused=True,secondDocumentSignatureRefusedWithoutTarget=True,
        restrictedPermissionsRefused=True,actualChinesePages=2,independentPDFText=texts,beforeAfterPDFBytesIdentical=True,beforeAfterNativePixelsIdentical=True,
        originalCairoExactExtentGateChanged=False,fullVisualAcceptancePassed=False,cryptographicSignatureStatus='NOT_VERIFIED',calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();run(a.published.resolve(),a.output.resolve())
