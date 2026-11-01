#!/usr/bin/env python3
"""Independent OpenSSL-backed raw-SM3 comparison against a clean published CLI.
No keys, certificates, valid signatures, network or Java runtime are used.
"""
from pathlib import Path
import argparse,base64,hashlib,json,os,ssl,subprocess,time,zipfile
import xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Acceptance assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists()and not w.is_symlink();w.mkdir();clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);report=dict(passed=False,scope='Unauthenticated raw reference hashes only, never signature/authentication verification',oracle=ssl.OPENSSL_VERSION,commands=[],vectors=[],refusals=[],runtimeJavaNativeSM3ProviderOrExternalCommandsRequired=False);start=time.monotonic()
def run(args,expected=0):
 cmd=[str(exe),*map(str,args)];t=time.monotonic();r=subprocess.run(cmd,cwd=clean,env=env,capture_output=True,timeout=120);i=len(report['commands']);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);report['commands'].append(dict(args=list(map(str,args)),exitCode=r.returncode,expectedExitCode=expected,elapsedSeconds=time.monotonic()-t,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1500]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if args[0].startswith('compare-')and expected!=1 else r.stdout

def save(name,parts):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_STORED)as z:
  for n,data in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),data)
 return path

def refs(name,parts,method='SM3',algorithm='sm3'):
 root=E.Element(q+'References',{}if method is None else dict(CheckMethod=method))
 for n,data in sorted(parts.items()):E.SubElement(E.SubElement(root,q+'Reference',FileRef='/'+n),q+'CheckValue').text=base64.b64encode(hashlib.new(algorithm,data).digest()).decode()
 path=w/(name+'.xml');path.write_bytes(E.tostring(root,encoding='utf-8',xml_declaration=True));return path

def checked(value,parts,methods,expected=True):
 assert value['CryptographicSignatureStatus']=='NOT_VERIFIED'and value['AllListedDigestsMatch']==expected and 'UNAUTHENTICATED'in value['Scope'];assert value['ComparedReferences']==len(value['Results'])>0
 for row in value['Results']:
  alg=methods[row['SignatureId']]if isinstance(methods,dict)else methods;actual=base64.b64encode(hashlib.new(alg,parts[row['Part']]).digest()).decode();assert row['ActualBase64']==actual and row['Matches']==(row['ExpectedBase64']==actual)
 return value
try:
 source=R/'samples/documents/reference-digests/source.ofd'
 with zipfile.ZipFile(source)as z:base={n:z.read(n)for n in z.namelist()};assert len(base)==len(z.namelist())
 source=save('source',base);before=hashlib.sha256(source.read_bytes()).hexdigest();manifest=refs('references',base);v=checked(run(['compare-reference-digests',source,manifest]),base,'sm3');assert v['UniqueParts']==len(base)and v['UniqueBytes']==sum(map(len,base.values()));report['sourceParts']=len(base)
 for n in [*range(65),119,120,127,128,129,4096,65537,1048593]:
  payload=bytes((i*37+11)&255 for i in range(n));parts=dict(base,**{'payload.bin':payload});ofd=save(f'vector-{n}',parts);m=refs(f'vector-{n}',{'payload.bin':payload});value=checked(run(['compare-reference-digests',ofd,m]),parts,'sm3');assert value['UniqueParts']==1 and value['UniqueBytes']==value['ReservedWorkBytes']==n;report['vectors'].append(dict(bytes=n,sha256=hashlib.sha256(payload).hexdigest(),sm3=hashlib.new('sm3',payload).hexdigest(),actualSM3Base64=value['Results'][0]['ActualBase64']))
 payload='中英文 raw XML\r\n<a v="1">text</a>\n'.encode();parts=dict(base,**{'literal.xml':payload});raw=save('raw-xml',parts);m=refs('raw-xml',{'literal.xml':payload});checked(run(['compare-reference-digests',raw,m]),parts,'sm3');changed=dict(parts,**{'literal.xml':payload.replace(b'"1"',b"'1'")});tampered=save('equivalent-infoset-distinct-bytes',changed);checked(run(['compare-reference-digests',tampered,m],2),changed,'sm3',False);forged=refs('attacker-rehashed',changed);checked(run(['compare-reference-digests',tampered,forged]),changed,'sm3');report['rehashedUntrustedManifestStillNotVerified']=True
 for i,method in enumerate([None,'sm3',' SM3','SM3 ','1.2.156.10197.1.401','MD5','SHA1']):
  m=refs(f'unsupported-{i}',base,method);run(['compare-reference-digests',source,m],1);report['refusals'].append(str(method))
 for name,path in [('traversal','/../escape'),('canonical','/x/../OFD.xml'),('uri','https://example.invalid/no-access'),('sensitive','/key.pem')]:
  node=E.Element(q+'References',CheckMethod='SM3');E.SubElement(E.SubElement(node,q+'Reference',FileRef=path),q+'CheckValue').text=base64.b64encode(bytes(32)).decode();m=w/(name+'.xml');m.write_bytes(E.tostring(node));run(['compare-reference-digests',source,m],1)
 for n in [0,1,31,33]:
  node=E.Element(q+'References',CheckMethod='SM3');E.SubElement(E.SubElement(node,q+'Reference',FileRef='/OFD.xml'),q+'CheckValue').text=base64.b64encode(bytes(n)).decode();m=w/f'length-{n}.xml';m.write_bytes(E.tostring(node));run(['compare-reference-digests',source,m],1)
 # Same physical part across three independent declarations must use algorithm-aware caching.
 payload=b'abc';declared=dict(base,**{'payload.bin':payload});root=E.fromstring(declared['OFD.xml']);root.find(q+'DocBody').append(E.Element(q+'Signatures'));root.find(q+'DocBody').find(q+'Signatures').text='Doc_0/Signs/Signatures.xml';declared['OFD.xml']=E.tostring(root,encoding='utf-8');index=E.Element(q+'Signatures');methods={}
 for i,alg in enumerate(['sm3','sha256','sm3']):
  sid='s'+str(i);methods[sid]=alg;E.SubElement(index,q+'Signature',ID=sid,Type='Sign',BaseLoc=f'S{i}/Signature.xml');info=E.Element(q+'SignedInfo');E.SubElement(info,q+'Provider',ProviderName='NOT A REAL SIGNATURE');E.SubElement(info,q+'SignatureMethod').text='NOT IMPLEMENTED';rr=E.SubElement(info,q+'References',CheckMethod='SM3'if alg=='sm3'else'SHA-256');E.SubElement(E.SubElement(rr,q+'Reference',FileRef='/payload.bin'),q+'CheckValue').text=base64.b64encode(hashlib.new(alg,payload).digest()).decode();description=E.Element(q+'Signature');description.append(info);E.SubElement(description,q+'SignedValue').text='NOT-A-SIGNATURE.txt';declared[f'Doc_0/Signs/S{i}/Signature.xml']=E.tostring(description,encoding='utf-8');declared[f'Doc_0/Signs/S{i}/NOT-A-SIGNATURE.txt']=b'OPAQUE TEST ONLY, NOT A SIGNATURE OR CERTIFICATE '+bytes([65+i])
 declared['Doc_0/Signs/Signatures.xml']=E.tostring(index,encoding='utf-8');signed=save('test-only-declarations-NOT-VALID-SIGNATURES',declared);v=checked(run(['compare-signature-reference-digests',signed]),declared,methods);assert [r['SignatureId']for r in v['Results']]==['s0','s1','s2']and(v['UniqueParts'],v['UniqueBytes'],v['ReservedWorkBytes'])==(1,3,9);report['mixedAlgorithmsCacheAndAccountingPassed']=True
 raw=bytearray(signed.read_bytes());marker=declared['Doc_0/Signs/S0/NOT-A-SIGNATURE.txt'];raw[raw.index(marker)]^=1;bad=w/'bad-opaque-crc.ofd';bad.write_bytes(raw);checked(run(['compare-signature-reference-digests',bad]),declared,methods);report['opaqueSignedValueCRCNotRead']=True
 for args in [['convert-pdf',signed,w/'denied.pdf'],['render',signed,1,40,30,w/'denied.png'],['edit-ofd',R/'samples/documents/view-preferences/edit.json',w/'denied.ofd',signed],['compare-reference-digests',signed,manifest]]:run(args,1)
 assert not any((w/n).exists()for n in ['denied.pdf','denied.png','denied.ofd'])
 run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf');assert len(pdf.pages)==4 and any('中文'in(p.extract_text()or'')for p in pdf.pages);assert(w/'source.pdf').read_bytes()==(R/'samples/documents/reference-digests/source.pdf').read_bytes();run(['render',source,1,200,180,w/'source.png']);assert Image.open(w/'source.png').convert('RGB').tobytes()==Image.open(R/'samples/documents/view-preferences/source-preview.png').convert('RGB').tobytes();run(['convert-pdf',source,w/'source.pdf'],1)
 assert hashlib.sha256(source.read_bytes()).hexdigest()==before and not list(clean.iterdir());report.update(passed=True,independentVectors=len(report['vectors']),sourceUnchanged=True,sourcePDFPages=4,sourcePDFRawBytesAndNativePixelsUnchanged=True,allDeclaredSignedTransformsStillRefused=True,allResultsRemainNOT_VERIFIED=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k not in ['commands','vectors']}))
