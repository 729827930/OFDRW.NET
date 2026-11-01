#!/usr/bin/env python3
"""Independent declaration oracle; synthetic index only, never a real signature."""
from pathlib import Path
import argparse,hashlib,json,os,posixpath,subprocess,time,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];start=time.monotonic();report=dict(passed=False,scope='SIGNATURE-only default-body index declarations; not cryptographic verification/full OFD-A/removal or all-documents validation',commands=calls,independentOracle='Python ZIP/XML index ID and Java-trim/type fold predicate; pypdf Chinese text; opaque CRC failure independently verified')
with zipfile.ZipFile(R/'samples/documents/reference-digests/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
indexpart='Doc_0/Archive102/Signatures.xml'
def xml(e):return E.tostring(e,encoding='utf-8',xml_declaration=True)
def entry(id='s1',type='Sign',target='Sign_0/UNOPENED.xml'):
 e=E.Element(q+'Signature',ID=id,BaseLoc=target)
 if type is not None:e.set('Type',type)
 return e
def prepare(entries=None,location=indexpart):
 parts=dict(base);root=E.fromstring(parts['OFD.xml']);body=root.find(q+'DocBody')
 if location is not None:E.SubElement(body,q+'Signatures').text=location
 parts['OFD.xml']=xml(root)
 if entries is not None:
  index=E.Element(q+'Signatures')
  for e in entries:index.append(e)
  parts[indexpart]=xml(index)
 return parts
def save(name,parts):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',zipfile.ZIP_STORED)as z:
  for n,b in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b)
 return f
def run(args,expected=0,parse=False):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1200]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stderr

def oracle(parts):
 root=E.fromstring(parts['OFD.xml']);pointer=root.find(q+'DocBody').find(q+'Signatures')
 if pointer is None:return []
 name=posixpath.normpath(pointer.text.strip().lstrip('/'));index=E.fromstring(parts[name]);out=[]
 for e in index.findall(q+'Signature'):
  raw=e.get('Type','');raw=raw.strip(''.join(map(chr,range(33))));raw=''.join({'İ':'i','ı':'i','ſ':'s','K':'k'}.get(c,c.lower()if 'A'<=c<='Z'else c)for c in raw);kind={'':'Seal','seal':'Seal','sign':'Sign'}[raw];out.append(kind)
 return out

def inspect(name,parts,state='Violated'):
 f=save(name,parts);before=f.read_bytes();v=run(['inspect-archive',f,'--rules','SIGNATURE'],0 if state=='Passed'else 2,True);rule=next(r for r in v['Rules']if r['Rule']=='SIGNATURE');assert rule['Status']==state and len(v['Rules'])==17 and len(v['NotImplementedRules'])==6 and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and not v['FullConformanceChecked']and v['Usage']['ImageParts']==0 and v['Usage']['XmlParts']<=2 and v['SelectedRulesPassed']==(state=='Passed')and v['EvaluationCompleted']==(state!='Failed');assert f.read_bytes()==before
 if state!='Failed':assert[i['Actual']for i in rule['Issues']]==oracle(parts)
 return f,v
try:
 unsigned,ur=inspect('source',prepare(location=None),state='Passed');assert ur['Usage']['XmlParts']==1
 ordinary=prepare([entry(),entry('印章',None,'Seal_0/UNOPENED.xml')]);declared,v=inspect('declarations-only',ordinary);(w/'selected-report.json').write_text(json.dumps(v,indent=2)+'\n');assert all(i['Location']==indexpart for r in v['Rules']if r['Rule']=='SIGNATURE'for i in r['Issues'])
 empty,_=inspect('empty-index',prepare([]),state='Passed');inspect('java-fold',prepare([entry('s1',' ſİgn '),entry('s2',' Seal '),entry('s3','')]))
 other=prepare(location=None);root=E.fromstring(other['OFD.xml']);body=E.SubElement(root,q+'DocBody');E.SubElement(E.SubElement(body,q+'DocInfo'),q+'DocID').text='OTHER TEST ONLY';E.SubElement(body,q+'DocRoot').text='MISSING-DOC.xml';E.SubElement(body,q+'Signatures').text='DO-NOT-READ.pfx';other['OFD.xml']=xml(root);_,other_report=inspect('other-body-only',other,state='Passed');assert other_report['Usage']['XmlParts']==1
 for i,target in enumerate(['MISSING.xml','DO-NOT-OPEN.pfx','https://invalid.example/NO-ACCESS','../../outside.xml']):inspect('opaque-target-'+str(i),prepare([entry(target=target)]))
 for i,location in enumerate(['MISSING.xml','DO-NOT-OPEN.DER','https://invalid.example/NO-ACCESS','../outside.xml','OFD.xml','']):inspect('bad-index-'+str(i),prepare(location=location),state='Failed')
 for name,entries in [('duplicate',[entry(),entry()]),('unknown-type',[entry(type='Unknown')]),('bad-id',[entry(id='not an ID')]),('too-many',[entry('s'+str(i))for i in range(129)])]:inspect(name,prepare(entries),state='Failed')
 dtd=prepare([]);dtd[indexpart]=b'<!DOCTYPE Signatures [<!ENTITY e SYSTEM "file:///DO-NOT-READ">]><Signatures xmlns="http://www.ofdspec.org/2016">&e;</Signatures>';inspect('dtd-index',dtd,state='Failed');foreign=prepare([]);foreign[indexpart]=b'<Signatures/>';inspect('foreign-index',foreign,state='Failed')
 bad=prepare([entry(target='opaque.dat')]);marker=b'TEST ONLY: UNAUTHENTICATED OPAQUE CRC CONTROL 102';bad['Doc_0/Archive102/opaque.dat']=marker;opaque=save('opaque-bad-crc',bad);raw=opaque.read_bytes();offset=raw.index(marker);raw=raw[:offset]+bytes([raw[offset]^1])+raw[offset+1:];opaque.write_bytes(raw);ov=run(['inspect-archive',opaque,'--rules','SIGNATURE'],2,True);assert next(r for r in ov['Rules']if r['Rule']=='SIGNATURE')['Status']=='Violated'and opaque.read_bytes()==raw
 try:
  with zipfile.ZipFile(opaque)as z:z.read('Doc_0/Archive102/opaque.dat')
  raise AssertionError('Original opaque CRC corruption must remain invalid')
 except zipfile.BadZipFile:pass
 for args in[['inspect-archive',declared],['inspect-archive',declared,'--rules','SIGNATURE,DOC_TYPE'],['inspect-archive',declared,'--rules','SIGNATURE,SIGNATURE']]:run(args,1)
 for name,f in [('declared',declared),('empty',empty)]:
  run(['convert-pdf',f,w/(name+'-denied.pdf')],1);run(['render',f,1,200,180,w/(name+'-denied.png')],1);assert not(w/(name+'-denied.pdf')).exists()and not(w/(name+'-denied.png')).exists()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[1])])))
 for name,f in[('declared',declared),('empty',empty)]:run(['merge-pages',plan,w/(name+'-denied-merge.ofd'),f],1);assert not(w/(name+'-denied-merge.ofd')).exists()
 error=run(['inspect-archive'],1);assert b'17-rule bounded subset'in error and b'--rules SIGNATURE'in error
 run(['convert-pdf',unsigned,w/'source.pdf']);pdf=PdfReader(w/'source.pdf');baseline=PdfReader(R/'samples/documents/reference-digests/source.pdf');norm=lambda p:(p.extract_text()or'').replace('\n','').replace(' ','');assert len(pdf.pages)==4 and[norm(p)for p in pdf.pages]==[norm(p)for p in baseline.pages]and any('中文'in(p.extract_text()or'')for p in pdf.pages);assert(w/'source.pdf').read_bytes()==(R/'samples/documents/reference-digests/source.pdf').read_bytes()
 assert all(ordinary[n]==b for n,b in base.items()if n!='OFD.xml');assert not list((w/'clean').iterdir());report.update(passed=True,syntheticDeclarationsOnlyNotRealSignatures=True,indexOracleMatchesDeclaredSignSealOrder=True,explicitSingleRuleAdmissionOnly=True,noEntryTargetsOrSignatureOrCertificatePayloadOpened=True,opaqueBadCRCRemainsUnopenedAndIndependentlyInvalid=True,unsignedChineseFourPagePDFUnchanged=True,signedAndEmptyDeclaredIndexPDFNativeAndMergeRefused=True,sourceInputBytesPreserved=True,currentCLIUsageCountDerived=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
