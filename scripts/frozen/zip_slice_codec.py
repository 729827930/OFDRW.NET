#!/usr/bin/env python3
"""Storage-only original-byte slices; never decodes or rewrites inner OFD/XML.
No recursive file recipes: every base is a real immutable outer-ZIP member.
Uses the unchanged committed whole-reference reader for all archive integrity.
"""
from pathlib import Path
import hashlib,io,os,stat,struct,sys,zipfile,shutil
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'scripts'));import recovery_chain as rc;import recovery_references as refs
MAX_READ_WORK=512*rc.M

def spans(data):
 if len(data)>16*rc.M or not data.startswith(b'PK\x03\x04'):return []
 tail=data[-65557:];at=tail.rfind(b'PK\x05\x06')
 if at<0 or len(tail)-at<22:return []
 _,disk,cd_disk,on_disk,count,size,cd_at,comment=struct.unpack_from('<4s4H2LH',tail,at)
 if disk or cd_disk or count!=on_disk or count>4096 or size>rc.M or at+22+comment!=len(tail)or cd_at+size!=len(data)-len(tail)+at:return []
 try:
  with zipfile.ZipFile(io.BytesIO(data))as z:
   if len(z.infolist())!=count:return []
   out=[]
   for i in z.infolist():
    offset=i.header_offset
    if offset<0 or offset+30>cd_at or data[offset:offset+4]!=b'PK\x03\x04':return []
    n,e=struct.unpack_from('<HH',data,offset+26);start=offset+30+n+e;end=start+i.compress_size
    if not 0<=start<=end<=cd_at:return []
    if i.compress_size>=4096:out.append((start,end))
   out.sort()
   if any(a[1]>b[0]for a,b in zip(out,out[1:])):return []
   return out
 except (ValueError,zipfile.BadZipFile,EOFError,struct.error):return []

def base_ref(e):return {k:e[k]for k in ['archive','entry','bytes','sha256']}
def segment(base,offset,data):return {'base':dict(base),'offset':offset,'bytes':len(data),'sha256':refs.sha(data)}
def recipe(data,lookup,literal):
 matches=[]
 for start,end in spans(data):
  chunk=data[start:end];old=lookup.get((len(chunk),refs.sha(chunk)))
  if old is not None:matches.append((start,end,old))
 if not matches:return None
 pieces=[];cursor=0
 for start,end,old in matches:
  if start>cursor:
   raw=data[cursor:start];pieces.append(segment(literal(raw),0,raw))
  pieces.append(dict(old));cursor=end
 if cursor<len(data):raw=data[cursor:];pieces.append(segment(literal(raw),0,raw))
 return pieces

def validate(manifest):
 rc.keys(manifest,'schema roots files archives');rc.require(type(manifest['files'])is list and len(manifest['files'])<=50000,'File count budget');rc.require(type(manifest['schema'])is int and manifest['schema']==2,'Expected slice manifest2');whole=[];pieces=0;read_work=0
 for e in manifest['files']:
  if 'segments'in e:
   rc.keys(e,'root path bytes sha256 mode mtimeNS segments');s=e['segments'];rc.require(type(s)is list and 0<len(s)<=2048,'Slice count budget');total=0
   for p in s:
    rc.keys(p,'base offset bytes sha256');base=p['base'];rc.keys(base,'archive entry bytes sha256');rc.relative(base['archive']);rc.relative(base['entry']);rc.integer(base['bytes'],128*rc.M);rc.digest(base['sha256']);rc.integer(p['offset'],base['bytes']);rc.integer(p['bytes'],base['bytes']);rc.require(p['bytes']>0 and p['offset']+p['bytes']<=base['bytes'],'Slice extent invalid');rc.digest(p['sha256']);total+=p['bytes'];read_work+=p['base']['bytes'];pieces+=1;rc.require(pieces<=50000,'Aggregate slice budget')
   rc.require(total==e['bytes'],'Slice sum differs from original file');whole.append(dict({k:v for k,v in e.items()if k!='segments'},archive='placeholder.zip',entry='placeholder'))
  else:whole.append(e);read_work+=e['bytes']
 rc.require(2*read_work<=MAX_READ_WORK,'Two-pass declared base read/decompression work budget')
 return refs.validate_manifest(dict(manifest,schema=1,files=whole))

def read(reader,e,state):
 if 'segments'not in e:
  state['bytes']+=e['bytes'];rc.require(state['bytes']<=MAX_READ_WORK,'Actual base read work budget');return reader.read(e)
 data=[]
 for p in e['segments']:
  state['bytes']+=p['base']['bytes'];rc.require(state['bytes']<=MAX_READ_WORK,'Actual base read work budget');raw=reader.read(p['base']);chunk=raw[p['offset']:p['offset']+p['bytes']];rc.require(len(chunk)==p['bytes']and refs.sha(chunk)==p['sha256'],'Slice original bytes differ');data.append(chunk)
 value=b''.join(data);rc.require(len(value)==e['bytes']and refs.sha(value)==e['sha256'],'Concatenated original file differs');return value

def restore(store,manifest,destination):
 total=validate(manifest);destination=Path(destination).absolute();rc.require(not destination.exists()and not destination.is_symlink()and destination.parent.is_dir()and destination.parent.resolve(strict=True)==destination.parent,'Exclusive safe fresh destination required')
 directories={'.'};allocated=0
 for e in manifest['files']:
  allocated+=((e['bytes']+4095)//4096)*4096;path=Path(e['root'])/e['path'];directories.update(str(p)for p in path.parents)
 allocated+=4096*len(directories);rc.require(shutil.disk_usage(destination.parent).free>allocated+128*rc.M,'Full output allocation and128MiB reserve precharge');state={'bytes':0}
 with refs.Reader(store,manifest['archives'])as reader:
  for name in reader.archives:reader.archive(name)
  for e in manifest['files']:read(reader,e,state)
  destination.mkdir()
  for e in manifest['files']:
   data=read(reader,e,state);target=destination/e['root']/rc.relative(e['path']);target.parent.mkdir(parents=True,exist_ok=True)
   with os.fdopen(os.open(target,os.O_WRONLY|os.O_CREAT|os.O_EXCL,e['mode']),'wb')as f:f.write(data)
   os.utime(target,ns=(e['mtimeNS'],e['mtimeNS']));s=target.lstat();rc.require(shutil.disk_usage(destination).free>128*rc.M,'Temporary128MiB reserve crossed');rc.require(stat.S_ISREG(s.st_mode)and s.st_size==e['bytes']and rc.digest_file(target)==e['sha256']and s.st_mtime_ns==e['mtimeNS']and stat.S_IMODE(s.st_mode)&0o700==e['mode']&0o700,'Actual original bytes/metadata differ')
 return {'passed':True,'filesActuallyRehydrated':len(manifest['files']),'rawBytes':total,'archivesVerified':len(manifest['archives']),'sliceFiles':sum('segments'in e for e in manifest['files']),'allOriginalBytesSizesSHA256CRCsVerified':True,'allOriginalMtimeAndOwnerRWXVerified':True,'allHandlesClosed':True,'innerFilesReencodedOrPatched':False,'actualBaseReadWorkBytes':state['bytes'],'baseReadWorkCapBytes':MAX_READ_WORK,'outputAllocationPrechargeBytes':allocated}
