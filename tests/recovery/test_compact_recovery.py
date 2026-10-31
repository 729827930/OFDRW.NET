"""Real minimal Git+legacy ZIP fixture; corrupt inputs must not create output."""
from pathlib import Path
import sys,tempfile,subprocess,json,zipfile,hashlib,unittest,copy,os
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'scripts'))
import compact_recovery as c
class CompactTests(unittest.TestCase):
 def setUp(self):
  scratch=Path(os.environ.get('OFDRW_RECOVERY_TEST_TEMP',str(Path(__file__).resolve().parents[2]/'artifacts/recovery-codec-tests'))).absolute();scratch.mkdir(parents=True,exist_ok=True);self.temp=tempfile.TemporaryDirectory(prefix='ofdrw87-codec-',dir=scratch);self.root=Path(self.temp.name);self.store=self.root/'store';self.store.mkdir();repo=self.root/'source';repo.mkdir();(repo/'hello.txt').write_bytes(b'original source\n');run=lambda args:subprocess.run(['git','-c','core.hooksPath=/dev/null',*map(str,args)],cwd=repo,check=True,capture_output=True)
  run(['init','-b','main']);run(['add','hello.txt']);run(['-c','user.name=OFD recovery fixture','-c','user.email=fixture@example.invalid','commit','-m','source']);cid=run(['rev-parse','HEAD']).stdout.decode().strip();tree=run(['rev-parse','HEAD^{tree}']).stdout.decode().strip();run(['bundle','create',self.store/'source.bundle','HEAD']);source=dict(file=c.old.reference(self.store,self.store/'source.bundle'),commit=cid,tree=tree,trackedFiles=1)
  z=self.store/'old.zip'
  with zipfile.ZipFile(z,'x',zipfile.ZIP_DEFLATED)as f:
   for name,data in [('sample/a.txt',b'A'*8192),('sample/b.txt',b'A'*8192),('sample/empty',b'')]:f.writestr(name,data)
  index,_=c.rc.zip_index(z);base=dict(schema=1,source=source,evidenceArchives=[c.old.reference(self.store,z)],extraArchives=[],evidenceEntries=len(index),evidenceBytes=sum(v['bytes']for v in index.values()),evidenceInventorySHA256=c.old.inventory(index));self.base=self.store/'base.json';self.base.write_text(json.dumps(base));self.m=c.build(self.store,c.old.reference(self.store,self.base),self.store/'compact')
 def tearDown(self):self.temp.cleanup()
 def reject(self,m):
  target=self.root/'bad-output'
  with self.assertRaises((c.rc.RecoveryError,OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile)):c.restore(self.store,m,target)
  self.assertFalse(target.exists())
 def map_change(self,fn):
  m=copy.deepcopy(self.m);p=self.store/m['index']['path'];rows=json.loads(p.read_text());fn(rows);p.write_text(json.dumps(rows));m['index']=c.old.reference(self.store,p);return m
 def test_real_alias_restore_source_fsck_and_exact_bytes(self):
  self.assertEqual((3,2,16384,8192),(self.m['logicalFiles'],self.m['uniqueObjects'],self.m['logicalBytes'],self.m['uniqueBytes']));v=c.restore(self.store,self.m,self.root/'restored');self.assertTrue(v['integrityVerified']);self.assertEqual(3,v['baselineEvidenceEntries']);r=self.root/'restored/project/artifacts/samples';self.assertEqual((r/'sample/a.txt').read_bytes(),(r/'sample/b.txt').read_bytes());self.assertEqual(b'',(r/'sample/empty').read_bytes());self.assertEqual(b'original source\n',(self.root/'restored/project/hello.txt').read_bytes())
 def test_missing_object_archive(self):(self.store/self.m['objects'][0]['path']).unlink();self.reject(self.m)
 def test_corrupt_object_archive(self):
  p=self.store/self.m['objects'][0]['path'];b=bytearray(p.read_bytes());b[45]^=1;p.write_bytes(b);self.reject(self.m)
 def test_index_digest(self):
  p=self.store/self.m['index']['path'];p.write_text('[]');self.reject(self.m)
 def test_traversal(self):self.reject(self.map_change(lambda rows:rows[0].update(path='../escape')))
 def test_duplicate_name(self):self.reject(self.map_change(lambda rows:rows[1].update(path=rows[0]['path'])))
 def test_prefix_conflict(self):self.reject(self.map_change(lambda rows:rows[1].update(path=rows[0]['path']+'/nested')))
 def test_missing_payload(self):self.reject(self.map_change(lambda rows:rows[0].update(sha256='0'*64)))
 def test_source_content_mismatch_before_output(self):
  m=copy.deepcopy(self.m);m['source']['commit']='0'*40;self.reject(m)
 def test_no_frozen_path_omission(self):self.reject(self.map_change(lambda rows:rows.pop()))
 def test_unchanged_object_count_and_byte_caps(self):
  for field,value in [('uniqueObjects',32769),('logicalFiles',50001),('uniqueBytes',2*1024**3+1),('logicalBytes',2*1024**3+1)]:m=copy.deepcopy(self.m);m[field]=value;self.reject(m)
 def test_bad_legacy_digest(self):
  p=self.store/'old.zip';p.write_bytes(p.read_bytes()+b'x');self.reject(self.m)
 def test_symlink_metadata(self):
  p=self.store/self.m['index']['path'];other=p.with_name('index-real');p.rename(other);p.symlink_to(other);self.reject(self.m)
 def test_nested_boolean_size_not_integer(self):
  with self.assertRaises(c.rc.RecoveryError):c.collect_bases(dict(archive='x.zip',entry='x',bytes=True,sha256='0'*64),{'x.zip':{'x':dict(bytes=1,sha256='0'*64)}})
 def test_invalid_source_rejected_before_build_directory(self):
  source=copy.deepcopy(self.m['source']);source['trackedFiles']=True;target=self.store/'bad-build'
  with self.assertRaises(c.rc.RecoveryError):c.build(self.store,c.old.reference(self.store,self.base),target,source)
  self.assertFalse(target.exists())
 def test_empty_source_override_is_invalid(self):
  target=self.store/'empty-source'
  with self.assertRaises(c.rc.RecoveryError):c.build(self.store,c.old.reference(self.store,self.base),target,{})
  self.assertFalse(target.exists())
 def extra(self,items):
  p=self.store/'new.zip'
  with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
   for n,b in items:z.writestr(n,b)
  return c.old.reference(self.store,p)
 def test_append_aliases_do_not_add_payload_objects(self):
  ref=self.extra([(f'new/path-{i}',b'A'*8192)for i in range(25)]);m=c.append(self.store,self.m,[ref],self.store/'append');self.assertEqual((28,2,1),(m['logicalFiles'],m['uniqueObjects'],len(m['objects'])));self.assertFalse((self.store/'append/objects.zip').exists());c.restore(self.store,m,self.root/'alias-restored');self.assertEqual(b'A'*8192,(self.root/'alias-restored/project/artifacts/samples/new/path-24').read_bytes())
 def test_append_new_payload_and_original_names(self):
  ref=self.extra([('new/value',b'B'*500)]);m=c.append(self.store,self.m,[ref],self.store/'append');self.assertEqual((4,3,2),(m['logicalFiles'],m['uniqueObjects'],len(m['objects'])));v=c.restore(self.store,m,self.root/'new-restored');self.assertEqual(4,v['evidenceEntries']);self.assertEqual(b'B'*500,(self.root/'new-restored/project/artifacts/samples/new/value').read_bytes())
 def test_append_overwrite_rejected_before_directory(self):
  ref=self.extra([('sample/a.txt',b'A'*8192)]);p=self.store/'collision'
  with self.assertRaises(c.rc.RecoveryError):c.append(self.store,self.m,[ref],p)
  self.assertFalse(p.exists())
 def test_append_parent_file_conflict_before_directory(self):
  ref=self.extra([('sample/a.txt/nested',b'x')]);p=self.store/'prefix-collision'
  with self.assertRaises(c.rc.RecoveryError):c.append(self.store,self.m,[ref],p)
  self.assertFalse(p.exists())
 def test_metadata_budget_checked_before_build_output(self):
  original=c.MAX_INDEX;c.MAX_INDEX=100;p=self.store/'metadata-budget'
  try:
   with self.assertRaises(c.rc.RecoveryError):c.build(self.store,c.old.reference(self.store,self.base),p)
   self.assertFalse(p.exists())
  finally:c.MAX_INDEX=original
 def test_new_sidecar_can_reference_existing_compact_object(self):
  original=self.m['objects'][0];digest=hashlib.sha256(b'A'*8192).hexdigest();meta=dict(schema=1,roots=['Recovered'],files=[dict(root='Recovered',path='payload',bytes=8192,sha256=digest,mode=0o600,mtimeNS=1,archive=original['path'],entry='objects/'+digest)],archives=[original]);ref=self.extra([('next/reference-manifest.json',json.dumps(meta).encode())]);m=c.append(self.store,self.m,[ref],self.store/'sidecar');c.validate(self.store,m)
  import recovery_references as refs
  restored=refs.restore(self.store,meta,self.root/'sidecar-output');self.assertTrue(restored['passed']);self.assertEqual(b'A'*8192,(self.root/'sidecar-output/Recovered/payload').read_bytes())
 def test_cli_resolves_explicit_relative_metadata(self):
  cli=Path(c.__file__).resolve();v=subprocess.run([sys.executable,'-B',str(cli),'--store','store','validate','--manifest','store/compact/manifest.json'],cwd=self.root,capture_output=True,text=True);self.assertEqual(0,v.returncode,v.stderr);self.assertTrue(json.loads(v.stdout)['passed'])
 def test_existing_target(self):
  target=self.root/'exists';target.mkdir();(target/'sentinel').write_bytes(b'unchanged')
  with self.assertRaises(c.rc.RecoveryError):c.restore(self.store,self.m,target)
  self.assertEqual(b'unchanged',(target/'sentinel').read_bytes())
 def test_logical_json_duplicate_properties(self):
  p=self.store/self.m['index']['path'];p.write_text('[{"path":"a","path":"b","bytes":0,"sha256":"'+hashlib.sha256(b'').hexdigest()+'"}]');m=copy.deepcopy(self.m);m['index']=c.old.reference(self.store,p);self.reject(m)
if __name__=='__main__':unittest.main()
