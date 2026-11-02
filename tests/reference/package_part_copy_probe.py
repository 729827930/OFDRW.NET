"""Selected original bytes/CRC/SHA against Python ZIP, plus atomic refusal.
No browser, URI execution, XML reserialization or signature verification.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,zipfile,hashlib,zlib,struct,json,subprocess,os,time,io
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(os.environ,PATH='',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');calls=[];begun=time.monotonic();report=dict(passed=False,calls=calls,scope='selected raw ZIP bytes only; no XML/OFD validity, other-part or cryptographic verdict')
def run(args,expected=0):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);n=len(calls);(w/f'{n:03}.stdout').write_bytes(r.stdout);(w/f'{n:03}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.stderr[:500]);return r
def archive(path,method):
 payload=bytes(range(256))*1024+b'\0Chinese\xe4\xb8\xad\xe6\x96\x87'
 with zipfile.ZipFile(path,'w',compression=method)as z:
  for n,b in [('资源/raw.bin',payload),('empty',b''),('invalid.xml',b'<!DOCTYPE broken ['),('other',b'untouched')]:
   info=zipfile.ZipInfo(n,date_time=(1980,1,1,0,0,0));info.compress_type=method;z.writestr(info,b)
 return payload
def export(source,part,out,expected_bytes,flags=()):
 before=hashlib.sha256(source.read_bytes()).hexdigest();r=run(['export-part',source,part,out,*flags]);v=json.loads(r.stdout);assert out.read_bytes()==expected_bytes and v['Bytes']==len(expected_bytes)and v['Crc32']==f'{zlib.crc32(expected_bytes):08x}'and v['Sha256']==hashlib.sha256(expected_bytes).hexdigest()and v['cryptographicSignatureStatus']=='NOT_VERIFIED'and not v['xmlOrOFDConformanceChecked']and not v['otherEntriesVerified']and v['targetChosenByCallerNotMappedFromZIPName'];assert hashlib.sha256(source.read_bytes()).hexdigest()==before
try:
 for i,method in enumerate([zipfile.ZIP_STORED,zipfile.ZIP_DEFLATED]):
  source=w/f'input-{i}.zip';payload=archive(source,method);export(source,'/资源/./raw.bin',w/f'bytes-{i}.bin',payload,['--max-bytes',len(payload)]);export(source,'empty',w/f'empty-{i}',b'',['--max-bytes',0]);export(source,'invalid.xml',w/f'invalid-{i}.xml',b'<!DOCTYPE broken [')
  for part,flags in [('资源/raw.bin',['--max-bytes',len(payload)-1]),('../other',[]),('https://invalid/part',[]),('missing',[]),('other',['--max-bytes','-1']),('other',['--max-bytes','1','--max-bytes','2'])]:
   out=w/f'refused-{i}';run(['export-part',source,part,out,*flags],1);assert not out.exists()
  # Keep original corruption and forged DEFLATE prefix, not a new expected output.
  raw=bytearray(source.read_bytes());cd=raw.index(b'PK\x01\x02');name=struct.unpack_from('<H',raw,26)[0];extra=struct.unpack_from('<H',raw,28)[0];start=30+name+extra;compressed=struct.unpack_from('<I',raw,cd+20)[0]
  bad=raw[:];bad[start+3]^=1
  try:
   with zipfile.ZipFile(io.BytesIO(bad))as independent:independent.read('资源/raw.bin')
  except(zipfile.BadZipFile,zlib.error):pass
  else:raise AssertionError('Independent decoder did not confirm corrupt fixture')
  badfile=w/f'corrupt-{i}.zip';badfile.write_bytes(bad);out=w/f'corrupt-{i}.bin';run(['export-part',badfile,'资源/raw.bin',out],1);assert not out.exists()
  # Corrupt selected data does not license verification claims for another entry.
  export(badfile,'other',w/f'other-{i}',b'untouched')
  prefix=raw[:];short=len(payload)-1;crc=zlib.crc32(payload[:short]);struct.pack_into('<I',prefix,22,short);struct.pack_into('<I',prefix,cd+24,short);struct.pack_into('<I',prefix,14,crc);struct.pack_into('<I',prefix,cd+16,crc)
  if method==zipfile.ZIP_DEFLATED:assert zlib.decompress(prefix[start:start+compressed],-15)==payload
  else:assert prefix[start:start+compressed]==payload
  prefixfile=w/f'forged-prefix-{i}.zip';prefixfile.write_bytes(prefix);out=w/f'prefix-{i}.bin';run(['export-part',prefixfile,'资源/raw.bin',out],1);assert not out.exists()
  existing=w/f'existing-{i}';existing.write_bytes(b'keep');run(['export-part',source,'empty',existing],1);assert existing.read_bytes()==b'keep'
  missing=w/f'no-parent-{i}'/'out';run(['export-part',source,'other',missing],1);assert not missing.parent.exists()
 # Observe an actual concurrent destination creation after the API's initial check.
 raceinput=w/'race.zip'
 with zipfile.ZipFile(raceinput,'w',compression=zipfile.ZIP_DEFLATED)as z:z.writestr('large',bytes(8*1024*1024))
 assert not list(w.glob('.ofdrw-part-*.tmp'))
 target=w/'race-target.bin';args=['export-part',raceinput,'large',target];child=subprocess.Popen([str(exe),*map(str,args)],cwd=w/'clean',env=env,stdout=subprocess.PIPE,stderr=subprocess.PIPE);observed=False
 try:
  deadline=time.monotonic()+30
  while child.poll()is None and time.monotonic()<deadline:
   if list(w.glob('.ofdrw-part-*.tmp')):
    try:
     with target.open('xb')as peer:peer.write(b'peer');peer.flush();os.fsync(peer.fileno())
    except FileExistsError:break
    observed=True;break
   time.sleep(.001)
  out,err=child.communicate(timeout=120)
 finally:
  if child.poll()is None:child.kill();child.wait(timeout=30)
  for stream in[child.stdout,child.stderr]:
   if stream is not None:stream.close()
 (w/'race.stdout').write_bytes(out);(w/'race.stderr').write_bytes(err);calls.append(dict(args=list(map(str,args)),exitCode=child.returncode,expected=1,concurrentTargetCreationObserved=observed));assert observed and child.returncode==1 and target.read_bytes()==b'peer'and not list(w.glob('.ofdrw-part-*.tmp'))and b'Unhandled exception'not in err
 source=R/'samples/documents/composites/source.ofd';before=hashlib.sha256(source.read_bytes()).hexdigest()
 with zipfile.ZipFile(source)as z:
  names=[n for n in z.namelist()if n=='OFD.xml'or n.endswith(('.ttf','.otf','.png'))];assert len(names)>=3
  for i,name in enumerate(names):export(source,name,w/f'real-{i}.bin',z.read(name))
 assert hashlib.sha256(source.read_bytes()).hexdigest()==before and not list(w.glob('.ofdrw-part-*.tmp'))and not list((w/'clean').iterdir())
 report.update(passed=True,realChineseDocumentOriginalFontImageAndXMLBytes=True,sourceArchivesUnchanged=True,concurrentNoOverwriteRaceActuallyObserved=True,allRefusalsAtomic=True,opaqueInvalidXMLPreserved=True,selectedOnlyNotWholeIntegrity=True,browserCalls=0)
finally:report['elapsedSeconds']=time.monotonic()-begun;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
