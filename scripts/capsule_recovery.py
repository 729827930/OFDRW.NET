#!/usr/bin/env python3
"""Explicit virtual adaptation of the project's frozen v1/v2 validators.

The frozen files remain unchanged. This adapter uses exact original ZIP views
from bounded providers, never absent-original filesystem fallback. It preserves
original directory/CRC/reference/slice closures and separate raw domains.
"""
from pathlib import Path
import argparse,hashlib,json,os,shutil,tempfile,zipfile,sys
from contextlib import ExitStack
import capsule_store as cap
import compact_recovery as c
import recovery_references as refs
from frozen import zip_slice_codec as slices
rc=c.rc;M=rc.M;MAX_LOGICAL=c.MAX_LOGICAL;MAX_INDEX=c.MAX_INDEX
# A new stricter aggregate metadata guard, not an increase of any original
# per-ZIP32768, unique32768, logical50000, raw-domain or archive128 cap.
MAX_PHYSICAL_INDEX_ENTRIES=65536+rc.MAX_ENTRIES
checked=c.checked;descriptor=c.descriptor;read_metadata=c.read_metadata

def virtual_index(resolver,r):
 rc.ref(r,512*M);rc.require(r['path']in resolver.originals and resolver.originals[r['path']]['file']==r,'Conflicting original index request')
 if not hasattr(resolver,'physical_indexes'):resolver.physical_indexes={};resolver.physical_index_entries=0
 if r['path']not in resolver.physical_indexes:
  with resolver.original(r)as view:
   count=rc.preflight_zip(view);rc.require(resolver.physical_index_entries+count<=MAX_PHYSICAL_INDEX_ENTRIES,'Aggregate physical index metadata guard before materialization');part=rc.zip_index(view)
  resolver.physical_indexes[r['path']]=part;resolver.physical_index_entries+=count
 return resolver.physical_indexes[r['path']]

def archive_precharge(resolver,refs,unique=False):
 paths=set();count=raw=0;counts={}
 for r in refs:
  rc.require(r['path']not in paths,'Duplicate archive');paths.add(r['path'])
  with resolver.original(r)as view:counts[r['path']]=rc.preflight_zip(view);count+=counts[r['path']]
  if unique:rc.require(count<=rc.MAX_ENTRIES,'Aggregate original object count')
 for r in refs:
  with resolver.original(r)as view,zipfile.ZipFile(view)as z:
   rc.require(len(z.infolist())==counts[r['path']],'Original directory actual/declared count mismatch')
   for i in z.infolist():rc.integer(i.file_size,64*M);raw+=i.file_size;rc.require(raw<=rc.MAX_UNPACKED,'Aggregate original declared raw domain')
 return count,raw

class ObjectReader:
 def __init__(self,resolver,refs,objects):self.resolver=resolver;self.refs=refs;self.objects=objects;self.opened={};self.views={}
 def read(self,digest):
  e=self.objects[digest];n=e['archive']
  if n not in self.opened:
   view=self.resolver.original(self.refs[n]);self.views[n]=view;self.opened[n]=zipfile.ZipFile(view)
  with self.opened[n].open(e['entry'])as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and not f.read(1),'Growing original object')
  rc.require(hashlib.sha256(data).hexdigest()==digest,'Original object digest');return data
 def __enter__(self):return self
 def __exit__(self,*args):
  for z in self.opened.values():z.close()
  for v in self.views.values():v.close()

def validate_flat(store,manifest,resolver):
    rc.keys(manifest,'schema source evidenceArchives extraArchives evidenceEntries evidenceBytes evidenceInventorySHA256')
    rc.require(type(manifest['schema'])is int and manifest['schema']==1,'Flat schema')
    source=manifest['source'];rc.source_meta(source)
    rc.require(isinstance(manifest['evidenceArchives'],list)and 0<len(manifest['evidenceArchives'])<=128,'Evidence archive count')
    rc.require(isinstance(manifest['extraArchives'],list),'Flat extras must be a list')
    all_refs=manifest['evidenceArchives']+manifest['extraArchives']
    rc.require(len(all_refs)<=128,'Flat closure count')
    registry={}
    for e in all_refs:
        rc.ref(e,512*M);rc.require(e['path']not in registry,'Duplicate flat archive');registry[e['path']]=e
    seen=set();index={};total=0;physical={};reference_manifests=[]
    for e in all_refs:
        rc.ref(e,512*M);rc.require(e['path']not in seen,'Duplicate flat archive');seen.add(e['path'])
        part,raw=virtual_index(resolver,e)
        physical[e['path']]=part
        # Reference manifests are physical evidence too: close their declared
        # and actual whole-file/raw-slice archive dependencies, not merely ZIPs.
        with resolver.original(e)as view,zipfile.ZipFile(view)as z:
            for name in part:
                if not name.endswith('/reference-manifest.json'):continue
                rc.require(part[name]['bytes']<=16*M,'Reference manifest byte budget')
                m=json.loads(z.read(name),object_pairs_hook=rc.no_duplicates)
                rc.require(isinstance(m,dict)and type(m.get('schema'))is int and m['schema']in[1,2]and isinstance(m.get('archives'),list)and isinstance(m.get('files'),list),'Reference manifest shape')
                rc.require(len(m['archives'])<=128 and len(m['files'])<=50000,'Reference closure budget')
                for declared in m['archives']:
                    rc.ref(declared,512*M)
                    rc.require(declared['path']in registry and registry[declared['path']]==declared,'Omitted/conflicting reference archive')
                reference_manifests.append(m)
        if e in manifest['evidenceArchives']:
            rc.require(not set(index)&set(part),'Evidence overwrite');index.update(part);total+=raw
            rc.require(len(index)<=rc.MAX_ENTRIES and total<=rc.MAX_UNPACKED,'Aggregate flat evidence budget')
    def check_refs(value,depth=0):
        rc.require(depth<=16,'Reference nesting budget')
        if isinstance(value,dict):
            if 'archive'in value:
                name=value['archive'];entry=value.get('entry','')
                rc.require(isinstance(name,str)and name in registry,'Missing whole/slice archive dependency');rc.relative(entry)
                rc.integer(value.get('bytes'),64*M);rc.digest(value.get('sha256'))
                actual=physical[name].get(entry)
                rc.require(actual is not None and value.get('bytes')==actual['bytes']and value.get('sha256')==actual['sha256'],'Missing/conflicting whole/slice base entry')
            for child in value.values():check_refs(child,depth+1)
        elif isinstance(value,list):
            rc.require(len(value)<=50000,'Reference node list budget')
            for child in value:check_refs(child,depth+1)
    for m in reference_manifests:check_refs(m['files'])
    rc.path_closure(index)
    rc.require(type(manifest['evidenceEntries'])is int and len(index)==manifest['evidenceEntries'],'Flat count')
    rc.require(type(manifest['evidenceBytes'])is int and total==manifest['evidenceBytes'],'Flat bytes')
    rc.require(c.old.inventory(index)==manifest['evidenceInventorySHA256'],'Flat inventory')
    b=rc.file_path(store,source['file']['path']);rc.require(b.stat().st_size==source['file']['bytes']and rc.digest_file(b)==source['file']['sha256'],'Source bundle missing/corrupt')
    return index

def validate_original(store,m,resolver):
 store=Path(store).resolve(strict=True);rc.keys(m,'schema kind source base index objects legacy logicalFiles logicalBytes logicalInventorySHA256 uniqueObjects uniqueBytes')
 rc.integer(m['logicalFiles'],MAX_LOGICAL);rc.integer(m['uniqueObjects'],rc.MAX_ENTRIES);rc.integer(m['logicalBytes'],rc.MAX_UNPACKED);rc.integer(m['uniqueBytes'],rc.MAX_UNPACKED)
 rc.require(type(m['schema'])is int and m['schema']==2 and m['kind']=='content-addressed-evidence','Unknown compact schema');rc.source_meta(m['source']);checked(store,m['source']['file'],64*M)
 base=descriptor(store,m['base']);rc.keys(base,'schema source evidenceArchives extraArchives evidenceEntries evidenceBytes evidenceInventorySHA256')
 rc.require(type(m['objects'])is list and m['objects']and type(m['legacy'])is list,'Archive lists');all_old=base['evidenceArchives']+base['extraArchives'];registry={r['path']:r for r in all_old}
 for r in m['legacy']:
  rc.require(r['path']not in registry,'Duplicate legacy archive');registry[r['path']]=r
 rc.require(len(registry)+len(m['objects'])<=128,'Total archive dependency budget')
 archive_precharge(resolver,list(registry.values()));archive_precharge(resolver,m['objects'],True);base_index=validate_flat(store,base,resolver)
 objects={};object_refs={};raw=0;legacy_physical={}
 for name,r in registry.items():legacy_physical[name]=virtual_index(resolver,r)[0]
 for r in m['objects']:
  rc.require(r['path']not in registry and r['path']not in object_refs,'Duplicate object archive');entries,expanded=virtual_index(resolver,r);raw+=expanded
  for name,e in entries.items():
   rc.require(name=='objects/'+e['sha256'],'Noncanonical object name/digest');rc.require(e['sha256']not in objects,'Duplicate unique object');objects[e['sha256']]={**e,'archive':r['path'],'entry':name}
  object_refs[r['path']]=r;legacy_physical[r['path']]=entries;rc.require(len(objects)<=rc.MAX_ENTRIES and raw<=rc.MAX_UNPACKED,'Unique object count/bytes cap')
 rows=read_metadata(checked(store,m['index'],MAX_INDEX));rc.require(type(rows)is list and len(rows)<=MAX_LOGICAL,'Logical reference count');index={};total=0;used=set()
 for row in rows:
  rc.keys(row,'path bytes sha256');rc.relative(row['path']);rc.integer(row['bytes'],64*M);rc.digest(row['sha256']);rc.require(row['path']not in index,'Duplicate logical name');obj=objects.get(row['sha256']);rc.require(obj is not None and row['bytes']==obj['bytes'],'Missing/conflicting object');index[row['path']]={k:row[k]for k in ['bytes','sha256']};used.add(row['sha256']);total+=row['bytes'];rc.require(total<=rc.MAX_UNPACKED,'Logical expanded byte cap')
 rc.path_closure(index);rc.require(used==set(objects),'Unreferenced object payload');rc.require(all(index.get(k)==v for k,v in base_index.items()),'Frozen evidence changed/omitted')
 rc.require(type(m['logicalFiles'])is int and len(index)==m['logicalFiles']and type(m['logicalBytes'])is int and total==m['logicalBytes'],'Logical totals');rc.require(c.old.inventory(index)==m['logicalInventorySHA256'],'Logical inventory digest')
 rc.require(type(m['uniqueObjects'])is int and len(objects)==m['uniqueObjects']and type(m['uniqueBytes'])is int and raw==m['uniqueBytes'],'Unique totals')
 with ObjectReader(resolver,object_refs,objects)as reader:
  for n,e in index.items():
   if n.endswith('/reference-manifest.json'):
    rc.require(e['bytes']<=MAX_INDEX,'Reference manifest bytes');v=json.loads(reader.read(e['sha256']),object_pairs_hook=rc.no_duplicates);rc.require(type(v)is dict and type(v.get('schema'))is int and v['schema']in[1,2]and type(v.get('archives'))is list and type(v.get('files'))is list and len(v['files'])<=MAX_LOGICAL and len(v['archives'])<=128,'Reference manifest shape')
    if v['schema']==1:refs.validate_manifest(v)
    else:slices.validate(v)
    for declared in v['archives']:rc.ref(declared,512*M);rc.require(({**registry,**object_refs}).get(declared['path'])==declared,'Missing/conflicting available reference')
    c.collect_bases(v['files'],legacy_physical)
 return index,objects,object_refs

def close_supplementary_manifests(resolver,expected,selected):
 physical={n:virtual_index(resolver,r)[0]for n,r in expected.items()}
 # Match the sealed point's original executable closure. Unselected legacy
 # containers can include intermediate/negative-test manifest bytes which were
 # never active manifests of that point. Preserve those bytes, do not execute
 # their historical pointers. Selected sidecars always require full closure.
 for r in selected:
  n=r['path'];rc.require(expected.get(n)==r,'Conflicting active supplement')
  with resolver.original(r)as view,zipfile.ZipFile(view)as z:
   for name,e in physical[n].items():
    if not name.endswith('/reference-manifest.json'):continue
    rc.require(e['bytes']<=MAX_INDEX,'Supplementary manifest byte budget');v=json.loads(z.read(name),object_pairs_hook=rc.no_duplicates)
    rc.require(type(v)is dict and type(v.get('schema'))is int and v['schema']in[1,2]and type(v.get('archives'))is list and type(v.get('files'))is list and len(v['archives'])<=128 and len(v['files'])<=MAX_LOGICAL,'Supplementary reference manifest shape')
    if v['schema']==1:refs.validate_manifest(v)
    else:slices.validate(v)
    declared=set()
    for a in v['archives']:
     rc.ref(a,512*M);rc.require(a['path']not in declared and expected.get(a['path'])==a,'Supplementary missing/conflicting/duplicate declared archive: '+n+' :: '+name+' -> '+a['path']+'; duplicate='+str(a['path']in declared)+'; expected='+str(expected.get(a['path']))+'; actual='+str(a));declared.add(a['path'])
    c.collect_bases(v['files'],physical)

class VirtualReader:
 """Original reference-reader semantics using only explicit capsule providers."""
 def __init__(self,resolver,archives):
  self.resolver=resolver;self.archives={};self.opened={};self.views={};self.directory_entries=0
  rc.require(type(archives)is list and len(archives)<=128,'Sidecar archive count')
  for r in archives:
   rc.ref(r,512*M);rc.require(r['path']not in self.archives,'Duplicate sidecar archive');rc.require(r['path']in resolver.originals and resolver.originals[r['path']]['file']==r,'Absent/conflicting frozen sidecar archive');self.archives[r['path']]=r
 def archive(self,name):
  rc.require(name in self.archives,'Unknown sidecar archive')
  if name not in self.opened:
   view=self.resolver.original(self.archives[name]);self.views[name]=view
   try:
    count=rc.preflight_zip(view);rc.require(self.directory_entries+count<=MAX_PHYSICAL_INDEX_ENTRIES,'Sidecar aggregate directory metadata guard');self.directory_entries+=count;z=zipfile.ZipFile(view);seen=set()
    rc.require(len(z.infolist())==count,'Sidecar directory count')
    for i in z.infolist():
     rc.relative(i.filename);mode=i.external_attr>>16;rc.require(i.filename not in seen and not i.is_dir() and __import__('stat').S_IFMT(mode)in[0,__import__('stat').S_IFREG] and not i.flag_bits&1 and i.compress_type in[0,8],'Invalid sidecar member');seen.add(i.filename);rc.integer(i.file_size,128*M)
    self.opened[name]=z
   except BaseException:
    if 'z'in locals():z.close()
    view.close();self.views.pop(name);raise
  return self.opened[name]
 def read(self,e):
  rc.require(type(e)is dict and all(k in e for k in['archive','entry','bytes','sha256']),'Incomplete original reference');rc.relative(e['entry']);rc.integer(e['bytes'],128*M);rc.digest(e['sha256']);z=self.archive(e['archive']);i=z.getinfo(e['entry']);rc.require(i.file_size==e['bytes'],'Sidecar member size')
  with z.open(i)as f:data=f.read(e['bytes']+1);rc.require(len(data)==e['bytes']and not f.read(1),'Sidecar member grew')
  rc.require(hashlib.sha256(data).hexdigest()==e['sha256'],'Sidecar member digest');return data
 def __enter__(self):return self
 def __exit__(self,*args):
  for z in self.opened.values():z.close()
  for v in self.views.values():v.close()

def load_point(store,point):
 rc.keys(point,'schema kind catalog originalDescriptor source extraOriginals additionalEvidence')
 rc.require(type(point['schema'])is int and point['schema']==1 and point['kind']=='capsule-source-evidence','Unknown capsule point');rc.source_meta(point['source']);checked(store,point['source']['file'],64*M)
 original=read_metadata(checked(store,point['originalDescriptor'],MAX_INDEX));catalog=cap.read_json(checked(store,point['catalog'],cap.METADATA));rc.require(type(point['extraOriginals'])is list and type(point['additionalEvidence'])is list,'Point lists')
 return dict(original,source=point['source']),catalog

def validate_point(store,point,resolver):
 m,catalog=load_point(store,point);rc.require(resolver.catalog==catalog,'Resolver/catalog disagreement');base=descriptor(store,m['base']);expected={}
 for r in base['evidenceArchives']+base['extraArchives']+m['objects']+m['legacy']+point['extraOriginals']:
  rc.ref(r,512*M);rc.require(r['path']not in expected,'Duplicate point original identity');expected[r['path']]=r
 rc.require({n:e['file']for n,e in resolver.originals.items()}==expected and len(expected)<=128,'Exact frozen original closure')
 index,objects,object_refs=validate_original(store,m,resolver)
 object_paths={r['path']for r in m['objects']};legacy=[r for n,r in expected.items()if n not in object_paths];archive_precharge(resolver,legacy)
 close_supplementary_manifests(resolver,expected,point['extraOriginals'])
 rc.require(len(objects)+len(resolver.objects)<=rc.MAX_ENTRIES,'Combined logical unique object cap')
 unique_raw=m['uniqueBytes']+sum(e['bytes']for e in resolver.objects.values());rc.require(unique_raw<=rc.MAX_UNPACKED,'Combined logical unique raw domain')
 total=m['logicalBytes'];extra={}
 rc.require(len(index)+len(point['additionalEvidence'])<=MAX_LOGICAL,'Combined logical alias cap')
 for e in point['additionalEvidence']:
  rc.keys(e,'path bytes sha256');rc.relative(e['path']);rc.integer(e['bytes'],64*M);rc.digest(e['sha256']);rc.require(e['path']not in index and e['path']not in extra,'Additional evidence overwrites frozen path');rc.require(e['sha256']in resolver.objects and resolver.objects[e['sha256']]['bytes']==e['bytes'],'Additional direct object absent/conflicting');extra[e['path']]={k:e[k]for k in['bytes','sha256']};total+=e['bytes'];rc.require(total<=rc.MAX_UNPACKED,'Combined logical raw domain')
 index={**index,**extra};rc.path_closure(index)
 return m,index,objects,object_refs,extra

def restore_point(store,point,output,*,share_immutable_audits=False,source_first=False):
 store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.require(not output.exists()and not output.is_symlink()and output.parent.resolve(strict=True)==output.parent,'Exclusive capsule restore destination');parent_id=c.parent_identity(output.parent);m,catalog=load_point(store,point)
 with cap.Store(store,catalog)as resolver:
  m,index,objects,object_refs,extra=validate_point(store,point,resolver);dirs=set()
  for n in index:
   for p in Path(n).parents:
    if str(p)!='.':dirs.add(str(p));rc.require(len(dirs)<=65536,'Evidence directory count')
  allocation=sum((e['bytes']+4095)//4096*4096 for e in index.values())+4096*len(dirs)
  if share_immutable_audits:
   import immutable_audit_sharing as sharing
   allocation-=sum((len(g['paths'])-1)*((g['bytes']+4095)//4096*4096)for g in sharing.groups({n:e for n,e in index.items()if n not in extra}))
  required=allocation+656*M
  source=point['source'];bundle=checked(store,source['file'],64*M)
  stage_report=None
  if source_first:
   import staged_source_restore
   count,source_bytes,stage_report=staged_source_restore.stage(store,source,bundle,output,allocation,parent_id)
  else:
   rc.require(shutil.disk_usage(output.parent).free>required,'Capsule restore peak/reserve precharge')
   with tempfile.TemporaryDirectory(prefix='.capsule-source-',dir=output.parent)as temp:
    project=Path(temp)/'project';rc.git(['clone','--no-local','--no-hardlinks','--no-recurse-submodules','--no-checkout',bundle,project]);rc.git(['checkout','--detach',source['commit']],project);rc.git(['fsck','--full'],project);count,source_bytes=c.old.source_check(project,source);checked(store,source['file'],64*M);rc.require(not output.exists()and not output.is_symlink()and c.parent_identity(output.parent)==parent_id,'Output/parent changed during validation');output.mkdir();project.rename(output/'project')
  evidence=output/'project/artifacts/samples';evidence.mkdir(parents=True)
  # Default aliases use separate inodes and one bounded payload at a time.
  # The explicit opt-in policy shares only original frozen audit JSON inside
  # this fresh restore; providers, source and native/direct aliases never link.
  first_materialized={}
  with ObjectReader(resolver,object_refs,objects)as reader,ExitStack()as scope:
   materializer=scope.enter_context(sharing.Materializer(evidence,{n:e for n,e in index.items()if n not in extra}))if share_immutable_audits else None
   for n,e in index.items():
    if e['sha256']in first_materialized:data=rc.file_path(evidence,first_materialized[e['sha256']]).read_bytes()
    elif n in extra:
     with resolver.direct(e['sha256'])as f:data=b''.join(iter(lambda:f.read(M),b''))
    else:data=reader.read(e['sha256'])
    rc.require(len(data)==e['bytes']and hashlib.sha256(data).hexdigest()==e['sha256'],'Materialized capsule object mismatch');p=evidence/rc.relative(n)
    if materializer:materializer.write(n,data)
    else:
     p.parent.mkdir(parents=True,exist_ok=True)
     with p.open('xb')as f:f.write(data)
    first_materialized.setdefault(e['sha256'],n)
    rc.require(p.stat().st_size==e['bytes']and rc.digest_file(p)==e['sha256'],'Actual evidence mismatch');rc.require(shutil.disk_usage(output).free>128*M,'Capsule reserve crossed')
   sharing_report=materializer.verify()if materializer else None
  actual={p.relative_to(evidence).as_posix():dict(bytes=p.stat().st_size,sha256=rc.digest_file(p))for p in evidence.rglob('*')if p.is_file()};rc.require(actual==index,'Missing/extra capsule materialization')
  with resolver.original(descriptor(store,m['base'])['evidenceArchives'][0])as original_base:baseline_entries=rc.preflight_zip(original_base)
  work=resolver.work
 report=dict(integrityVerified=True,commit=source['commit'],tree=source['tree'],trackedFiles=count,sourceBytes=source_bytes,evidenceEntries=len(index),evidenceBytes=sum(e['bytes']for e in index.values()),baselineEvidenceEntries=baseline_entries,uniqueObjects=len(objects)+len(catalog['objects']),physicalProviders=len(catalog['providers']),frozenHistoricalZIPIdentities=len(catalog['originals']),providerChunks=len(catalog['chunks']),frozenOriginalZIPBytes=catalog['originalBytes'],encodedViewReadWorkBytes=work,allOriginalLogicalBytesActuallyMaterialized=True,originalDiskArchiveFallback=False,runtimeRegressionExecuted=False,allHandlesClosed=True,persistentRecoveryPeakBudgetBytes=required,output=str(output),SDKInvoked=False)
 if stage_report:
  report['sourceFirstAdmission']=stage_report
  report['persistentRecoveryPeakBudgetBytes']=None
  report['legacySimultaneousPrechargeBytes']=required
 if sharing_report:
  (output/'immutable-audit-sharing.json').write_text(json.dumps(sharing_report,indent=2)+'\n')
  report['immutableAuditSharing']=sharing_report
 (output/'restore-report.json').write_text(json.dumps(report,indent=2)+'\n');return report

def restore_sidecar(store,catalog,proof,destination):
 """Original schema1/2 manifests, with original data and slice semantics."""
 destination=Path(destination).absolute();rc.require(not destination.exists()and not destination.is_symlink()and destination.parent.resolve(strict=True)==destination.parent,'Exclusive sidecar destination');parent_id=c.parent_identity(destination.parent)
 rc.require(type(proof)is dict and proof.get('actuallyRehydrated',{}).get('passed')is True,'Sidecar receipt');r=proof['archive'];rc.ref(r,512*M)
 rc.require(type(proof['entries'])is list and len(proof['entries'])<=rc.MAX_ENTRIES,'Sidecar entry declaration count');declared={}
 for e in proof['entries']:
  rc.keys(e,'path bytes sha256');rc.relative(e['path']);rc.integer(e['bytes'],64*M);rc.digest(e['sha256']);rc.require(e['path']not in declared,'Duplicate sidecar declared entry');declared[e['path']]=e
 for key,limit in[('sourceMetadataEntry',rc.MAX_METADATA),('manifestEntry',MAX_INDEX)]:
  rc.relative(proof[key]);rc.require(proof[key]in declared and declared[proof[key]]['bytes']<=limit,'Sidecar metadata member missing/over budget')
 with cap.Store(store,catalog)as resolver:
  with resolver.original(r)as view:rc.zip_index(view,proof['entries'])
  with resolver.original(r)as view,zipfile.ZipFile(view)as z:
   rc.require(json.loads(z.read(proof['sourceMetadataEntry']),object_pairs_hook=rc.no_duplicates)==[],'Source snapshots require another entry');manifest=json.loads(z.read(proof['manifestEntry']),object_pairs_hook=rc.no_duplicates)
  rc.require(type(manifest)is dict and type(manifest.get('archives'))is list,'Sidecar archive list');manifest['archives'].append(r);schema=manifest.get('schema');rc.require(schema in[1,2]and type(schema)is int,'Unknown sidecar schema');total=refs.validate_manifest(manifest)if schema==1 else slices.validate(manifest);dirs={'.'};allocated=0
  for e in manifest['files']:
   allocated+=(e['bytes']+4095)//4096*4096
   for p in(Path(e['root'])/e['path']).parents:dirs.add(str(p));rc.require(len(dirs)<=65536,'Sidecar directory count')
  rc.require(shutil.disk_usage(destination.parent).free>allocated+len(dirs)*4096+128*M,'Sidecar allocation/reserve');state={'bytes':0}
  with VirtualReader(resolver,manifest['archives'])as reader:
   for n in reader.archives:reader.archive(n)
   def payload(e):return reader.read(e)if schema==1 else slices.read(reader,e,state)
   for e in manifest['files']:payload(e)
   rc.require(not destination.exists()and not destination.is_symlink()and c.parent_identity(destination.parent)==parent_id,'Sidecar output/parent changed');destination.mkdir()
   for e in manifest['files']:
    data=payload(e);p=destination/e['root']/rc.relative(e['path']);p.parent.mkdir(parents=True,exist_ok=True)
    with os.fdopen(os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,e['mode']),'wb')as f:f.write(data)
    os.utime(p,ns=(e['mtimeNS'],e['mtimeNS']));s=p.stat();rc.require(s.st_size==e['bytes']and rc.digest_file(p)==e['sha256']and s.st_mtime_ns==e['mtimeNS']and __import__('stat').S_IMODE(s.st_mode)&0o700==e['mode']&0o700,'Actual original sidecar bytes/mode/time');rc.require(shutil.disk_usage(destination).free>128*M,'Sidecar reserve crossed')
  work=resolver.work
 return dict(passed=True,filesActuallyRehydrated=len(manifest['files']),rawBytes=total,physicalProviders=len(catalog['providers']),frozenHistoricalZIPIdentities=len(catalog['originals']),originalSchema=schema,originalDiskArchiveFallback=False,originalSliceReadWorkBytes=state['bytes'],encodedViewReadWorkBytes=work,allOriginalBytesSizesSHA256CRCsVerified=True,allOriginalMtimeAndOwnerRWXVerified=True,allHandlesClosed=True)

if __name__=='__main__':
 if not __debug__:raise RuntimeError('Optimized recovery forbidden')
 p=argparse.ArgumentParser();p.add_argument('--store',type=Path,required=True);sub=p.add_subparsers(dest='action',required=True)
 for name in['validate','restore']:
  q=sub.add_parser(name);q.add_argument('--point',type=Path,required=True)
  if name=='restore':q.add_argument('--output',type=Path,required=True);q.add_argument('--share-immutable-audits',action='store_true');q.add_argument('--source-first',action='store_true')
 q=sub.add_parser('sidecar');q.add_argument('--catalog',type=Path,required=True);q.add_argument('--proof',type=Path,required=True);q.add_argument('--output',type=Path,required=True)
 a=p.parse_args()
 try:
  store=a.store.resolve(strict=True)
  if a.action=='sidecar':result=restore_sidecar(store,cap.read_json(a.catalog.resolve(strict=True)),read_metadata(a.proof.resolve(strict=True)),a.output)
  elif a.action=='restore':result=restore_point(store,read_metadata(a.point.resolve(strict=True)),a.output,share_immutable_audits=a.share_immutable_audits,source_first=a.source_first)
  else:
   point=read_metadata(a.point.resolve(strict=True));m,catalog=load_point(store,point)
   with cap.Store(store,catalog)as resolver:m,index,objects,_,_=validate_point(store,point,resolver);result=dict(passed=True,logicalFiles=len(index),originalUniqueObjects=len(objects),physicalProviders=len(catalog['providers']),frozenHistoricalZIPIdentities=len(catalog['originals']),encodedViewReadWorkBytes=resolver.work,originalDiskArchiveFallback=False)
  print(json.dumps(result))
 except (rc.RecoveryError,cap.rc.RecoveryError,OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile)as e:print('Capsule recovery failed: '+str(e),file=sys.stderr);raise SystemExit(1)
