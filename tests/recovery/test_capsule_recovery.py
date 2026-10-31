"""Real Git/source/evidence recovery through providers, with old ZIPs absent."""
from pathlib import Path
import copy,hashlib,json,os,sys,unittest,zipfile
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'scripts'))
import capsule_store as cap
import capsule_recovery as cr
import test_compact_recovery as fixture

class CapsuleRecovery(unittest.TestCase):
 def setUp(self):
  fixture.CompactTests.setUp(self);self.base_refs=[*self.m['objects'],*json.loads(self.base.read_text())['evidenceArchives']];self.catalog=cap.build(self.store,self.base_refs,self.store/'providers')
  self.point=dict(schema=1,kind='capsule-source-evidence',catalog=cap.reference(self.store,self.store/'providers/catalog.json'),originalDescriptor=cap.reference(self.store,self.store/'compact/manifest.json'),source=self.m['source'],extraOriginals=[],additionalEvidence=[])
 def tearDown(self):fixture.CompactTests.tearDown(self)
 def reject(self,point):
  p=self.root/'rejected'
  with self.assertRaises((cr.rc.RecoveryError,cap.rc.RecoveryError,OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile)):cr.restore_point(self.store,point,p)
  self.assertFalse(p.exists())
 def test_full_source_and_original_aliases_without_old_files(self):
  for r in self.base_refs:(self.store/r['path']).unlink()
  p=self.root/'new';v=cr.restore_point(self.store,self.point,p);self.assertTrue(v['integrityVerified']);self.assertFalse(v['originalDiskArchiveFallback']);self.assertEqual(v['evidenceEntries'],3);self.assertEqual((p/'project/hello.txt').read_bytes(),b'original source\n');self.assertEqual((p/'project/artifacts/samples/sample/b.txt').read_bytes(),b'A'*8192)
 def test_exact_original_closure_and_missing_provider(self):
  p=copy.deepcopy(self.point);p['extraOriginals']=[self.base_refs[0]];self.reject(p)
  (self.store/self.catalog['providers'][0]['path']).unlink();self.reject(self.point)
 def test_invalid_current_source_refuses_before_destination(self):
  p=copy.deepcopy(self.point);p['source']['commit']='0'*40;self.reject(p)
 def test_unsafe_index_refuses_even_with_rehashed_metadata(self):
  m=copy.deepcopy(self.m);p=self.store/m['index']['path'];rows=json.loads(p.read_text());rows[0]['path']='../escape';p.write_text(json.dumps(rows));m['index']=cap.reference(self.store,p);(self.store/'changed.json').write_text(json.dumps(m));point=copy.deepcopy(self.point);point['originalDescriptor']=cap.reference(self.store,self.store/'changed.json');self.reject(point)
 def test_direct_additional_evidence_without_new_zip_identity(self):
  p=self.store/'new.txt';p.write_bytes(b'new evidence');catalog=cap.build(self.store,self.base_refs,self.store/'with-direct',[cap.reference(self.store,p)]);point=copy.deepcopy(self.point);point['catalog']=cap.reference(self.store,self.store/'with-direct/catalog.json');point['additionalEvidence']=[dict(path='next/result.txt',bytes=12,sha256=hashlib.sha256(b'new evidence').hexdigest())]
  for r in self.base_refs:(self.store/r['path']).unlink()
  output=self.root/'new-direct';v=cr.restore_point(self.store,point,output);self.assertEqual(v['frozenHistoricalZIPIdentities'],2);self.assertEqual(v['evidenceEntries'],4);self.assertEqual((output/'project/artifacts/samples/next/result.txt').read_bytes(),b'new evidence')
 def test_existing_destination_untouched(self):
  p=self.root/'exists';p.mkdir();(p/'sentinel').write_bytes(b'keep')
  with self.assertRaises(cr.rc.RecoveryError):cr.restore_point(self.store,self.point,p)
  self.assertEqual((p/'sentinel').read_bytes(),b'keep')
 def extra_point(self,bad_declaration=False,bad_boolean=False):
  p=self.store/'extra.zip';r=dict(archive='extra.zip',entry='tiny',bytes=True if bad_boolean else 1,sha256=hashlib.sha256(b'x').hexdigest(),root='Extra',path='tiny.txt',mode=0o600,mtimeNS=1)
  manifest=dict(schema=1,roots=['Extra'],files=[r],archives=[dict(path='missing.zip',bytes=22,sha256='0'*64)]if bad_declaration else[])
  with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:z.writestr('tiny',b'x');z.writestr('extra/reference-manifest.json',json.dumps(manifest))
  extra=cap.reference(self.store,p);catalog=cap.build(self.store,[*self.base_refs,extra],self.store/'extra-providers');point=copy.deepcopy(self.point);point['extraOriginals']=[extra];point['catalog']=cap.reference(self.store,self.store/'extra-providers/catalog.json');return point
 def test_extra_original_missing_declared_archive_refused(self):self.reject(self.extra_point(bad_declaration=True))
 def test_extra_original_boolean_byte_count_refused(self):self.reject(self.extra_point(bad_boolean=True))
 def test_original_valid_extra_manifest_is_closed_without_disk_files(self):
  p=self.extra_point()
  for r in[*self.base_refs,*p['extraOriginals']]:(self.store/r['path']).unlink()
  v=cr.restore_point(self.store,p,self.root/'valid-extra');self.assertEqual(v['frozenHistoricalZIPIdentities'],3)
 def sidecar(self,schema=1):
  raw=b'original bytes\x00\xff';payload='proof/blob';h=hashlib.sha256(raw).hexdigest();p=self.store/'sidecar.zip';entry=dict(root='Run',path='file.bin',bytes=len(raw),sha256=h,mode=0o600,mtimeNS=123456789,archive='sidecar.zip',entry=payload)
  if schema==2:
   base=dict(archive='sidecar.zip',entry=payload,bytes=len(raw),sha256=h);entry={k:v for k,v in entry.items()if k not in['archive','entry']};entry['segments']=[dict(base=base,offset=0,bytes=5,sha256=hashlib.sha256(raw[:5]).hexdigest()),dict(base=base,offset=5,bytes=len(raw)-5,sha256=hashlib.sha256(raw[5:]).hexdigest())]
  manifest=dict(schema=schema,roots=['Run'],files=[entry],archives=[])
  with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
   z.writestr(payload,raw);z.writestr('proof/source.json',b'[]\n');z.writestr('proof/reference-manifest.json',json.dumps(manifest))
  part,_=cr.rc.zip_index(p);proof=dict(archive=cap.reference(self.store,p),entries=[dict(path=n,**e)for n,e in part.items()],sourceMetadataEntry='proof/source.json',manifestEntry='proof/reference-manifest.json',actuallyRehydrated=dict(passed=True));c=cap.build(self.store,[proof['archive']],self.store/'sidecar-provider');p.unlink();return c,proof,raw
 def test_reference_sidecar_exact_metadata_no_old_disk(self):
  catalog,proof,raw=self.sidecar();out=self.root/'sidecar-out';v=cr.restore_sidecar(self.store,catalog,proof,out);self.assertTrue(v['passed']);self.assertEqual((out/'Run/file.bin').read_bytes(),raw);self.assertEqual((out/'Run/file.bin').stat().st_mtime_ns,123456789)
 def test_slice_sidecar_exact_metadata_no_old_disk(self):
  catalog,proof,raw=self.sidecar(2);out=self.root/'slice-out';v=cr.restore_sidecar(self.store,catalog,proof,out);self.assertEqual(v['originalSchema'],2);self.assertEqual((out/'Run/file.bin').read_bytes(),raw);self.assertGreater(v['originalSliceReadWorkBytes'],0)
 def test_sidecar_archive_conflict_before_output(self):
  catalog,proof,raw=self.sidecar();proof['archive']['sha256']='0'*64;out=self.root/'rejected-sidecar'
  with self.assertRaises((cr.rc.RecoveryError,cap.rc.RecoveryError)):cr.restore_sidecar(self.store,catalog,proof,out)
  self.assertFalse(out.exists())

if __name__=='__main__':unittest.main()
