"""Native closed snapshots reuse frozen bytes without new historical ZIP IDs."""
from pathlib import Path
import copy,hashlib,json,os,sys,unittest
from unittest import mock
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'scripts'))
import capsule_snapshot as snap
import capsule_store as cap
import capsule_recovery as cr
import test_capsule_recovery as fixture

class NativeSnapshots(unittest.TestCase):
 def setUp(self):
  fixture.CapsuleRecovery.setUp(self);self.owned=self.root/'closed-owned-run';self.owned.mkdir();(self.owned/'frozen.txt').write_bytes(b'A'*8192);(self.owned/'new.txt').write_bytes(b'new run bytes');self.roots=[['Run',str(self.owned),[]]]
 def tearDown(self):fixture.CapsuleRecovery.tearDown(self)
 def capture(self):return snap.capture(self.store,self.point,self.roots,self.store/'native')
 def test_closed_store_inputs_are_not_duplicated_in_staging_and_restore_without_sources(self):
  resident=self.store/'closed-owned';self.owned.rename(resident);self.owned=resident;self.roots=[['Run',str(resident),[]]]
  r=self.capture();self.assertEqual(r['stagedInputBytes'],0);self.assertEqual(r['storeResidentInputBytes'],len(b'new run bytes'));self.assertEqual(list((self.store/'native/staging').iterdir()),[])
  for p in resident.iterdir():p.unlink()
  resident.rmdir();point=json.loads((self.store/r['point']['path']).read_text());out=self.root/'resident-recovered';snap.restore(self.store,point,r['manifestSHA256'],out);self.assertEqual((out/'Run/new.txt').read_bytes(),b'new run bytes')
 def test_store_input_mutation_during_provider_copy_never_seals_receipt(self):
  resident=self.store/'closed-owned';self.owned.rename(resident);self.owned=resident;self.roots=[['Run',str(resident),[]]];real=cap.append_direct
  def append(*args,**kwargs):
   result=real(*args,**kwargs);(resident/'new.txt').write_bytes(b'new bytes after copy');return result
  with mock.patch.object(cap,'append_direct',append):
   with self.assertRaises(cap.rc.RecoveryError):self.capture()
  self.assertFalse((self.store/'native/receipt.json').exists())
 def test_store_input_replacement_at_provider_open_refuses_fifo_without_reading(self):
  resident=self.store/'closed-owned';self.owned.rename(resident);self.owned=resident;self.roots=[['Run',str(resident),[]]];real=cap.append_direct
  def append(*args,**kwargs):
   p=resident/'new.txt';p.unlink();os.mkfifo(p);return real(*args,**kwargs)
  with mock.patch.object(cap,'append_direct',append):
   with self.assertRaises(cap.rc.RecoveryError):self.capture()
  self.assertFalse((self.store/'native/receipt.json').exists())
 def test_real_native_restore_uses_frozen_and_direct_with_no_new_identity(self):
  receipt=self.capture();point=json.loads((self.store/receipt['point']['path']).read_text());self.assertEqual(receipt['frozenHistoricalZIPIdentities'],2);self.assertEqual(receipt['reusedFrozenFiles'],1)
  for r in self.base_refs:(self.store/r['path']).unlink()
  output=self.root/'native-restored';v=snap.restore(self.store,point,receipt['manifestSHA256'],output);self.assertTrue(v['passed']);self.assertEqual((output/'Run/frozen.txt').read_bytes(),b'A'*8192);self.assertEqual((output/'Run/new.txt').read_bytes(),b'new run bytes')
  for name in['frozen.txt','new.txt']:self.assertEqual((output/'Run'/name).stat().st_mtime_ns,(self.owned/name).stat().st_mtime_ns)
 def test_duplicate_logical_payloads_get_distinct_inodes(self):
  (self.owned/'duplicate.txt').write_bytes(b'new run bytes');receipt=self.capture();point=json.loads((self.store/receipt['point']['path']).read_text());output=self.root/'native-restored';snap.restore(self.store,point,receipt['manifestSHA256'],output);self.assertNotEqual((output/'Run/duplicate.txt').stat().st_ino,(output/'Run/new.txt').stat().st_ino);(output/'Run/duplicate.txt').write_bytes(b'changed');self.assertEqual((output/'Run/new.txt').read_bytes(),b'new run bytes')
 def test_capture_source_mutation_does_not_return_receipt(self):
  real=cap.append_direct
  def append(*args,**kwargs):
   v=real(*args,**kwargs);(self.owned/'new.txt').write_bytes(b'mutated source');return v
  with mock.patch.object(cap,'append_direct',append):
   with self.assertRaises(cap.rc.RecoveryError):self.capture()
  self.assertFalse((self.store/'native/receipt.json').exists());self.assertEqual((self.owned/'new.txt').read_bytes(),b'mutated source')
 def test_secret_suffix_and_symlink_refuse_before_read(self):
  (self.owned/'not-a-real-secret.pfx').write_bytes(b'owned dummy')
  with self.assertRaises(cap.rc.RecoveryError):self.capture()
  self.assertFalse((self.store/'native').exists());(self.owned/'not-a-real-secret.pfx').unlink();(self.owned/'alias').symlink_to(self.owned/'new.txt')
  with self.assertRaises(cap.rc.RecoveryError):self.capture()
 def test_excluded_subtree_is_not_read(self):
  p=self.owned/'skip';p.mkdir();(p/'dummy.key').write_bytes(b'owned simulation');self.roots[0][2]=['skip'];r=self.capture();self.assertEqual(r['files'],2)
 def test_missing_direct_payload_and_unsafe_path_are_rejected(self):
  r=self.capture();m=json.loads((self.store/r['manifest']['path']).read_text());frozen=snap.frozen_lookup(self.store,self.point);point=json.loads((self.store/r['point']['path']).read_text());catalog=cap.read_json(self.store/point['catalog']['path']);direct=cap.catalog_shape(catalog)[3]
  for mutate in[lambda e:e.update(path='../escape'),lambda e:e.update(bytes=True),lambda e:e.update(mode=0),lambda e:e.update(mtimeNS=1<<63),lambda e:e.update(sha256='0'*64),lambda e:e.update(kind='recursive')]:
   bad=copy.deepcopy(m);mutate(bad['files'][0])
   with self.assertRaises((cap.rc.RecoveryError,cr.rc.RecoveryError)):snap.validate_manifest(bad,frozen,direct)
 def test_append_does_not_modify_previous_catalog(self):
  before=json.dumps(self.catalog,sort_keys=True);r=self.capture();self.assertEqual(json.dumps(self.catalog,sort_keys=True),before);point=json.loads((self.store/r['point']['path']).read_text());catalog=cap.read_json(self.store/point['catalog']['path']);self.assertEqual(catalog['originals'],self.catalog['originals'])
 def test_post_scan_symlink_refuses_without_staging_any_bytes(self):
  dummy=self.root/'simulation.key';dummy.write_bytes(b'owned simulation');real=snap.scan_roots;count=0
  def scan(roots):
   nonlocal count
   value=real(roots);count+=1
   if count==1:(self.owned/'new.txt').unlink();(self.owned/'new.txt').symlink_to(dummy)
   return value
  with mock.patch.object(snap,'scan_roots',scan):
   with self.assertRaises((OSError,cap.rc.RecoveryError)):self.capture()
  self.assertFalse((self.store/'native').exists())
 def test_root_replacement_with_same_file_inodes_still_refuses(self):
  real=cap.append_direct
  def append(*args,**kwargs):
   result=real(*args,**kwargs);moved=self.root/'moved-owned';self.owned.rename(moved);self.owned.mkdir()
   for p in moved.iterdir():p.rename(self.owned/p.name)
   return result
  with mock.patch.object(cap,'append_direct',append):
   with self.assertRaisesRegex(cap.rc.RecoveryError,'root identity'):self.capture()
  self.assertFalse((self.store/'native/receipt.json').exists())
 def test_identical_manifest_reuses_exact_object_quota(self):
  r=self.capture();point=json.loads((self.store/r['point']['path']).read_text());catalog=cap.read_json(self.store/point['catalog']['path']);old=cap.rc.MAX_ENTRIES
  try:
   cap.rc.MAX_ENTRIES=len(snap.frozen_lookup(self.store,point))+len(catalog['objects']);second=snap.capture(self.store,point,self.roots,self.store/'second-native');self.assertEqual(second['manifestSHA256'],r['manifestSHA256']);self.assertEqual(second['newDirectObjects'],0);self.assertEqual(second['physicalProviders'],r['physicalProviders'])
  finally:cap.rc.MAX_ENTRIES=old
 def test_logical_alias_limit_precharged_before_staging_or_append(self):
  p=self.store/'existing-direct.txt';p.write_bytes(b'B');catalog=cap.append_direct(self.store,self.catalog,[cap.reference(self.store,p)],self.store/'one-direct');point=copy.deepcopy(self.point);point['catalog']=cap.reference(self.store,self.store/'one-direct/catalog.json');h=hashlib.sha256(b'B').hexdigest();point['additionalEvidence']=[dict(path='old/'+str(i),bytes=1,sha256=h)for i in range(50000-self.m['logicalFiles'])]
  with mock.patch.object(cap,'append_direct',wraps=cap.append_direct)as append:
   with self.assertRaisesRegex(cap.rc.RecoveryError,'logical alias/raw precharge'):snap.capture(self.store,point,self.roots,self.store/'too-many')
   self.assertEqual(append.call_count,0)
  self.assertFalse((self.store/'too-many').exists())
 def test_output_replacement_during_staging_writes_no_redirected_bytes(self):
  real=snap.owned_bytes;count=0;redirect=self.root/'other-owned-output';redirect.mkdir()
  def read(*args):
   nonlocal count
   data=real(*args);count+=1
   if count==3:
    out=self.store/'native';out.rename(self.store/'moved-native');out.symlink_to(redirect,target_is_directory=True)
   return data
  with mock.patch.object(snap,'owned_bytes',read):
   with self.assertRaises(cap.rc.RecoveryError):self.capture()
  self.assertEqual(list(redirect.iterdir()),[]);self.assertFalse((self.store/'native/receipt.json').exists())

if __name__=='__main__':unittest.main()
