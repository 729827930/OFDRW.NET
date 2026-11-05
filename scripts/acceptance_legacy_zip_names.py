#!/usr/bin/env python3
"""Published explicit GBK import, independent Python ZIP metadata/payload checks, real Chinese OFD pipeline."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,struct,subprocess,zipfile,zlib,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,calls=[],archives=[],pairs=[],browserCalls=0,push=False,deployment=False,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
class LegacyInfo(zipfile.ZipInfo):
 def _encodeFilenameFlags(self):return self.filename.encode('gbk'),self.flag_bits&~0x800
class BadInfo(zipfile.ZipInfo):
 raw=b'\x81';efs=False
 def _encodeFilenameFlags(self):return self.raw,(self.flag_bits|0x800)if self.efs else(self.flag_bits&~0x800)
def parts(path,encoding=None):
 with zipfile.ZipFile(path,metadata_encoding=encoding)as z:
  assert z.testzip()is None;return{v.filename:z.read(v)for v in z.infolist()}
def write(path,data,compression=zipfile.ZIP_DEFLATED,mixed=False,extra=None,extra_row=None):
 with zipfile.ZipFile(path,'x',compression=compression)as z:
  for i,(name,raw)in enumerate(data.items()):
   cls=zipfile.ZipInfo if mixed and i%2 else LegacyInfo;info=cls(name,(2026,11,5,0,0,0));info.compress_type=compression
   if extra is not None and name=='中文资料/乗/备注.txt':info.extra=extra
   z.writestr(info,raw)
  if extra_row:z.writestr(*extra_row)
def refusal(label,src,options=True):
 target=w/f'refused-{label}.ofd'
 for exists in [False,True]:
  if exists:target.write_bytes(b'preserved-target')
  run(['repack-ofd',src,target,*(['--legacy-entry-names','gbk']if options else[])],1);assert target.read_bytes()==b'preserved-target'if exists else not target.exists()
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;ds=[abs(a-b)for a,b in zip(aa.convert('RGBA').tobytes(),bb.convert('RGBA').tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0)
 report['pairs'].append(row);assert row['differentChannels']==0,row
def verify_attachments(pdf):
 assert list(pdf.attachments)==['0001-附件资料.txt']and pdf.attachments['0001-附件资料.txt'][0]=='项目附件中文内容'.encode()
 spec=pdf.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'][1].get_object();assert spec['/Desc']=='附件资料.txt';assert E.fromstring(spec['/OfdAttachment']['/XML']).get('Name')=='附件资料.txt'
try:
 control=a.assets/'legacy-utf8-control.ofd';data=parts(control);old=a.assets/'legacy-gbk.ofd';assert parts(old,'gbk')==data
 write(w/'python-gbk.ofd',data,zipfile.ZIP_STORED);write(w/'python-mixed.ofd',data,mixed=True)
 for label,source in [('csharp',old),('python',w/'python-gbk.ofd'),('mixed',w/'python-mixed.ofd')]:
  before=hashlib.sha256(source.read_bytes()).hexdigest();assert parts(source,'gbk')==data;output=w/f'{label}-normalized.ofd';info=json.loads(run(['repack-ofd',source,output,'--legacy-entry-names','gbk']).stdout);assert info['LegacyEntryNameEncoding']=='GBK'and info['allPayloadsChecked']and not info['packageDirectoriesExtracted'];assert parts(output)==data
  with zipfile.ZipFile(output)as z:assert all(v.flag_bits&0x800 for v in z.infolist()if any(ord(c)>127 for c in v.filename))
  assert before==hashlib.sha256(source.read_bytes()).hexdigest();report['archives'].append(dict(label=label,sourceSHA256=before,parts=len(data),uncompressedBytes=sum(map(len,data.values())),allPayloadSHA256Matched=True,nonAsciiOutputEfs=True))
 default_report=run(['repack-ofd',control,w/'default-normalized.ofd']);expected_default=dict(scope='UNSIGNED_UNRESTRICTED_DECODED_PACKAGE_COPY',documents=1,allPayloadsChecked=True,decodedPartBytesPreserved=True,explicitEmptyDirectoriesPreserved=True,ZIPEncodingAndTimestampsPreserved=False,arbitraryOFDGraphValidated=False,cryptographicSignatureStatus='NOT_VERIFIED',packageDirectoriesExtracted=False);assert default_report.stdout==json.dumps(expected_default,separators=(',',':'))+'\n';report['defaultCliJsonContractBytesMatched']=True;run(['repack-ofd',control,w/'flagged-normalized.ofd','--legacy-entry-names','gbk']);assert(w/'default-normalized.ofd').read_bytes()==(w/'flagged-normalized.ofd').read_bytes()
 valid=w/'csharp-normalized.ofd';run(['verify-package',valid]);run(['inspect-directory',valid,'中文资料']);run(['export-part',valid,'中文资料/乗/备注.txt',w/'extra.txt']);assert(w/'extra.txt').read_bytes()==data['中文资料/乗/备注.txt'];attachments=json.loads(run(['inspect-attachments',valid]).stdout);attachment_id=attachments[0]['Metadata']['Id'];run(['extract-attachment',valid,attachment_id,w/'attachment.txt']);assert(w/'attachment.txt').read_bytes()=='项目附件中文内容'.encode()
 refusal('default-gbk',old,False)
 bad=BadInfo('bad');write(w/'bad-gbk.ofd',data,extra_row=(bad,b'x'));refusal('bad-gbk',w/'bad-gbk.ofd')
 bad=BadInfo('bad-utf8');bad.raw=b'\xc0\xaf';bad.efs=True;write(w/'bad-utf8.ofd',data,extra_row=(bad,b'x'));refusal('bad-utf8',w/'bad-utf8.ofd')
 write(w/'unicode-extra.ofd',data,extra=b'\x75\x70\x00\x00');refusal('unicode-extra',w/'unicode-extra.ofd')
 name='中文资料/乗/备注.txt';utf8=name.encode();extra=struct.pack('<HHBI',0x7075,5+len(utf8),1,zlib.crc32(name.encode('gbk')))+utf8;write(w/'local-unicode-extra.ofd',data,extra=extra)
 raw=bytearray((w/'local-unicode-extra.ofd').read_bytes());end=raw.rfind(b'PK\x05\x06');assert end>=0;at=struct.unpack_from('<I',raw,end+16)[0]
 while True:
  if at>=end:raise AssertionError('Missing central target')
  assert raw[at:at+4]==b'PK\x01\x02'
  n,e,c=struct.unpack_from('<HHH',raw,at+28)
  if raw[at+46:at+46+n]==name.encode('gbk'):raw[at+46+n:at+48+n]=b'\xfe\xca';break
  at+=46+n+e+c
 (w/'local-unicode-extra.ofd').write_bytes(raw);assert parts(w/'local-unicode-extra.ofd','gbk')==data;refusal('local-unicode-extra',w/'local-unicode-extra.ofd')
 duplicate=zipfile.ZipInfo('中文资料/乗/备注.txt');write(w/'collision.ofd',data,extra_row=(duplicate,b'duplicate'));refusal('collision',w/'collision.ofd')
 signed=dict(data);root=E.fromstring(signed['OFD.xml']);E.SubElement(root.find(q+'DocBody'),q+'Signatures').text='NeverRead.xml';signed['OFD.xml']=E.tostring(root,encoding='utf-8');write(w/'signed.ofd',signed);refusal('signed',w/'signed.ofd')
 protected=dict(data);protected['OFDEntries.xml']=b'<do-not-interpret/>';write(w/'protected.ofd',protected);refusal('protected',w/'protected.ofd')
 # CRC failure in an unreferenced part must also prevent normalization publication.
 write(w/'bad-crc.ofd',data,zipfile.ZIP_STORED)
 with zipfile.ZipFile(w/'bad-crc.ofd',metadata_encoding='gbk')as z:off=z.getinfo('中文资料/乗/备注.txt').header_offset
 raw=bytearray((w/'bad-crc.ofd').read_bytes());n,e=struct.unpack_from('<HH',raw,off+26);raw[off+30+n+e]^=1;(w/'bad-crc.ofd').write_bytes(raw);refusal('bad-crc',w/'bad-crc.ofd')
 edit=dict(modificationDate='2026-11-05',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]);(w/'edit.json').write_text(json.dumps(edit)+'\n')
 for kind,src in [('actual',valid),('control',control)]:
  run(['edit-ofd',w/'edit.json',w/f'edit-{kind}.ofd',src]);run(['convert-pdf',w/f'edit-{kind}.ofd',w/f'edit-{kind}.pdf','--embed-attachments']);pdf=PdfReader(w/f'edit-{kind}.pdf',strict=True);assert len(pdf.pages)==2 and all('中文表单'in''.join(page.extract_text().split())for page in pdf.pages);verify_attachments(pdf)
  for page,ww,hh in [(1,160,120),(2,120,160)]:
   run(['render',w/f'edit-{kind}.ofd',page,ww,hh,w/f'{kind}-{page}-native.png']);v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(ww),'-scale-to-y',str(hh),str(w/f'edit-{kind}.pdf'),str(w/f'{kind}-{page}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  for backend in ['native','cairo']:pair(w/f'actual-{page}-{backend}.png',w/f'control-{page}-{backend}.png',f'Chinese GBK normalized edited page{page} {backend}')
 # Existing independent-document attachment collisions still reject. Explicit same-source page
 # selection copies its attachment once, retaining all three page occurrences.
 refusal_target=w/'merge-collision.ofd';run(['merge-ofd',refusal_target,valid,w/'edit-actual.ofd'],1);assert not refusal_target.exists()
 (w/'merge.json').write_text(json.dumps(dict(selections=[dict(source=1,pages=[1,2,1])]))+'\n');run(['merge-pages',w/'merge.json',w/'merged.ofd',w/'edit-actual.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--embed-attachments']);merged=PdfReader(w/'merged.pdf',strict=True);assert len(merged.pages)==3 and all('中文表单'in''.join(pg.extract_text().split())for pg in merged.pages);verify_attachments(merged)
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,strictControlsPassed=True,acceptancePassed=True,scope='Explicit unflagged two-byte GBK/CP936 path import, EFS UTF8 precedence, whole payload integrity and guarded unsigned unrestricted UTF8 repack. Not auto detection, arbitrary ZIP/OFD validation, cryptographic verification, extraction, broad encoding or platform parity. Old strict visual failures inherited unchanged.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],cliCalls=len(report['calls']),archiveControls=len(report['archives']),zeroPixelControls=len(report['pairs']))));raise SystemExit(0 if report.get('acceptancePassed',False)else 1)
