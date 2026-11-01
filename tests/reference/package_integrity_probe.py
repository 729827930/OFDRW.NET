#!/usr/bin/env python3
"""Offline independent ZIP CRC/SHA oracle and clean published Chinese workflow.
No source extraction, Java runtime, URI execution or signature/OFD-A claims.
"""
from pathlib import Path
import argparse,hashlib,json,os,struct,subprocess,time,zipfile,zlib
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',required=True,type=Path);p.add_argument('--output',required=True,type=Path);a=p.parse_args()
R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli'
env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');calls=[];checks=[];probe_started=time.monotonic();H=lambda b:hashlib.sha256(b).hexdigest()
report=dict(passed=False,commands=calls,checks=checks,scope='Central-directory ZIP payload length/CRC/SHA only; not XML/OFD conformance, authenticity or cryptographic verification',windowsTested=False,macOSTested=False)
def run(args,expected=0,parse=False):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls)
 (w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=H(r.stdout),stderrSHA256=H(r.stderr)))
 assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected==0 or not r.stdout
 return json.loads(r.stdout)if parse else r
def save(name,parts,method=zipfile.ZIP_STORED):
 path=w/name
 with zipfile.ZipFile(path,'x')as z:
  for n,b in parts.items():i=zipfile.ZipInfo(n,(2026,1,1,0,0,0));i.compress_type=method;i.extra=b'\xfe\xca\x03\x00abc';z.writestr(i,b)
 return path
def verify(path):
 before=path.read_bytes();r=run(['verify-package',path],parse=True)
 assert r['scope']=='ZIP_CENTRAL_DIRECTORY_PAYLOAD_INTEGRITY_ONLY'and r['cryptographicSignatureStatus']=='NOT_VERIFIED'and not r['xmlOrOFDConformanceChecked']and r['allEntriesActuallyRead']
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;expected=[dict(Location=i.filename,Bytes=len(z.read(i)),Crc32=f'{zlib.crc32(z.read(i))&0xffffffff:08x}',Sha256=H(z.read(i)),IsDirectory=i.is_dir())for i in sorted(z.infolist(),key=lambda i:i.filename)]
 assert r['Parts']==expected and r['UncompressedBytes']==sum(v['Bytes']for v in expected)and path.read_bytes()==before
 checks.append(dict(file=path.name,parts=len(expected),rawBytes=r['UncompressedBytes'],independentCRCAndSHA256Exact=True,inputUnchanged=True));return r
def corrupt(source,target,name):
 b=bytearray(source.read_bytes())
 with zipfile.ZipFile(source)as z:i=z.getinfo(name);at=i.header_offset;start=at+30+struct.unpack_from('<H',b,at+26)[0]+struct.unpack_from('<H',b,at+28)[0];assert i.compress_size>4;b[start+3]^=1
 target.write_bytes(b)
 try:
  with zipfile.ZipFile(target)as z:z.read(name)
 except(zipfile.BadZipFile,zlib.error):pass
 else:raise AssertionError('Independent decoder accepted corrupt fixture')
 run(['verify-package',target],1);checks.append(dict(file=target.name,originalSHA256=H(source.read_bytes()),corruptSHA256=H(b),independentCorruptionRefused=True,originalTolerance=0))
try:
 source=R/'samples/documents/archive-reference-clips/source.ofd'
 with zipfile.ZipFile(source)as z:parts={n:z.read(n)for n in z.namelist()}
 parts.update({'unused.bin':bytes(range(256))*4,'empty.bin':b'','empty-directory/':b'','opaque-directory/':b'bytes are still verified','unused-中文.txt':'未引用载荷😀'.encode(),'资源😀/正文.bin':'带扩展字段的中文资源'.encode()})
 intact=save('intact.ofd',parts);r=verify(intact);verify(save('deflated.ofd',parts,zipfile.ZIP_DEFLATED));verify(save('empty.zip',{}));verify(save('opaque-xml.zip',{'OFD.xml':b'<!DOCTYPE no-parse SYSTEM "file:///NO-READ">'}))
 corrupt(intact,w/'corrupt-stored.ofd','unused.bin');corrupt(w/'deflated.ofd',w/'corrupt-deflated.ofd','unused.bin')
 # Independent full raw extents expose output hidden by size-limited entry views.
 for method,label in [(zipfile.ZIP_STORED,'stored'),(zipfile.ZIP_DEFLATED,'deflated')]:
  for delta in [-1,1]:
   value=bytes(range(250))*4;f=save('forged-'+label+str(delta)+'.zip',{'data':value},method);b=bytearray(f.read_bytes());cd=struct.unpack_from('<I',b,len(b)-22+16)[0];start=30+struct.unpack_from('<H',b,26)[0]+struct.unpack_from('<H',b,28)[0];compressed=struct.unpack_from('<I',b,cd+20)[0]
   raw=zlib.decompress(b[start:start+compressed],-15)if method==zipfile.ZIP_DEFLATED else bytes(b[start:start+compressed]);assert raw==value
   for at in[22,cd+24]:struct.pack_into('<I',b,at,len(value)+delta)
   if delta<0:
    for at in[14,cd+16]:struct.pack_into('<I',b,at,zlib.crc32(value[:-1])&0xffffffff)
   f.write_bytes(b);run(['verify-package',f],1);checks.append(dict(file=f.name,independentRawBytes=len(raw),declaredBytes=len(value)+delta,forgedPrefixCRC=delta<0,refusedWithOriginalZeroTolerance=True))
 # The ordinary reader must also refuse a valid XML prefix hiding extra output.
 rootparts=dict(parts);prefix=rootparts['OFD.xml'];rootparts['OFD.xml']=prefix+b'UNDECLARED-TAIL';forged=save('forged-root.ofd',rootparts,zipfile.ZIP_DEFLATED);b=bytearray(forged.read_bytes())
 with zipfile.ZipFile(forged)as z:info=z.getinfo('OFD.xml');local=info.header_offset
 cd=struct.unpack_from('<I',b,len(b)-22+16)[0]
 while bytes(b[cd+46:cd+46+struct.unpack_from('<H',b,cd+28)[0]])!=b'OFD.xml':cd+=46+sum(struct.unpack_from('<HHH',b,cd+28))
 for at in[local+22,cd+24]:struct.pack_into('<I',b,at,len(prefix))
 for at in[local+14,cd+16]:struct.pack_into('<I',b,at,zlib.crc32(prefix)&0xffffffff)
 forged.write_bytes(b);run(['verify-package',forged],1);run(['inspect',forged],1);checks.append(dict(file=forged.name,ordinaryReaderAlsoRefusedUndeclaredDeflateOutput=True))
 for args in [[intact,'--max-total-bytes',r['UncompressedBytes']-1],[intact,'--max-total-bytes','-1'],[intact,'--max-total-bytes','0'],[intact,'--unknown'],[intact,'--max-total-bytes','1','--max-total-bytes','2']]:run(['verify-package',*args],1)
 run(['verify-package',intact,'--max-total-bytes',r['UncompressedBytes']],parse=True)
 verify(save('signed-declaration.zip',{'OFD.xml':b'<OFD><Signatures>DO-NOT-RESOLVE.pfx</Signatures></OFD>','opaque.bin':b'not an actual signature'}))
 run(['verify-package',save('unsafe.zip',{'../no-extraction':b'unsafe'})],1)
 method=save('unsupported-method.zip',{'data':b'test'});b=bytearray(method.read_bytes());struct.pack_into('<H',b,8,12);central=b.index(b'PK\x01\x02');struct.pack_into('<H',b,central+10,12);method.write_bytes(b);run(['verify-package',method],1)
 for src,out in [(source,'baseline.pdf'),(intact,'source.pdf')]:run(['convert-pdf',src,w/out])
 text=lambda page:(page.extract_text()or'').replace(' ','').replace('\n','')
 baseline=PdfReader(w/'baseline.pdf');pdf=PdfReader(w/'source.pdf');assert len(pdf.pages)==len(baseline.pages)==4 and[text(x)for x in pdf.pages]==[text(x)for x in baseline.pages]and any('中文'in text(x)for x in pdf.pages)
 run(['render',intact,1,240,200,w/'source.png']);assert Image.open(w/'source.png').convert('RGBA').tobytes()==Image.open(R/'samples/documents/archive-reference-clips/source.png').convert('RGBA').tobytes()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,document=1,pages=[2,1]),dict(source=2,document=1,pages=[3])])));run(['merge-pages',plan,w/'merged.ofd',intact,source]);verify(w/'merged.ofd');run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert[text(x)for x in PdfReader(w/'merged.pdf').pages]==[text(pdf.pages[i-1])for i in[2,1,3]]
 assert not list((w/'clean').iterdir())
 report.update(passed=True,actualChineseFourPagePDFTextAndMergeOrderExact=True,originalNative240x200PixelsExact=True,noFilesExtractedIntoCleanDirectory=True,fullVisualAcceptanceClaimed=False,oldVisualFailuresInheritedNotReclassified=True)
finally:report['elapsedSeconds']=time.monotonic()-probe_started;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(dict(passed=report['passed'],commands=len(calls),checks=len(checks))))
