"""Recovery integrity boundaries; all fixtures are owned, tiny and local."""
import importlib.util,pathlib,unittest,tempfile,json,zipfile,struct,stat,warnings
spec=importlib.util.spec_from_file_location('recovery_chain',pathlib.Path(__file__).resolve().parents[2]/'scripts/recovery_chain.py');rc=importlib.util.module_from_spec(spec);spec.loader.exec_module(rc)
class RecoveryTests(unittest.TestCase):
 def test_source_snapshot_reuse_rechecks_both_inputs(self):
  with tempfile.TemporaryDirectory()as d:
   root=pathlib.Path(d);source=root/'source';source.write_bytes(b'owned-source');r={'path':'source','bytes':source.stat().st_size,'sha256':rc.digest_file(source)};cache={}
   first,created=rc.source_snapshot(root,r,root/'copy1',cache);self.assertTrue(created)
   second,created=rc.source_snapshot(root,r,root/'copy2',cache);self.assertFalse(created);self.assertEqual(first,second);self.assertFalse((root/'copy2').exists())
   source.write_bytes(b'changed-data')
   with self.assertRaises(rc.RecoveryError):rc.source_snapshot(root,r,root/'copy3',cache)
   source.write_bytes(b'owned-source');first.write_bytes(b'changed-data')
   with self.assertRaises(rc.RecoveryError):rc.source_snapshot(root,r,root/'copy4',cache)
 def test_source_snapshot_identity_and_failed_copy(self):
  with tempfile.TemporaryDirectory()as d:
   root=pathlib.Path(d);(root/'a').write_bytes(b'one');(root/'b').write_bytes(b'one');cache={};r={'path':'a','bytes':3,'sha256':rc.digest_file(root/'a')}
   one,_=rc.source_snapshot(root,r,root/'copy1',cache);two,created=rc.source_snapshot(root,dict(r,path='b'),root/'copy2',cache);self.assertTrue(created);self.assertNotEqual(one,two)
   for changed in[dict(r,bytes=2),dict(r,sha256='0'*64)]:
    with self.assertRaises(rc.RecoveryError):rc.source_snapshot(root,changed,root/('bad'+str(len(cache))),cache)
    self.assertEqual(2,len(cache))
   (root/'a').unlink();(root/'a').symlink_to(root/'b')
   with self.assertRaises(rc.RecoveryError):rc.source_snapshot(root,r,root/'no-link-copy',cache)
 def test_bounded_hash_growth(self):
  with tempfile.TemporaryDirectory()as d:
   p=pathlib.Path(d)/'owned';p.write_bytes(b'owned')
   with self.assertRaises(rc.RecoveryError):rc.digest_file(p,4)
   original=rc.hashlib.sha256;state=[False]
   class GrowingHash:
    def __init__(self):self.h=original()
    def update(self,data):
     self.h.update(data)
     if not state[0]:
      state[0]=True
      with p.open('ab')as f:f.write(b'x')
    def hexdigest(self):return self.h.hexdigest()
   try:
    rc.hashlib.sha256=GrowingHash
    with self.assertRaises(rc.RecoveryError):rc.digest_file(p)
   finally:rc.hashlib.sha256=original
 def test_boolean_schema_refused(self):
  with tempfile.TemporaryDirectory()as d:
   p=pathlib.Path(d)/'x.json';p.write_text('{"schema":true}')
   with self.assertRaisesRegex(rc.RecoveryError,'Unsupported recovery schema'):rc.load_chain(pathlib.Path(d),'x.json')
 def test_paths(self):
  for p in ['/escape','../escape','a/../b','a\\b','a//b','a/./b','C:drive','a/.GiT/x','a\nb','x/'+'a/'*65]:
   with self.subTest(p=p),self.assertRaises((rc.RecoveryError,UnicodeError)):rc.relative(p)
  self.assertEqual('increment-58/a.txt',str(rc.relative('increment-58/a.txt')))
 def test_metadata(self):
  with tempfile.TemporaryDirectory()as d:
   p=pathlib.Path(d)/'x';p.write_text('{"schema":1,"schema":2}')
   with self.assertRaises(rc.RecoveryError):rc.read_json(p)
   p.write_bytes(b'x'*(rc.MAX_METADATA+1))
   with self.assertRaises(rc.RecoveryError):rc.read_json(p)
  for x in [True,-1,1.5,11]:
   with self.assertRaises(rc.RecoveryError):rc.integer(x,10)
 def test_symlink_component(self):
  with tempfile.TemporaryDirectory()as d:
   root=pathlib.Path(d);(root/'real').write_text('owned');(root/'link').symlink_to(root/'real')
   with self.assertRaises(rc.RecoveryError):rc.file_path(root,'link')
 def test_prefix_and_overwrite_closure(self):
  for names in [{'a','a/b'},{'a','a-b','a/c'},{'increment-58/a','increment-58/a/b'}]:
   with self.assertRaises(rc.RecoveryError):rc.path_closure(names)
  rc.path_closure(['increment-57/a','increment-58/a'])
 def test_zip_entries(self):
  with tempfile.TemporaryDirectory()as d:
   p=pathlib.Path(d)/'test.zip'
   with warnings.catch_warnings():
    warnings.simplefilter('ignore')
    with zipfile.ZipFile(p,'w')as z:z.writestr('a',b'x');z.writestr('a',b'y')
   with self.assertRaises(rc.RecoveryError):rc.zip_index(p)
   with zipfile.ZipFile(p,'w')as z:
    info=zipfile.ZipInfo('link');info.create_system=3;info.external_attr=(stat.S_IFLNK|0o777)<<16;z.writestr(info,'outside')
   with self.assertRaises(rc.RecoveryError):rc.zip_index(p)
   with zipfile.ZipFile(p,'w')as z:z.writestr('increment-58/a',b'owned')
   with self.assertRaises(rc.RecoveryError):rc.zip_index(p,[{'path':'increment-58/a','bytes':5,'sha256':'0'*64}])
 def test_eocd_preflight_budget(self):
  with tempfile.TemporaryDirectory()as d:
   p=pathlib.Path(d)/'test.zip'
   for count in [32769,65535]:
    p.write_bytes(struct.pack('<4s4H2LH',b'PK\x05\x06',0,0,count,count,0,0,0))
    with self.assertRaises(rc.RecoveryError):rc.preflight_zip(p)
 def test_tar_metadata_before_processing(self):
  for kind,size in [(rc.tarfile.SYMTYPE,0),(rc.tarfile.XHDTYPE,4097),(rc.tarfile.REGTYPE,513*rc.M)]:
   item=rc.BoundedTarInfo('owned');item.type=kind;item.size=size
   with self.assertRaises(rc.RecoveryError):item._proc_member(None)
  item=rc.BoundedTarInfo('owned')
  with self.assertRaises(rc.RecoveryError):item._apply_pax_info({'path':'../escape'},'utf8','strict')
 def test_cycle_and_missing_before_output(self):
  with tempfile.TemporaryDirectory()as d:
   store=pathlib.Path(d);p=store/'cycle.json';source={'file':{'path':'none.bundle','bytes':1,'sha256':'0'*64},'commit':'1'*40,'tree':'2'*40,'trackedFiles':1};evidence={'file':{'path':'none.zip','bytes':1,'sha256':'0'*64},'entries':[{'path':'cycle/x','bytes':1,'sha256':'0'*64}]};p.write_text(json.dumps({'schema':1,'kind':'increment','id':'cycle','parent':{'path':'cycle.json','bytes':1,'sha256':'0'*64},'source':source,'evidence':evidence}))
   for checkpoint in ['missing.json','cycle.json']:
    out=store/('output-'+checkpoint)
    with self.assertRaises(rc.RecoveryError):rc.restore(store,checkpoint,out,store)
    self.assertFalse(out.exists())
if __name__=='__main__':unittest.main()
