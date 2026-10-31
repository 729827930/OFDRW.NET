#!/usr/bin/env python3
"""Project one explicit closed point into a smaller active catalog, without deletion.

Schema1, strict exact provider-member closure, original identities and all caps
stay unchanged. Whole needed providers are shared; only needed members of mixed
providers are copied as ordinary STORED chunks. Old catalogs/providers survive.
"""
from pathlib import Path
import argparse,copy,hashlib,json,os,shutil,stat,sys,zipfile
import capsule_store as cap
import capsule_recovery as cr
import capsule_snapshot as native
rc=cap.rc;M=cap.M

def project_catalog(store,catalog,selected,output,*,retain_whole=None,_expected_parent=None):
 store=Path(store).resolve(strict=True);output=Path(output).absolute();rc.require(output.is_relative_to(store)and output.parent.resolve(strict=True)==output.parent and not output.exists()and not output.is_symlink(),'Exclusive store-relative projection output');rc.relative((output/'provider-128.zip').relative_to(store).as_posix());parent=cap.directory_identity(output.parent);rc.require(_expected_parent is None or parent==_expected_parent,'Projection parent identity changed before catalog entry')
 prior=copy.deepcopy(catalog);providers,chunks,originals,objects=cap.catalog_shape(prior)
 rc.require(type(selected)is list and len(selected)<=rc.MAX_ENTRIES,'Explicit selected direct object list');seen=set()
 for h in selected:rc.digest(h);rc.require(h not in seen and h in objects,'Duplicate/unknown selected direct object');seen.add(h)
 explicit=seen.copy();retained=[]if retain_whole is None else copy.deepcopy(retain_whole);rc.require(type(retained)is list and len(retained)<=cap.COUNT,'Explicit whole provider references');pins=set()
 for ref in retained:
  rc.ref(ref,cap.PROVIDER);rc.require(ref['path']not in pins and providers.get(ref['path'])==ref,'Duplicate/unknown/conflicting retained provider');pins.add(ref['path'])
 pinned_chunks={h for h,e in chunks.items()if e['provider']in pins}
 seen.update(e['sha256']for e in prior['objects']if any(h in pinned_chunks for h in e['chunks']))
 kept=[e for e in prior['objects']if e['sha256']in seen];needed={h for e in prior['originals']for h in e['chunks']}|{h for e in kept for h in e['chunks']};members={n:{h for h,e in chunks.items()if e['provider']==n}for n in providers};whole={n for n,hh in members.items()if hh and hh<=needed};mixed={h for h in needed if chunks[h]['provider']not in whole};rc.require(pins<=whole,'Whole provider reference lacks complete recipes');new_raw=sum(chunks[h]['bytes']for h in mixed);zip_metadata_allowance=256*len(mixed)+4096*cap.COUNT;metadata_allowance=3*cap.METADATA;rc.require(shutil.disk_usage(output.parent).free>cap.RESERVE+32*M+new_raw+zip_metadata_allowance+metadata_allowance,'Projection mixed-copy and metadata peak/reserve precharge')
 output_id=None;parent_fd=None;directory_fd=None;z=None;stream=None;new_providers=[];new_chunks={};serial=0;provider_name=None;provider_size=0;provider_members=0
 def live():
  rc.require(cap.directory_identity(output.parent)==parent,'Projection parent identity changed')
  if output_id is not None:
   current=os.fstat(directory_fd);rc.require(cap.directory_identity(output)==output_id and(current.st_dev,current.st_ino)==output_id,'Projection output identity changed')
 def create(name):
  live();rc.require(directory_fd is not None,'Projection directory unavailable');return os.fdopen(os.open(name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|getattr(os,'O_NOFOLLOW',0),0o600,dir_fd=directory_fd),'wb')
 def close_provider():
  nonlocal z,stream
  if z is not None:
   z.close();z=None;stream.flush();os.fsync(stream.fileno());stream.close();stream=None;live();new_providers.append(cap.reference(store,output/provider_name))
 try:
  # Validate every retained and retired original/direct byte before creating output.
  with cap.Store(store,prior)as source:
   live();parent_fd=os.open(output.parent,os.O_RDONLY|getattr(os,'O_DIRECTORY',0)|getattr(os,'O_NOFOLLOW',0));rc.require((os.fstat(parent_fd).st_dev,os.fstat(parent_fd).st_ino)==parent,'Projection parent FD mismatch');os.mkdir(output.name,dir_fd=parent_fd);directory_fd=os.open(output.name,os.O_RDONLY|getattr(os,'O_DIRECTORY',0)|getattr(os,'O_NOFOLLOW',0),dir_fd=parent_fd);s=os.fstat(directory_fd);output_id=(s.st_dev,s.st_ino);live()
   for h in sorted(mixed):
    e=chunks[h];overhead=30+len(e['entry'])+e['bytes']+46+len(e['entry'])+22
    if z is None or provider_size+overhead+provider_members*128>cap.PROVIDER:
     close_provider();serial+=1;rc.require(len(whole)+serial<=cap.COUNT,'Projection provider count');provider_name=f'provider-{serial:03d}.zip';stream=create(provider_name);z=zipfile.ZipFile(stream,'w',zipfile.ZIP_STORED);provider_size=0;provider_members=0
    live();i=zipfile.ZipInfo('chunks/'+h,date_time=(2026,1,1,0,0,0));i.compress_type=zipfile.ZIP_STORED;i.external_attr=(stat.S_IFREG|0o600)<<16;fd,start=source.locations[h];got=0;digest=hashlib.sha256()
    with z.open(i,'w')as out:
     while got<e['bytes']:
      live();rc.require(shutil.disk_usage(output).free>cap.RESERVE+min(M,e['bytes']-got)+4096,'Projection reserve before chunk write');data=os.pread(fd,min(M,e['bytes']-got),start+got);rc.require(data,'Projection source chunk truncated');got+=len(data);digest.update(data);out.write(data)
    rc.require(got==e['bytes']and digest.hexdigest()==h,'Projection copied chunk identity');new_chunks[h]=dict(e,provider=(output/provider_name).relative_to(store).as_posix());provider_size=z.fp.tell();provider_members+=1
   close_provider();live()
  new=dict(schema=1,kind=prior['kind'],providers=[r for r in prior['providers']if r['path']in whole]+new_providers,chunks=[new_chunks.get(e['sha256'],e)for e in prior['chunks']if e['sha256']in needed],originals=prior['originals'],objects=kept,originalBytes=prior['originalBytes']);cap.catalog_shape(new);encoded=(json.dumps(new,indent=2)+'\n').encode();rc.require(len(encoded)<=cap.METADATA,'Projected catalog metadata cap');live()
  rc.require(shutil.disk_usage(output).free>cap.RESERVE+len(encoded)+8192,'Projection reserve before catalog write')
  with create('catalog.json')as f:f.write(encoded);f.flush();os.fsync(f.fileno())
  with cap.Store(store,new):pass
  live();rc.require(catalog==prior,'Projection mutated input catalog');return new,dict(passed=True,originalIdentities=len(originals),beforeProviders=len(providers),afterProviders=len(new['providers']),beforeDirectObjects=len(objects),explicitSelectedDirectObjects=len(explicit),extraWholeProviderRetentionObjects=len(seen-explicit),retainedWholeProviderReferences=retained,afterDirectObjects=len(kept),beforeChunks=len(chunks),afterChunks=len(needed),wholeProvidersShared=len(whole),mixedChunksActuallyCopied=len(mixed),mixedRawBytesActuallyCopied=new_raw,metadataAllowanceBytes=metadata_allowance,zipMetadataAllowanceBytes=zip_metadata_allowance,oldCatalogOrProviderDeletion=False,unchangedSchemaAndCaps=True,allOldAndNewRecipesAndOriginalBytesActuallyVerified=True,outputIdentity=list(output_id),outputParentIdentity=list(parent),allHandlesClosed=True)
 finally:
  if z is not None:z.close()
  if stream is not None:stream.close()
  if directory_fd is not None:os.close(directory_fd)
  if parent_fd is not None:os.close(parent_fd)

def project_point(store,point_path,manifest_digests,output,retain_whole=None):
 store=Path(store).resolve(strict=True);point_path=Path(point_path).absolute();output=Path(output).absolute();rc.require(output.is_relative_to(store)and output.parent.resolve(strict=True)==output.parent and not output.exists()and not output.is_symlink(),'Exclusive store-relative projection point output');rc.relative((output/'provider-128.zip').relative_to(store).as_posix());expected_parent=cap.directory_identity(output.parent);rc.require(point_path.resolve(strict=True)==point_path and not point_path.is_symlink(),'Unsafe source point path');old_ref=cap.reference(store,point_path);point=cr.read_metadata(point_path);_,catalog=cr.load_point(store,point);catalog_ref=copy.deepcopy(point['catalog']);selected=[e['sha256']for e in point['additionalEvidence']];rc.require(len(selected)==len(set(selected)),'Projection needs unique explicit native aliases');rc.require(type(manifest_digests)is list and 0<len(manifest_digests)<=64 and len(manifest_digests)==len(set(manifest_digests)),'Explicit closed-native manifest roots');manifests=[];native_required=set()
 with cap.Store(store,catalog)as source:
  _,index,frozen,_,_=cr.validate_point(store,point,source)
  for h in manifest_digests:
   rc.digest(h);rc.require(h in selected and source.objects[h]['bytes']<=cap.METADATA,'Unselected/oversized native manifest root')
   with source.direct(h)as f:raw=b''.join(iter(lambda:f.read(M),b''))
   m=json.loads(raw,object_pairs_hook=rc.no_duplicates);native.validate_manifest(m,frozen,source.objects)
   native_required.update(row['sha256']for row in m['files']if row['kind']=='direct')
   manifests.append(dict(sha256=h,bytes=len(raw),rows=len(m['files'])))
 rc.require(cap.directory_identity(output.parent)==expected_parent,'Projection parent identity changed during point validation')
 new,proof=project_catalog(store,catalog,sorted(set(selected)|native_required),output,retain_whole=retain_whole,_expected_parent=expected_parent);new_point=dict(point,catalog=cap.reference(store,Path(output)/'catalog.json'));rc.require(all(k=='catalog'or new_point[k]==point[k]for k in point),'Projection changed source/alias/original selection')
 with cap.Store(store,new)as target:
  _,new_index,new_frozen,_,_=cr.validate_point(store,new_point,target);rc.require(new_index==index and new_frozen==frozen,'Projection logical/frozen inventory mismatch')
 rc.require(cap.reference(store,point_path)==old_ref and cap.reference(store,store/catalog_ref['path'])==catalog_ref,'Frozen point/catalog changed')
 outdir=Path(output);directory_fd=os.open(outdir,os.O_RDONLY|getattr(os,'O_DIRECTORY',0)|getattr(os,'O_NOFOLLOW',0))
 def write(name,value):
  rc.require(list(cap.directory_identity(outdir))==proof['outputIdentity']and list(cap.directory_identity(outdir.parent))==proof['outputParentIdentity'],'Projected output identity changed before point/proof write');st=os.fstat(directory_fd);rc.require([st.st_dev,st.st_ino]==proof['outputIdentity'],'Projected output FD mismatch')
  encoded=(json.dumps(value,indent=2)+'\n').encode();rc.require(len(encoded)<=cap.METADATA,'Projected metadata byte cap')
  rc.require(shutil.disk_usage(outdir).free>cap.RESERVE+len(encoded)+8192,'Projection reserve before point/proof write')
  with os.fdopen(os.open(name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|getattr(os,'O_NOFOLLOW',0),0o600,dir_fd=directory_fd),'wb')as f:f.write(encoded);f.flush();os.fsync(f.fileno())
  rc.require(list(cap.directory_identity(outdir))==proof['outputIdentity'],'Projected output identity changed after write')
 try:
  write('point.json',new_point);p=outdir/'point.json';proof.update(implementationSHA256=rc.digest_file(Path(__file__).resolve()),oldPoint=old_ref,oldCatalog=catalog_ref,newPoint=cap.reference(store,p),newCatalog=new_point['catalog'],source=point['source'],explicitNativeRoots=manifests,rootAliasDirectObjects=len(selected),nativeRequiredDirectObjects=len(native_required),nativeRequiredNotInRootAliases=len(native_required-set(selected)),logicalAliasesUnchanged=len(index),frozenUniqueObjects=len(frozen),combinedUniqueBefore=len(frozen)+len(catalog['objects']),combinedUniqueAfter=len(frozen)+len(new['objects']),combinedUniqueCap=rc.MAX_ENTRIES,allFrozenAndNativePayloadsRemainRecoverable=True,oldPointsNotRewritten=True,physicalSpaceSavingsClaimed=False)
  write('projection-proof.json',proof);rc.require(shutil.disk_usage(outdir).free>cap.RESERVE,'Projection final reserve')
 finally:os.close(directory_fd)
 return proof

if __name__=='__main__':
 if not __debug__:raise RuntimeError('Assertions required')
 p=argparse.ArgumentParser();p.add_argument('--store',type=Path,required=True);p.add_argument('--point',type=Path,required=True);p.add_argument('--native-manifest',action='append',required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--retain-providers',type=Path);a=p.parse_args()
 try:print(json.dumps(project_point(a.store,a.point,a.native_manifest,a.output,cap.read_json(a.retain_providers.resolve(strict=True))if a.retain_providers else None)))
 except(rc.RecoveryError,OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile)as e:print('Projection failed: '+str(e),file=sys.stderr);raise SystemExit(1)
