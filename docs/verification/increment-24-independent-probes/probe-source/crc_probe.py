# SPDX-License-Identifier: MIT
from pathlib import Path
import zipfile,struct,zlib,binascii,json,os,subprocess,hashlib
root=Path('/workspace/OFDRW.NET');out=root/'artifacts/local-increment-24/independent/crc-before';out.mkdir(parents=True,exist_ok=True)
pub=root/'artifacts/local-increment-24/packaged-final/published';env=os.environ.copy();env['DOTNET_ROOT']='/workspace/.toolchains/dotnet';env['PATH']=str(out/'empty-path');(out/'empty-path').mkdir(exist_ok=True)
with zipfile.ZipFile(root/'artifacts/local-increment-24/independent/runtime/owned-source.ofd') as z:parts={n:z.read(n) for n in z.namelist()}
ns='http://www.ofdspec.org/2016';parts['Doc/Nested/List/Attachments.xml']=f'<ofd:Attachments xmlns:ofd="{ns}"><ofd:Attachment ID="crc" Name="owned.bin"><ofd:FileLoc>../data/payload.bin</ofd:FileLoc></ofd:Attachment></ofd:Attachments>'.encode();parts['Doc/Nested/data/payload.bin']=b'A'*1024
report=[]
for compression in (zipfile.ZIP_STORED,zipfile.ZIP_DEFLATED):
 label='stored' if compression==zipfile.ZIP_STORED else 'deflated';valid=out/(label+'-valid.ofd')
 with zipfile.ZipFile(valid,'w',compression=compression,compresslevel=6 if compression else None) as z:
  for n,data in parts.items():z.writestr(n,data)
 with zipfile.ZipFile(valid) as z:info=z.getinfo('Doc/Nested/data/payload.bin')
 raw=bytearray(valid.read_bytes());a,b=struct.unpack_from('<HH',raw,info.header_offset+26);offset=info.header_offset+30+a+b;changed=b'B'*1024
 if compression==zipfile.ZIP_STORED:encoded=changed
 else:
  c=zlib.compressobj(6,zlib.DEFLATED,-15);encoded=c.compress(changed)+c.flush()
 assert len(encoded)==info.compress_size,(len(encoded),info.compress_size)
 raw[offset:offset+len(encoded)]=encoded;bad=out/(label+'-stale-crc.ofd');bad.write_bytes(raw)
 try:
  with zipfile.ZipFile(bad) as z:z.read('Doc/Nested/data/payload.bin')
  independent='unexpectedly accepted'
 except zipfile.BadZipFile as e:independent=str(e)
 target=out/(label+'-export.bin');p=subprocess.run([str(pub/'Ofdrw.Cli'),'extract-attachment',str(bad),'crc',str(target)],cwd=out,env=env,text=True,capture_output=True)
 report.append({'kind':label,'invalidArchive':str(bad),'crcHeader':info.CRC,'actualChangedCRC':binascii.crc32(changed),'independentPythonZIP':independent,'CLIexit':p.returncode,'stdout':p.stdout,'stderr':p.stderr,'targetExists':target.exists(),'exportIsChangedBytes':target.exists() and target.read_bytes()==changed,'sameUncompressedLength':True,'sha256':hashlib.sha256(raw).hexdigest()})
(out/'crc-checks.json').write_text(json.dumps({'claim':'authored valid compressed streams with intentionally stale original payload CRC; no random bitflip ambiguity','results':report},indent=2)+'\n');print(json.dumps(report,indent=2))
