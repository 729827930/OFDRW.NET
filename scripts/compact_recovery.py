#!/usr/bin/env python3
"""Content-deduplicated recovery evidence. Hash integrity is not authentication.

Preserves every logical path/byte. Same32768 unique-object and2GiB byte caps;
logical aliases use the already-existing50000-reference cap. Frozen v1 input
and its legacy ZIP containers remain independently checked, not rewritten.
No network, SDK, deletion or input normalization. Linux metadata scope only.
"""
from pathlib import Path
import argparse,hashlib,json,os,shutil,stat,tempfile,zipfile
import flat_recovery_v1 as old
rc=old.rc;M=rc.M;MAX_LOGICAL=50000;MAX_INDEX=16*M

def read_metadata(path,limit=MAX_INDEX):
 rc.require(path.is_file()and not path.is_symlink()and path.resolve(strict=True)==path,'Unsafe metadata')
 rc.require(path.stat().st_size<=limit,'Metadata byte budget')
 with path.open('rb')as f:data=f.read(limit+1)
 rc.require(len(data)<=limit,'Growing metadata')
 return json.loads(data,object_pairs_hook=rc.no_duplicates,parse_constant=lambda _:(_ for _ in()).throw(rc.RecoveryError('Nonfinite metadata')))
def checked(store,ref,limit=512*M):
 rc.ref(ref,limit);path=rc.file_path(store,ref['path']);rc.require(path.stat().st_size==ref['bytes']and rc.digest_file(path)==ref['sha256'],'Missing/corrupt component: '+ref['path']);return path

def descriptor(store,path):return read_metadata(checked(store,path,2*M),2*M)
def collect_bases(value,registry,depth=0):
 rc.require(depth<=16,"Reference nesting budget")
 if isinstance(value,dict):
  if 'archive'in value:
   name=value['archive'];rc.require(type(name)is str and name in registry,'Omitted reference archive');entry=value.get('entry');rc.relative(entry);rc.integer(value.get('bytes'),64*M);rc.digest(value.get('sha256'));actual=registry[name][entry];rc.require(actual=={k:value[k]for k in ['bytes','sha256']},'Conflicting reference base')
  for v in value.values():collect_bases(v,registry,depth+1)
 elif isinstance(value,list):
  rc.require(len(value)<=MAX_LOGICAL,'Reference node budget')
  for v in value:collect_bases(v,registry,depth+1)

def archive_precharge(store,refs,unique=False):
 count=raw=0;paths=set()
 for ref in refs:
  p=checked(store,ref);rc.require(ref['path']not in paths,'Duplicate archive');paths.add(ref['path']);count+=rc.preflight_zip(p)
  if unique:rc.require(count<=rc.MAX_ENTRIES,'Aggregate object count before archive materialization')
 actual_count=0
 for ref in refs:
  with zipfile.ZipFile(checked(store,ref))as z:
   rc.require(len(z.infolist())==rc.preflight_zip(checked(store,ref)),'Directory count mismatch before data reads');actual_count+=len(z.infolist())
   if unique:rc.require(actual_count<=rc.MAX_ENTRIES,'Actual aggregate object count before decompression')
   for info in z.infolist():rc.integer(info.file_size,64*M);raw+=info.file_size;rc.require(raw<=rc.MAX_UNPACKED,'Aggregate declared archive bytes before decompression')
 return count,raw

def parent_identity(path):
 rc.require(path.is_dir()and not path.is_symlink()and path.resolve(strict=True)==path,'Unsafe parent directory');s=path.stat();return(s.st_dev,s.st_ino)

def validate(store,m):
 store=Path(store).resolve(strict=True);rc.keys(m,'schema kind source base index objects legacy logicalFiles logicalBytes logicalInventorySHA256 uniqueObjects uniqueBytes')
 rc.integer(m['logicalFiles'],MAX_LOGICAL);rc.integer(m['uniqueObjects'],rc.MAX_ENTRIES);rc.integer(m['logicalBytes'],rc.MAX_UNPACKED);rc.integer(m['uniqueBytes'],rc.MAX_UNPACKED)
 rc.require(type(m['schema'])is int and m['schema']==2 and m['kind']=='content-addressed-evidence','Unknown compact schema');rc.source_meta(m['source']);checked(store,m['source']['file'],64*M)
 base=descriptor(store,m['base']);rc.keys(base,'schema source evidenceArchives extraArchives evidenceEntries evidenceBytes evidenceInventorySHA256')
 rc.require(type(m['objects'])is list and m['objects']and type(m['legacy'])is list,'Archive lists');all_old=base['evidenceArchives']+base['extraArchives'];registry={r['path']:r for r in all_old}
 for r in m['legacy']:
  rc.require(r['path']not in registry,'Duplicate legacy archive');registry[r['path']]=r
 rc.require(len(registry)+len(m['objects'])<=128,'Total archive dependency budget')
 archive_precharge(store,list(registry.values()));archive_precharge(store,m['objects'],True);base_index=old.validate(store,base)
 objects={};object_refs={};raw=0;legacy_physical={}
 for name,r in registry.items():legacy_physical[name]=rc.zip_index(checked(store,r))[0]
 for r in m['objects']:
  rc.require(r['path']not in registry and r['path']not in object_refs,'Duplicate object archive');p=checked(store,r);entries,expanded=rc.zip_index(p);raw+=expanded
  for name,e in entries.items():
   rc.require(name=='objects/'+e['sha256'],'Noncanonical object name/digest');rc.require(e['sha256']not in objects,'Duplicate unique object');objects[e['sha256']]={**e,'archive':r['path'],'entry':name}
  object_refs[r['path']]=r;legacy_physical[r['path']]=entries;rc.require(len(objects)<=rc.MAX_ENTRIES and raw<=rc.MAX_UNPACKED,'Unique object count/bytes cap')
 rows=read_metadata(checked(store,m['index'],MAX_INDEX));rc.require(type(rows)is list and len(rows)<=MAX_LOGICAL,'Logical reference count');index={};total=0;used=set()
 for row in rows:
  rc.keys(row,'path bytes sha256');rc.relative(row['path']);rc.integer(row['bytes'],64*M);rc.digest(row['sha256']);rc.require(row['path']not in index,'Duplicate logical name');obj=objects.get(row['sha256']);rc.require(obj is not None and row['bytes']==obj['bytes'],'Missing/conflicting object');index[row['path']]={k:row[k]for k in ['bytes','sha256']};used.add(row['sha256']);total+=row['bytes'];rc.require(total<=rc.MAX_UNPACKED,'Logical expanded byte cap')
 rc.path_closure(index);rc.require(used==set(objects),'Unreferenced object payload');rc.require(all(index.get(k)==v for k,v in base_index.items()),'Frozen evidence changed/omitted')
 rc.require(type(m['logicalFiles'])is int and len(index)==m['logicalFiles']and type(m['logicalBytes'])is int and total==m['logicalBytes'],'Logical totals');rc.require(old.inventory(index)==m['logicalInventorySHA256'],'Logical inventory digest')
 rc.require(type(m['uniqueObjects'])is int and len(objects)==m['uniqueObjects']and type(m['uniqueBytes'])is int and raw==m['uniqueBytes'],'Unique totals')
 with ObjectReader(store,object_refs,objects)as reader:
  for n,e in index.items():
   if n.endswith('/reference-manifest.json'):
    rc.require(e['bytes']<=MAX_INDEX,'Reference manifest bytes');v=json.loads(reader.read(e['sha256']),object_pairs_hook=rc.no_duplicates);rc.require(type(v)is dict and type(v.get('schema'))is int and v['schema']in[1,2]and type(v.get('archives'))is list and type(v.get('files'))is list and len(v['files'])<=MAX_LOGICAL and len(v['archives'])<=128,'Reference manifest shape')
    for declared in v['archives']:rc.ref(declared,512*M);rc.require(({**registry,**object_refs}).get(declared['path'])==declared,'Missing/conflicting available reference')
    collect_bases(v['files'],legacy_physical)
 return index,objects,object_refs

class ObjectReader:
 def __init__(self,store,refs,objects):self.store=store;self.refs=refs;self.objects=objects;self.opened={}
 def read(self,digest):
  e=self.objects[digest];name=e['archive']
  if name not in self.opened:self.opened[name]=zipfile.ZipFile(checked(self.store,self.refs[name]))
  with self.opened[name].open(e['entry'])as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and not f.read(1),'Growing object')
  rc.require(hashlib.sha256(data).hexdigest()==digest,'Object digest differs');return data
 def __enter__(self):return self
 def __exit__(self,*args):
  for z in self.opened.values():z.close()
  for r in self.refs.values():checked(self.store,r)

def build(store,base_ref,out_dir,source=None):
 store=Path(store).resolve(strict=True);out_dir=Path(out_dir).absolute();rc.require(out_dir.is_relative_to(store)and not out_dir.exists()and not out_dir.is_symlink()and out_dir.parent.resolve(strict=True)==out_dir.parent,'Exclusive store-relative output directory');parent_id=parent_identity(out_dir.parent);base=descriptor(store,base_ref);selected=base['source'] if source is None else source;rc.source_meta(selected);checked(store,selected['file'],64*M);rc.keys(base,'schema source evidenceArchives extraArchives evidenceEntries evidenceBytes evidenceInventorySHA256');rc.require(type(base['evidenceArchives'])is list and type(base['extraArchives'])is list and len(base['evidenceArchives'])+len(base['extraArchives'])<=128,'Base archive count');archive_precharge(store,base['evidenceArchives']+base['extraArchives']);index=old.validate(store,base);rows=[dict(path=n,**e)for n,e in sorted(index.items())];payload=(json.dumps(rows,separators=(',',':'),ensure_ascii=False)+'\n').encode();rc.require(len(payload)<=MAX_INDEX,'Logical metadata budget before build output');unique_sizes={e['sha256']:e['bytes']for e in index.values()};archive_bound=min(512*M,sum(unique_sizes.values())+sum(e//16000*8+256 for e in unique_sizes.values()));metadata_bound=min(MAX_INDEX,sum(len(n.encode())+192 for n in index));rc.require(shutil.disk_usage(out_dir.parent).free>128*M+archive_bound+metadata_bound+16*M,'Build peak/reserve budget');rc.require(parent_identity(out_dir.parent)==parent_id,'Build parent changed during preflight');out_dir.mkdir();path=out_dir/'objects.zip';seen={};rows=[];raw=0;opened={}
 try:
  with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED,compresslevel=9)as target:
   for ref in base['evidenceArchives']:
    p=checked(store,ref);z=zipfile.ZipFile(p);opened[ref['path']]=z
    for info in z.infolist():
     e=index[info.filename]
     with z.open(info)as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and not f.read(1)and hashlib.sha256(data).hexdigest()==e['sha256'],'Original bytes/CRC changed')
     rows.append(dict(path=info.filename,**e));key=e['sha256']
     if key in seen:
      old_zip,old_entry=seen[key]
      with opened[old_zip].open(old_entry)as f:rc.require(f.read(e['bytes']+1)==data,'Digest collision or duplicate bytes differ')
     else:
      rc.require(len(seen)<rc.MAX_ENTRIES and raw+len(data)<=rc.MAX_UNPACKED,'Unique content budget');zi=zipfile.ZipInfo('objects/'+key,date_time=(2026,1,1,0,0,0));zi.compress_type=zipfile.ZIP_DEFLATED;target.writestr(zi,data,compresslevel=9);seen[key]=(ref['path'],info.filename);raw+=len(data)
     rc.require(target.fp.tell()<496*M and shutil.disk_usage(out_dir).free>128*M,'Compressed object/reserve cap')
 finally:
  for z in opened.values():z.close()
 for ref in base['evidenceArchives']:checked(store,ref)
 rows.sort(key=lambda e:e['path']);mapping=out_dir/'logical-index.json';payload=(json.dumps(rows,separators=(',',':'),ensure_ascii=False)+'\n').encode();rc.require(len(payload)<=MAX_INDEX,'Logical metadata budget');mapping.write_bytes(payload)
 m=dict(schema=2,kind='content-addressed-evidence',source=selected,base=base_ref,index=old.reference(store,mapping),objects=[old.reference(store,path)],legacy=[],logicalFiles=len(rows),logicalBytes=sum(e['bytes']for e in rows),logicalInventorySHA256=old.inventory(index),uniqueObjects=len(seen),uniqueBytes=raw);validate(store,m);out=out_dir/'manifest.json';out.write_text(json.dumps(m,indent=2)+'\n');return m

def append(store,m,inputs,out_dir,source=None):
 """Append immutable logical evidence; existing content is referenced, never copied again."""
 store=Path(store).resolve(strict=True);out_dir=Path(out_dir).absolute();rc.require(out_dir.is_relative_to(store)and not out_dir.exists()and not out_dir.is_symlink(),'Exclusive append destination');parent_id=parent_identity(out_dir.parent);selected=m['source'] if source is None else source;rc.source_meta(selected);checked(store,selected['file'],64*M)
 index,objects,object_refs=validate(store,m);rc.require(type(inputs)is list and inputs,'Explicit append archives required');archive_precharge(store,inputs);base=descriptor(store,m['base']);old_archives={r['path']for r in base['evidenceArchives']+base['extraArchives']+m['legacy']+m['objects']};added={};novel={};raw=0
 for ref in inputs:
  rc.require(ref['path']not in old_archives,'Append archive already exists in closure');part,_=rc.zip_index(checked(store,ref));rc.require(not set(part)&(set(index)|set(added)),'Append cannot overwrite logical evidence');added.update(part)
  for e in part.values():
   if e['sha256']not in objects and e['sha256']not in novel:novel[e['sha256']]=e;raw+=e['bytes']
 rc.require(len(index)+len(added)<=MAX_LOGICAL and m['logicalBytes']+sum(e['bytes']for e in added.values())<=rc.MAX_UNPACKED,'Append logical budgets');rc.require(len(objects)+len(novel)<=rc.MAX_ENTRIES and m['uniqueBytes']+raw<=rc.MAX_UNPACKED,'Append unique budgets');rc.require(len(old_archives)+len(inputs)+(1 if novel else 0)<=128,'Append archive closure budget')
 combined={**index,**added};rc.path_closure(combined);rows=[dict(path=n,**e)for n,e in sorted(combined.items())];raw_index=(json.dumps(rows,separators=(',',':'),ensure_ascii=False)+'\n').encode();rc.require(len(raw_index)<=MAX_INDEX,'Append metadata bytes before output');metadata_bound=min(MAX_INDEX,sum(len(n.encode())+192 for n in combined));archive_bound=min(512*M,raw+sum(e['bytes']//16000*8+256 for e in novel.values()));rc.require(shutil.disk_usage(out_dir.parent).free>128*M+16*M+metadata_bound+archive_bound,'Append reserve precharge');rc.require(parent_identity(out_dir.parent)==parent_id,'Append parent changed');out_dir.mkdir();new_objects=[];written=set();target=None
 try:
  if novel:target=zipfile.ZipFile(out_dir/'objects.zip','x',zipfile.ZIP_DEFLATED,compresslevel=9)
  with ObjectReader(store,object_refs,objects)as reader:
   for ref in inputs:
    with zipfile.ZipFile(checked(store,ref))as z:
     for info in z.infolist():
      e=added[info.filename]
      with z.open(info)as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and not f.read(1)and hashlib.sha256(data).hexdigest()==e['sha256'],'Append member changed')
      if e['sha256']in objects:rc.require(reader.read(e['sha256'])==data,'Existing content differs despite digest')
      elif e['sha256']not in written:
       zi=zipfile.ZipInfo('objects/'+e['sha256'],date_time=(2026,1,1,0,0,0));zi.compress_type=zipfile.ZIP_DEFLATED;target.writestr(zi,data,compresslevel=9);written.add(e['sha256']);rc.require(target.fp.tell()<496*M and shutil.disk_usage(out_dir).free>128*M,'Append encoded/reserve cap')
 finally:
  if target is not None:target.close()
 for ref in inputs:checked(store,ref)
 if novel:new_objects=[old.reference(store,out_dir/'objects.zip')]
 rows=[dict(path=n,**e)for n,e in sorted(combined.items())];raw_index=(json.dumps(rows,separators=(',',':'),ensure_ascii=False)+'\n').encode();rc.require(len(raw_index)<=MAX_INDEX,'Append metadata bytes');mapping=out_dir/'logical-index.json';mapping.write_bytes(raw_index)
 result=dict(m,source=selected,index=old.reference(store,mapping),objects=m['objects']+new_objects,legacy=m['legacy']+inputs,logicalFiles=len(combined),logicalBytes=sum(e['bytes']for e in combined.values()),logicalInventorySHA256=old.inventory(combined),uniqueObjects=len(objects)+len(novel),uniqueBytes=m['uniqueBytes']+raw);validate(store,result);(out_dir/'manifest.json').write_text(json.dumps(result,indent=2)+'\n');return result

def restore(store,m,output):
 store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.require(not output.exists()and not output.is_symlink()and output.parent.resolve(strict=True)==output.parent,'Exclusive safe restore');parent_id=parent_identity(output.parent);index,objects,archives=validate(store,m);dirs=set()
 for n in index:
  for parent in Path(n).parents:
   if str(parent)!='.':dirs.add(str(parent));rc.require(len(dirs)<=65536,'Evidence directory count budget')
 allocation=sum((e['bytes']+4095)//4096*4096 for e in index.values())+len(dirs)*4096;required=allocation+656*M;rc.require(shutil.disk_usage(output.parent).free>required,'Restore peak/reserve precharge');source=m['source'];bundle=checked(store,source['file'],64*M)
 with tempfile.TemporaryDirectory(prefix='.compact-source-check-',dir=output.parent)as tmp:
  project=Path(tmp)/'project';rc.git(['clone','--no-local','--no-hardlinks','--no-recurse-submodules','--no-checkout',bundle,project]);rc.git(['checkout','--detach',source['commit']],project);rc.git(['fsck','--full'],project);count,source_bytes=old.source_check(project,source);checked(store,source['file'],64*M);rc.require(not output.exists()and not output.is_symlink()and parent_identity(output.parent)==parent_id,'Output/parent changed during preflight');output.mkdir();project.rename(output/'project')
 evidence=output/'project/artifacts/samples';evidence.mkdir(parents=True)
 with ObjectReader(store,archives,objects)as reader:
  for n,e in index.items():
   target=evidence/rc.relative(n);target.parent.mkdir(parents=True,exist_ok=True);data=reader.read(e['sha256'])
   with target.open('xb')as f:f.write(data)
   rc.require(target.stat().st_size==e['bytes']and rc.digest_file(target)==e['sha256'],'Materialized evidence differs');rc.require(shutil.disk_usage(output).free>128*M,'Persistent reserve crossed')
 actual={p.relative_to(evidence).as_posix():dict(bytes=p.stat().st_size,sha256=rc.digest_file(p))for p in evidence.rglob('*')if p.is_file()};rc.require(actual==index,'Missing/extra materialized evidence');validate(store,m)
 report=dict(integrityVerified=True,runtimeRegressionExecuted=False,method='Content-deduplicated objects with byte-exact logical aliases; frozen legacy closure independently verified',commit=source['commit'],tree=source['tree'],trackedFiles=count,sourceBytes=source_bytes,evidenceEntries=len(index),evidenceBytes=m['logicalBytes'],evidenceInventorySHA256=old.inventory(index),uniqueObjects=len(objects),uniqueBytes=m['uniqueBytes'],objectCap=rc.MAX_ENTRIES,logicalAliasCap=MAX_LOGICAL,baselineEvidenceEntries=rc.preflight_zip(checked(store,descriptor(store,m['base'])['evidenceArchives'][0])),allSourceBlobsAndPhysicalEvidenceActuallyRehashed=True,allHandlesClosed=True,persistentRecoveryPeakBudgetBytes=required,output=str(output),SDKInvoked=False)
 (output/'restore-report.json').write_text(json.dumps(report,indent=2)+'\n');return report

def main():
 p=argparse.ArgumentParser();p.add_argument('--store',required=True,type=Path);sub=p.add_subparsers(dest='action',required=True);b=sub.add_parser('build');b.add_argument('--base',required=True,type=Path);b.add_argument('--directory',required=True,type=Path);b.add_argument('--source',type=Path);v=sub.add_parser('validate');v.add_argument('--manifest',required=True,type=Path);v=sub.add_parser('restore');v.add_argument('--manifest',required=True,type=Path);v.add_argument('--output',required=True,type=Path);v=sub.add_parser('append');v.add_argument('--manifest',required=True,type=Path);v.add_argument('--archives',required=True,type=Path);v.add_argument('--directory',required=True,type=Path);v.add_argument('--source',type=Path);a=p.parse_args();store=a.store.resolve(strict=True)
 if a.action=='build':m=build(store,old.reference(store,a.base.resolve(strict=True)),a.directory,read_metadata(a.source.resolve(strict=True),2*M)if a.source else None);print(json.dumps(dict(passed=True,logicalFiles=m['logicalFiles'],uniqueObjects=m['uniqueObjects'],logicalBytes=m['logicalBytes'],uniqueBytes=m['uniqueBytes'],archiveBytes=m['objects'][0]['bytes'])))
 elif a.action=='append':
  m=append(store,read_metadata(a.manifest.resolve(strict=True),2*M),read_metadata(a.archives.resolve(strict=True),2*M),a.directory,read_metadata(a.source.resolve(strict=True),2*M)if a.source else None);print(json.dumps(dict(passed=True,logicalFiles=m['logicalFiles'],uniqueObjects=m['uniqueObjects'])))
 else:
  m=read_metadata(a.manifest.resolve(strict=True),2*M)
  if a.action=='restore':print(json.dumps(restore(store,m,a.output)))
  else:index,objects,_=validate(store,m);print(json.dumps(dict(passed=True,logicalFiles=len(index),uniqueObjects=len(objects),noOutputCreated=True)))
if __name__=='__main__':
 if not __debug__:raise RuntimeError('Optimized recovery verification forbidden')
 try:main()
 except (rc.RecoveryError,OSError,ValueError,KeyError,TypeError,RecursionError,zipfile.BadZipFile)as error:
  import sys
  print('Recovery failed: '+str(error),file=sys.stderr);raise SystemExit(1)
