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
 def test_manifest_must_be_selected_and_all_direct_payloads_explicit(self):
  owned=self.root/'closed';owned.mkdir();(owned/'new.txt').write_bytes(b'new run bytes');r=snap.capture(self.store,self.point,[['Run',str(owned),[]]],self.store/'closed-native');point=cr.read_metadata(self.store/r['point']['path']);point['additionalEvidence']=[e for e in point['additionalEvidence']if e['sha256']==r['manifestSHA256']];p=self.store/'incomplete.json';p.write_text(json.dumps(point))
  with self.assertRaisesRegex(cap.rc.RecoveryError,'retired direct recipe'):projection.project_point(self.store,p,[r['manifestSHA256']],self.store/'refused')
  self.assertFalse((self.store/'refused').exists())

if __name__=='__main__':unittest.main()
