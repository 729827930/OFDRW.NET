#!/usr/bin/env python3
"""Independent ZIP/XML name-set checks; never authenticates or reads a signature value.
Uses only generated test data and the existing self-generated Chinese form.
"""
import argparse,base64,hashlib,json,os,struct,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E

p=argparse.ArgumentParser()
p.add_argument('--published',type=Path,required=True)
p.add_argument('--work-dir',type=Path,required=True)
p.add_argument('--java-output',type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False)
(w/'clean').mkdir();(w/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,checks=[],cryptographicSignatureStatus='NOT_VERIFIED',externalTargetsOpened=False,originalVisualFailuresInherited=True,fullLibraryVisualAcceptancePassed=False)
def run(*args,exit=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120)
 r['checks'].append(dict(arguments=list(map(str,args)),exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(args,s.stdout,s.stderr)
 return s
def manifest(files,signature='/signedvalue.dat'):
 e=E.Element(q+'DocEntries',dict(ID='manifest155',CreatorName='中文 Producer',Version='1.0',CreationDate='2026-11-04'))
 E.SubElement(e,q+'SignedValueLoc').text=signature;fl=E.SubElement(e,q+'FileList')
 for id,path in files:E.SubElement(fl,q+'File',dict(ID=id,FileLoc=path))
 return E.tostring(e,encoding='utf-8',xml_declaration=True)
def archive(name,rows,xml=None):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'w',zipfile.ZIP_STORED)as z:
  for key,value in rows:z.writestr(key,value)
  if xml is not None:z.writestr('OFDEntries.xml',xml)
 return path
def inspect(path,exit=0):
 out=json.loads(run('inspect-entries',path,exit=exit).stdout);assert out['scope']=='UNAUTHENTICATED_DECLARED_FILE_SET_ONLY';v=out['report']
 assert v['CryptographicSignatureStatus']=='NOT_VERIFIED'and not v['OtherPayloadsRead']and not v['OFDConformanceChecked']
 return v
def independent(path):
 with zipfile.ZipFile(path)as z:
  names=[v.filename for v in z.infolist()if not v.is_dir()];e=E.fromstring(z.read('OFDEntries.xml'));files=e.find(q+'FileList');loc=lambda s:s[1:]if s.startswith('/')else s
  signature=loc(e.find(q+'SignedValueLoc').text);locations=[loc(v.attrib['FileLoc'])for v in files];ids=[v.attrib['ID']for v in files]
  return dict(missing=list(dict.fromkeys(x for x in locations if x not in names)),extra=[x for x in names if x not in {*locations,signature,'OFDEntries.xml'}],signature=signature in names,duplicateIds=[x for i,x in enumerate(ids)if x in ids[:i]],duplicateLocations=[x for i,x in enumerate(locations)if x in locations[:i]])
def compare(path,exit):
 v=inspect(path,exit);i=independent(path)
 assert v['MissingDeclaredParts']==i['missing']and v['UnexpectedParts']==i['extra']and v['SignaturePartPresent']==i['signature']
 assert [d['Value']for d in v['DuplicateIds']]==i['duplicateIds']and[d['Value']for d in v['DuplicateFileLocations']]==i['duplicateLocations']
 return v
def stale_crc(source,name,label):
 b=bytearray(source.read_bytes());at=0
 while True:
  at=b.find(b'PK\x01\x02',at);assert at>=0
  n=struct.unpack_from('<H',b,at+28)[0]
  if bytes(b[at+46:at+46+n]).decode('utf-8')==name:b[at+16]^=1;break
  at+=4
 path=w/(label+'.ofd');path.write_bytes(b);return path
try:
 # Original Java writer and getter; lexical date writer/getter discrepancy remains visible.
 lines=a.java_output.read_text().splitlines();java_xml=base64.b64decode(lines[0]);j=E.fromstring(java_xml)
 assert j.tag==q+'DocEntries'and j.attrib['CreationDate']=='2026-11-04'
 assert lines[1:]==['/signedvalue.dat|2|2026-11-04','DATE_GETTER_FAILED:DateTimeParseException']
 rows=[('OFD.xml',b'not parsed as OFD'),('Data/中文.txt','中文 data'.encode()),('empty/',b''),('signedvalue.dat',b'NOT A SIGNATURE')]
 v=compare(archive('original-java-manifest',rows,java_xml),0);assert v['DeclaredFileSetMatches']
 assert v['Manifest']['Id']=='manifest155'and v['Manifest']['CreatorName']=='中文 Producer'and v['Manifest']['Version']=='1.0'and v['Manifest']['CreationDate']=='2026-11-04'
 assert [(f['Id'],f['FileLocation'])for f in v['Manifest']['Files']]==[('1','/OFD.xml'),('2','Data/中文.txt')]
 r['originalJava']=dict(root=j.tag,creationDate=j.attrib['CreationDate'],dateGetterFailureRetained=True,xmlSha256=hashlib.sha256(java_xml).hexdigest())
 files=[('1','/OFD.xml'),('2','Data/中文.txt')];good=archive('matching',rows,manifest(files));compare(good,0)
 compare(archive('missing-extra',rows+[('新文件.bin',b'')],manifest([('1','OFD.xml'),('2','missing.bin')])),2)
 compare(archive('duplicate-declarations',rows,manifest([('same','OFD.xml'),('same','/OFD.xml'),('3','Data/中文.txt')])),2)
 compare(archive('missing-signature',rows[:-1],manifest(files)),2)
 absent=inspect(archive('absent',rows),2);assert not absent['ManifestPresent']and absent['SignaturePartPresent']is None
 for location in ['./OFD.xml','a/../OFD.xml','//OFD.xml','a//b','https://invalid.example/NEVER-OPEN','C:/x','a\\b','empty/']:
  bad=archive('bad-location-'+str(len(r['checks'])),rows,manifest([('1',location)]));run('inspect-entries',bad,exit=1)
 for part in ['signedvalue.dat','Data/中文.txt']:
  path=stale_crc(good,part,'corrupt-'+str(len(r['checks'])));assert inspect(path)['DeclaredFileSetMatches'];run('verify-package',path,exit=1)
 run('inspect-entries',stale_crc(good,'OFDEntries.xml','corrupt-manifest'),exit=1)
 # Actual Chinese two-page content remains readable/renderable/exportable; this is not an authenticity test.
 source=root/'samples/documents/positioned-underline/form.ofd'
 with zipfile.ZipFile(source)as z:body=[(v.filename,z.read(v))for v in z.infolist()]
 body+=[('Data/空文件.txt',b''),('signedvalue.dat',b'UNAUTHENTICATED TEST PLACEHOLDER')]
 doc=archive('中文清单表单',body,manifest([(str(i+1),'/'+name)for i,(name,_)in enumerate(body[:-1])if not name.endswith('/')]))
 assert compare(doc,0)['DeclaredFileSetMatches'];before=hashlib.sha256(doc.read_bytes()).hexdigest()
 for label,path in [('source',source),('with-manifest',doc)]:
  run('inspect',path);run('convert-pdf',path,w/(label+'.pdf'));run('render',path,1,300,360,w/(label+'.png'))
 assert(w/'source.pdf').read_bytes()==(w/'with-manifest.pdf').read_bytes()
 assert(w/'source.png').read_bytes()==(w/'with-manifest.png').read_bytes()
 from pypdf import PdfReader
 pdf=PdfReader(w/'with-manifest.pdf',strict=True);assert len(pdf.pages)==2 and '中文'in''.join(p.extract_text()or''for p in pdf.pages)
 assert hashlib.sha256(doc.read_bytes()).hexdigest()==before
 # Actual rewrite entry points refuse instead of silently dropping/staling the declaration.
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2)])))
 for args in [('edit-ofd',edit,w/'refused-edit.ofd',doc),('merge-ofd',w/'refused-merge.ofd',doc),('repack-ofd',doc,w/'refused-draft.ofd')]:
  failure=run(*args,exit=1);assert 'OFDEntries.xml'in failure.stderr
 assert not any((w/name).exists()for name in ['refused-edit.ofd','refused-merge.ofd','refused-draft.ofd'])
 assert hashlib.sha256(doc.read_bytes()).hexdigest()==before
 r.update(passed=True,independentZipXmlComparisons=6,chinesePages=len(pdf.pages),ChineseNativeAndPdfBytesEqualWithoutManifest=True,sourceUnchanged=True,referenceLimit='Pinned Java core writer/getters; independent Python ZIP/XML name sets. No GMT0099 verifier or crypto interoperability.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k!='checks'},ensure_ascii=False))
