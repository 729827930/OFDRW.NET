"""MIT real-provider active-index projections preserve all old bytes and caps."""
from pathlib import Path
import copy,hashlib,json,sys,unittest,zipfile
from unittest import mock
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'scripts'))
import capsule_store as cap
import capsule_recovery as cr
import capsule_snapshot as snap
import project_capsule_point as projection
import test_capsule_recovery as fixture

class Projection(unittest.TestCase):
 def setUp(self):
  fixture.CapsuleRecovery.setUp(self);self.items=[]
  for name,raw in[('live',b'live native payload'),('stale',b'old evidence that must survive'),('empty',b'')]:
   p=self.store/(name+'.bin');p.write_bytes(raw);self.items.append(cap.reference(self.store,p))
  self.ext=cap.append_direct(self.store,self.catalog,self.items,self.store/'mixed');self.live=self.items[0]['sha256'];self.empty=self.items[2]['sha256'];self.point['catalog']=cap.reference(self.store,self.store/'mixed/catalog.json')
 def tearDown(self):fixture.CapsuleRecovery.tearDown(self)
 def test_mixed_provider_member_repack_and_old_all_bytes_remain(self):
  before=copy.deepcopy(self.ext);out=self.store/'projected';new,r=projection.project_catalog(self.store,self.ext,[self.live,self.empty],out);self.assertEqual(self.ext,before);self.assertEqual(r['afterDirectObjects'],2);self.assertEqual(r['mixedChunksActuallyCopied'],1);self.assertTrue(r['unchangedSchemaAndCaps']);self.assertEqual(new['originals'],self.ext['originals']);self.assertEqual(new['originalBytes'],self.ext['originalBytes'])
  with cap.Store(self.store,new)as s:
   with s.direct(self.live)as f:self.assertEqual(f.read(),b'live native payload')
   with s.direct(self.empty)as f:self.assertEqual(f.read(),b'')
  with cap.Store(self.store,self.ext)as old:
   with old.direct(self.items[1]['sha256'])as f:self.assertEqual(f.read(),b'old evidence that must survive')
  for ref in self.ext['providers']:self.assertTrue((self.store/ref['path']).is_file())
 def test_full_metadata_and_zip_allowance_precharged_before_output(self):
  out=self.store/'no-space'
  with mock.patch.object(projection.shutil,'disk_usage',return_value=type('Usage',(),dict(free=cap.RESERVE+32*cap.M+1024))()):
   with self.assertRaisesRegex(cap.rc.RecoveryError,'metadata peak'):projection.project_catalog(self.store,self.ext,[self.live],out)
  self.assertFalse(out.exists())
 def test_whole_provider_reuse_does_not_copy_payload(self):
  new,r=projection.project_catalog(self.store,self.ext,[e['sha256']for e in self.items],self.store/'whole');self.assertEqual(new,self.ext);self.assertEqual(r['mixedChunksActuallyCopied'],0);self.assertEqual([x.name for x in(self.store/'whole').iterdir()],['catalog.json'])
 def test_no_native_objects_preserves_all_originals_without_new_provider(self):
  new,r=projection.project_catalog(self.store,self.ext,[],self.store/'originals-only');self.assertEqual(new,self.catalog);self.assertEqual(r['afterDirectObjects'],0);self.assertEqual(r['mixedRawBytesActuallyCopied'],0)
 def test_invalid_duplicate_or_unknown_selection_refuses_before_output(self):
  for selected in[[self.live,self.live],['f'*64],[True],'not-list']:
   out=self.store/'bad'
   with self.assertRaises((cap.rc.RecoveryError,TypeError)):projection.project_catalog(self.store,self.ext,selected,out)
   self.assertFalse(out.exists())
 def test_missing_or_corrupt_old_provider_does_not_fall_back_to_original(self):
  f=self.store/self.ext['providers'][-1]['path'];f.write_bytes(f.read_bytes()+b'changed');out=self.store/'bad'
  with self.assertRaises(cap.rc.RecoveryError):projection.project_catalog(self.store,self.ext,[self.live],out)
  self.assertFalse(out.exists())
 def test_existing_output_and_symlink_target_never_modified(self):
  out=self.store/'exists';out.mkdir();(out/'sentinel').write_bytes(b'keep')
  with self.assertRaises(cap.rc.RecoveryError):projection.project_catalog(self.store,self.ext,[self.live],out)
  alias=self.store/'alias';alias.symlink_to(out,target_is_directory=True)
  with self.assertRaises(cap.rc.RecoveryError):projection.project_catalog(self.store,self.ext,[self.live],alias)
  self.assertEqual((out/'sentinel').read_bytes(),b'keep');self.assertEqual(len(list(out.iterdir())),1)
 def test_parent_replacement_refuses_before_writing_redirect(self):
  parent=self.store/'parent';parent.mkdir();out=parent/'next';real=cap.Store;changed=False
  class Swap(real):
   def __enter__(owner):
    nonlocal changed
    value=super().__enter__()
    if not changed:parent.rename(self.store/'old-parent');parent.mkdir();changed=True
    return value
  with mock.patch.object(cap,'Store',Swap):
   with self.assertRaisesRegex(cap.rc.RecoveryError,'parent identity'):projection.project_catalog(self.store,self.ext,[self.live],out)
  self.assertEqual(list(parent.iterdir()),[])
 def test_real_closed_point_full_source_and_native_restore(self):
  owned=self.root/'closed';owned.mkdir();(owned/'new.txt').write_bytes(b'new run bytes');(owned/'old.txt').write_bytes(b'A'*8192);receipt=snap.capture(self.store,self.point,[['Run',str(owned),[]]],self.store/'closed-native');point=cr.read_metadata(self.store/receipt['point']['path']);p=self.store/'closed-point.json';p.write_text(json.dumps(point));old=p.read_bytes();proof=projection.project_point(self.store,p,[receipt['manifestSHA256']],self.store/'point-projected');self.assertLess(proof['combinedUniqueAfter'],proof['combinedUniqueBefore']);self.assertEqual(p.read_bytes(),old)
  projected=cr.read_metadata(self.store/proof['newPoint']['path']);out=self.root/'fresh-functional';result=cr.restore_point(self.store,projected,out);self.assertTrue(result['integrityVerified']);self.assertEqual((out/'project/hello.txt').read_bytes(),b'original source\n');actual=self.root/'fresh-native';result=snap.restore(self.store,projected,receipt['manifestSHA256'],actual);self.assertTrue(result['passed']);self.assertEqual((actual/'Run/new.txt').read_bytes(),b'new run bytes');self.assertEqual((actual/'Run/new.txt').stat().st_mtime_ns,(owned/'new.txt').stat().st_mtime_ns)
 def test_outer_point_validation_parent_replacement_does_not_authorize_new_directory(self):
  owned=self.root/'closed';owned.mkdir();(owned/'new.txt').write_bytes(b'new run bytes');r=snap.capture(self.store,self.point,[['Run',str(owned),[]]],self.store/'closed-native');p=self.store/'old-point.json';p.write_bytes((self.store/r['point']['path']).read_bytes());parent=self.store/'output-parent';parent.mkdir();real=cap.Store;changed=False
  class Swap(real):
   def __enter__(owner):
    nonlocal changed
    result=super().__enter__()
    if not changed:parent.rename(self.store/'original-output-parent');parent.mkdir();changed=True
    return result
  with mock.patch.object(cap,'Store',Swap):
   with self.assertRaisesRegex(cap.rc.RecoveryError,'parent identity'):projection.project_point(self.store,p,[r['manifestSHA256']],parent/'next')
  self.assertEqual(list(parent.iterdir()),[])
 def test_native_transitive_payloads_retained_without_synthesizing_aliases(self):
  owned=self.root/'closed';owned.mkdir();(owned/'new.txt').write_bytes(b'new run bytes');r=snap.capture(self.store,self.point,[['Run',str(owned),[]]],self.store/'closed-native');point=cr.read_metadata(self.store/r['point']['path']);point['additionalEvidence']=[e for e in point['additionalEvidence']if e['sha256']==r['manifestSHA256']];p=self.store/'only-root-alias.json';p.write_text(json.dumps(point));proof=projection.project_point(self.store,p,[r['manifestSHA256']],self.store/'transitive');self.assertEqual(proof['nativeRequiredNotInRootAliases'],1);new=cr.read_metadata(self.store/proof['newPoint']['path']);self.assertEqual(new['additionalEvidence'],point['additionalEvidence']);out=self.root/'transitive-native';snap.restore(self.store,new,r['manifestSHA256'],out);self.assertEqual((out/'Run/new.txt').read_bytes(),b'new run bytes')
 def test_native_manifest_itself_must_be_an_explicit_root_alias(self):
  owned=self.root/'closed';owned.mkdir();(owned/'new.txt').write_bytes(b'new run bytes');r=snap.capture(self.store,self.point,[['Run',str(owned),[]]],self.store/'closed-native');point=cr.read_metadata(self.store/r['point']['path']);point['additionalEvidence']=[e for e in point['additionalEvidence']if e['sha256']!=r['manifestSHA256']];p=self.store/'no-root-alias.json';p.write_text(json.dumps(point))
  with self.assertRaisesRegex(cap.rc.RecoveryError,'Unselected'):projection.project_point(self.store,p,[r['manifestSHA256']],self.store/'refused')
  self.assertFalse((self.store/'refused').exists())
 def test_typed_whole_retention_counts_extra_recipes_and_reuses_exact_ref(self):
  pin=self.ext['providers'][-1];new,r=projection.project_catalog(self.store,self.ext,[self.live],self.store/'whole-retain',retain_whole=[pin]);self.assertEqual(new['providers'],self.ext['providers']);self.assertEqual(new['objects'],self.ext['objects'][:-1]);self.assertEqual(r['explicitSelectedDirectObjects'],1);self.assertEqual(r['extraWholeProviderRetentionObjects'],1);self.assertEqual(r['mixedRawBytesActuallyCopied'],0);self.assertEqual(r['retainedWholeProviderReferences'],[pin]);self.assertEqual(list((self.store/'whole-retain').glob('*.zip')),[])
 def test_invalid_whole_refs_never_create_output(self):
  pin=self.ext['providers'][-1]
  for refs in[[pin,pin],[dict(pin,sha256='f'*64)],[dict(pin,bytes=True)],[dict(pin,path='../elsewhere')],'not-list']:
   with self.assertRaises((cap.rc.RecoveryError,TypeError)):projection.project_catalog(self.store,self.ext,[self.live],self.store/'bad-whole',retain_whole=refs)
   self.assertFalse((self.store/'bad-whole').exists())
 def test_whole_retention_follows_both_chunks_of_cross_provider_recipe(self):
  old_chunk,old_provider=cap.CHUNK,cap.PROVIDER
  try:
   cap.CHUNK=131072;cap.PROVIDER=250000;original=self.store/'tiny.zip'
   with zipfile.ZipFile(original,'x',zipfile.ZIP_STORED)as z:z.writestr('x',b'A'*90000)
   raw=bytes(range(256))*768;direct=self.store/'two-chunks.bin';direct.write_bytes(raw);c=cap.build(self.store,[cap.reference(self.store,original)],self.store/'split',[cap.reference(self.store,direct)]);recipe=c['objects'][0];self.assertEqual(len(recipe['chunks']),2);locations={e['sha256']:e['provider']for e in c['chunks']};self.assertEqual(len({locations[h]for h in recipe['chunks']}),2);pin=next(r for r in c['providers']if r['path']==locations[recipe['chunks'][0]]);new,proof=projection.project_catalog(self.store,c,[],self.store/'split-projection',retain_whole=[pin]);self.assertEqual(new['objects'],[recipe]);self.assertEqual(proof['extraWholeProviderRetentionObjects'],1)
   with cap.Store(self.store,new)as resolver:
    with resolver.direct(recipe['sha256'])as f:self.assertEqual(f.read(131072)+f.read(65536),raw)
  finally:cap.CHUNK,cap.PROVIDER=old_chunk,old_provider

if __name__=='__main__':unittest.main()
