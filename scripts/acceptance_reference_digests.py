#!/usr/bin/env python3
"""Unauthenticated raw OFD checksum comparison, never a cryptographic signature verdict.
All declared-signature fixtures here are explicitly non-cryptographic test-only inputs.
"""
from pathlib import Path
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Optimized acceptance forbidden')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';base=root/'samples/documents/view-preferences/source.ofd';report=dict(functionalPassed=False,cryptographicSignatureVerificationImplemented=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIAdoptionTested=False,checks=[],independentManifests=[],nativeZeroPairs=[],PDFZeroPairs=[])
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=r.returncode,expectedExitCode=expected,stderr=r.stderr));assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr)
 if expected==1:assert not r.stdout
 return r

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def save(name,data,stored=False):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_STORED if stored else zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b,compress_type=zipfile.ZIP_STORED if stored else zipfile.ZIP_DEFLATED)
 return path

def refs(name,data,method='SHA-256',algorithm='sha256'):
 import base64
 node=E.Element(q+'References',{}if method is None else dict(CheckMethod=method))
 for n,b in data.items():E.SubElement(E.SubElement(node,q+'Reference',FileRef='/'+n),q+'CheckValue').text=base64.b64encode(hashlib.new(algorithm,b).digest()).decode()
 path=w/(name+'.xml');path.write_bytes(E.tostring(node,encoding='utf-8',xml_declaration=True));return path

def compare(path,manifest,expected=0,declared=False,algorithm='sha256'):
 value=json.loads(run(['compare-signature-reference-digests',path]if declared else['compare-reference-digests',path,manifest],expected).stdout);assert value['CryptographicSignatureStatus']=='NOT_VERIFIED'and value['AllListedDigestsMatch']==(expected==0)and 'UNAUTHENTICATED'in value['Scope'];assert value['ComparedReferences']==len(value['Results'])
 for r in value['Results']:
  import base64
  raw=parts(path)[r['Part']];assert r['ActualBase64']==base64.b64encode(hashlib.new(algorithm,raw).digest()).decode();assert r['Matches']==(r['ActualBase64']==r['ExpectedBase64'])
 return value
try:
 data=parts(base);source=save('source',data);before=hashlib.sha256(source.read_bytes()).hexdigest();manifest=refs('references',data);value=compare(source,manifest);assert value['UniqueParts']==len(data)and value['UniqueBytes']==sum(map(len,data.values()));report['independentManifests'].append(dict(file=manifest.name,parts=len(data),allActualDigestsPythonSHA256Exact=True,cryptographicStatus='NOT_VERIFIED'))
 # An unauthenticated manifest can be rewritten along with its content: ALWAYS NOT_VERIFIED.
 tampered=dict(data);page=next(n for n in data if n.endswith('Content.xml'));tampered[page]=tampered[page].replace('中文'.encode(),'OFD'.encode(),1);assert tampered[page]!=data[page];changed=save('tampered',tampered);mismatch=compare(changed,manifest,2);assert sum(not v['Matches']for v in mismatch['Results'])==1
 forged=refs('attacker-rehashed-unsigned-manifest',tampered);fake=compare(changed,forged);assert fake['CryptographicSignatureStatus']=='NOT_VERIFIED';report['rewrittenContentAndManifestStillNeverAuthenticates']=True
 for method in ['SHA256','SM3','MD5','SHA1',None,'sha256']:
  m=refs('algorithm-'+str(method),data,method)
  if method=='SHA256':compare(source,m)
  elif method=='SM3':
   # Preserve the original SHA256-valued input. SM3 now computes a different
   # digest and returns mismatch2; the original unsupported1 observation is false.
   compare(source,m,2,algorithm='sm3')
   sm=refs('actual-SM3-references',data,'SM3',algorithm='sm3');ok=compare(source,sm,algorithm='sm3')
   report['supersededSM3UnsupportedObservation']=dict(originalExpectedExitCode=1,actualExitCode=2,passed=False,supersededByBoundedCapability=True,correctSM3InputExitCode=0,independentOpenSSLSM3ActualBytesExact=True,positiveComparedParts=ok['ComparedReferences'])
  else:run(['compare-reference-digests',source,m],1)
 # Same XML infoset but distinct source bytes must not be canonicalized before hashing.
 xml=dict(data,**{'literal.xml':b'<x a="1">value</x>'});first=save('xml-literal',xml);xm=refs('xml-literal',xml);compare(first,xm);xml['literal.xml']=b"<x a='1'>value</x>";second=save('xml-single-quotes',xml);compare(second,xm,2)
 import base64
 altered=E.parse(manifest).getroot();altered.append(E.fromstring(E.tostring(altered[0])));dup=w/'duplicate.xml';dup.write_bytes(E.tostring(altered));run(['compare-reference-digests',source,dup],1)
 for name,path in [('escape','/../../outside'),('relative','payload'),('uri','https://example.invalid/resource'),('noncanonical','/Doc_0/../OFD.xml'),('sensitive','/key.pem')]:
  r=E.Element(q+'References',CheckMethod='SHA256');E.SubElement(E.SubElement(r,q+'Reference',FileRef=path),q+'CheckValue').text=base64.b64encode(bytes(32)).decode();f=w/(name+'.xml');f.write_bytes(E.tostring(r));run(['compare-reference-digests',source,f],1)
 for i,text in enumerate(['','Y','YQ=','YQ===','YW Jj','_A==']):
  r=E.Element(q+'References',CheckMethod='SHA256');E.SubElement(E.SubElement(r,q+'Reference',FileRef='/OFD.xml'),q+'CheckValue').text=text;f=w/('bad-base64'+str(i)+'.xml');f.write_bytes(E.tostring(r));run(['compare-reference-digests',w/'missing.ofd',f],1)
 dtd=w/'dtd.xml';dtd.write_text('<!DOCTYPE x [<!ENTITY a SYSTEM "file:///never-read">]><References xmlns="http://www.ofdspec.org/2016">&a;</References>');run(['compare-reference-digests',w/'missing.ofd',dtd],1)
 # Explicitly fake DECLARATIONS test metadata path binding, not signing implementation.
 declared=dict(data);ofd=E.fromstring(declared['OFD.xml']);E.SubElement(ofd.find(q+'DocBody'),q+'Signatures').text='Doc_0/Signs/Signatures.xml';declared['OFD.xml']=E.tostring(ofd,encoding='utf-8');protected=refs('test-only-protected',declared)
 index=E.Element(q+'Signatures');E.SubElement(index,q+'MaxSignId').text='s1';E.SubElement(index,q+'Signature',ID='s1',Type='Sign',BaseLoc='Sign_0/Signature.xml');description=E.Element(q+'Signature');info=E.SubElement(description,q+'SignedInfo');E.SubElement(info,q+'Provider',ProviderName='TEST ONLY - NO CRYPTOGRAPHIC SIGNATURE');info.append(E.parse(protected).getroot());E.SubElement(info,q+'SignatureMethod').text='UNIMPLEMENTED_TEST_ONLY';E.SubElement(description,q+'SignedValue').text='NOT-A-CRYPTOGRAPHIC-SIGNATURE.txt'
 declared['Doc_0/Signs/Signatures.xml']=E.tostring(index,encoding='utf-8');declared['Doc_0/Signs/Sign_0/Signature.xml']=E.tostring(description,encoding='utf-8');opaque='Doc_0/Signs/Sign_0/NOT-A-CRYPTOGRAPHIC-SIGNATURE.txt';declared[opaque]=b'NOT A SIGNATURE; NO CERTIFICATE OR KEY; TEST ONLY'
 signed=save('test-only-declarations-not-valid-signature',declared);ins=json.loads(run(['inspect-signatures',signed]).stdout);assert ins['CryptographicSignatureStatus']=='NOT_VERIFIED'and len(ins['Signatures'])==1;compare(signed,None,declared=True);run(['compare-reference-digests',signed,manifest],1)
 badopaque=dict(declared);badopaque[opaque]=b'CHANGED OPAQUE TEST DATA';compare(save('changed-opaque-still-not-verified',badopaque),None,declared=True)
 raw=save('bad-opaque-crc',declared,True).read_bytes();offset=raw.index(declared[opaque]);corrupt=bytearray(raw);corrupt[offset]^=1;crc=w/'bad-opaque-crc.ofd';crc.write_bytes(corrupt);c=json.loads(run(['compare-signature-reference-digests',crc]).stdout);assert c['AllListedDigestsMatch']and c['CryptographicSignatureStatus']=='NOT_VERIFIED';report['opaquePayloadNeverOpenedEvenWhenCRCInvalid']=True
 for args in [['convert-pdf',signed,w/'denied.pdf'],['render',signed,1,20,20,w/'denied.png'],['edit-ofd',root/'samples/documents/view-preferences/edit.json',w/'denied.ofd',signed]]:run(args,1)
 assert not any((w/n).exists()for n in ['denied.pdf','denied.png','denied.ofd'])
 # Full Chinese unsigned flow stays usable; comparison itself changes no source bytes.
 edit=root/'samples/documents/view-preferences/edit.json';run(['edit-ofd',edit,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source])
 for label,count,page in [('source',4,1),('edited',5,2),('merged',9,9)]:
  path=w/(label+'.ofd');m=refs(label+'-references',parts(path));compare(path,m);pdf=w/(label+'.pdf');run(['convert-pdf',path,pdf]);pr=PdfReader(pdf);assert len(pr.pages)==count and any('中文'in(p.extract_text()or'')for p in pr.pages)
  baseline=root/'samples/documents/view-preferences'/(label+'.pdf');assert pdf.read_bytes()==baseline.read_bytes();report['PDFZeroPairs'].append(label)
  png=w/(label+'-preview.png');size=(180,200)if label=='edited'else(200,180);run(['render',path,page,*size,png]);actual=Image.open(png).convert('RGB');expected=Image.open(root/'samples/documents/view-preferences'/(label+'-preview.png')).convert('RGB');assert actual.tobytes()==expected.tobytes();report['nativeZeroPairs'].append(label)
 assert hashlib.sha256(source.read_bytes()).hexdigest()==before and not list(clean.iterdir());report.update(functionalPassed=True,sourceEditedMergedPages=[4,5,9],expectedRefusals=sum(c['expectedExitCode']==1 for c in report['checks']),expectedMismatchReports=sum(c['expectedExitCode']==2 for c in report['checks']),referenceComparisonsNeverAlterPackage=True,allDeclaredSignatureEditsAndExportsStillRefused=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
