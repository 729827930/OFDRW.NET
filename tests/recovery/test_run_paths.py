from pathlib import Path
import unittest,sys,tempfile,json,copy,shutil,os,hashlib,stat
from unittest.mock import patch
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'scripts'))
from contextlib import ExitStack
import run_paths as rp
import retire_snapshot_root as rr
import capsule_store as cap

class Paths(unittest.TestCase):
 def setUp(self):
  self.t=tempfile.TemporaryDirectory(prefix='run-guard103-',dir=R/'artifacts');self.store=Path(self.t.name);(self.store/'checkpoints').mkdir();self.batch=8700
  while Path(f'/tmp/ofdrw-increment{self.batch}').exists():self.batch+=1
  self.plan=rp.create(self.store,self.batch);self.mockstack=ExitStack();self.mockstack.enter_context(patch.object(rr.cr,'load_point',return_value=({},{})));self.mockstack.enter_context(patch.object(rr.cr,'validate_point',return_value=({}, {}, {}, {}, {})));self.objects={};owner=self
  class Store:
   def __init__(this,*a,**k):this.objects=owner.objects
   def __enter__(this):return this
   def __exit__(this,*a):pass
  self.mockstack.enter_context(patch.object(rr.cap,'Store',Store));self.root=Path(self.plan['paths']['draftTemporary']);self.L=Path(self.plan['paths']['local']);self.C=Path(self.plan['paths']['checkpoint']);self.T=Path(self.plan['paths']['temporary'])
 def tearDown(self):
  if self.T.exists():shutil.rmtree(self.T)
  self.mockstack.close();self.t.cleanup()
 def test_namespace_and_identity(self):
  rp.validate(self.plan,self.store,self.batch)
  p=copy.deepcopy(self.plan);p['paths']['functional']=str(self.store/'restore-work-101')
  with self.assertRaises(ValueError):rp.validate(p,self.store,self.batch)
  p=copy.deepcopy(self.plan);p['identities']['draftTemporary'][1]+=1
  with self.assertRaises(ValueError):rp.validate(p,self.store,self.batch)
  with self.assertRaises(ValueError):rp.create(self.store,self.batch)
 def fixture(self):
  f=self.root/'data.ofd';f.write_bytes(b'self generated');os.utime(f,ns=(123000000000,123000000000));s=f.stat();row=dict(root='DraftTemporary',path='data.ofd',bytes=s.st_size,sha256=hashlib.sha256(f.read_bytes()).hexdigest(),mode=stat.S_IMODE(s.st_mode),mtimeNS=s.st_mtime_ns,kind='direct');D=self.C/'draft-snapshot';D.mkdir();manifest=D/'snapshot-manifest.json';manifest.write_text(json.dumps(dict(schema=3,roots=['DraftTemporary'],files=[row])));point=D/'point.json';point.write_text('{}');self.objects[row['sha256']]=dict(bytes=row['bytes']);snapshot=dict(root='DraftTemporary',path='data.ofd',identity=[s.st_dev,s.st_ino],bytes=s.st_size,sha256=row['sha256'],mode=row['mode'],mtimeNS=s.st_mtime_ns);receipt=D/'receipt.json';receipt.write_text(json.dumps(dict(point=cap.reference(self.store,point),manifest=cap.reference(self.store,manifest),roots=[dict(name='DraftTemporary',path=str(self.root),identity=self.plan['identities']['draftTemporary'],explicitExclusions=[])],sourceSnapshots=[snapshot])));life=self.L/'draft-producer.json';life.write_text(json.dumps(dict(passed=True,managedProducerClosed=True,rootIdentity=self.plan['identities']['draftTemporary'],temporaryRoot=str(self.root))));return [row],receipt,life
 def invoke(self,receipt,life):return rr.retire(self.store,self.plan,receipt,life,self.L/'draft-retirement')
 def mock_restore(self,store,point,manifest,output,**kwargs):
  output.mkdir();shutil.copytree(self.root,output/'DraftTemporary',copy_function=shutil.copy2);return dict(passed=True,filesActuallyRehydrated=1,rawBytes=14,allOriginalBytesSizesSHA256CRCsVerified=True,allOriginalMtimeAndOwnerRWXVerified=True,allHandlesClosed=True,outputAndParentFDAnchored=True,originalDiskArchiveFallback=False,outputIdentity=list(cap.directory_identity(output)),parentIdentity=self.plan['identities']['temporary'],directoryIdentities={'DraftTemporary':list(cap.directory_identity(output/'DraftTemporary'))})
 def test_real_file_roundtrip_guard(self):
  rows,receipt,life=self.fixture()
  with patch.object(rr.native,'restore',self.mock_restore):r=self.invoke(receipt,life)
  self.assertTrue(r['passed']);self.assertFalse(self.root.exists());self.assertFalse((self.T/'draft-rehydration').exists());self.assertTrue((self.L/'draft-retirement-guard.json').exists())
 def test_shared_unknown_and_metadata_refuse(self):
  rows,receipt,life=self.fixture();f=self.root/'data.ofd';outside=self.L/'other';os.link(f,outside)
  with self.assertRaises(ValueError):self.invoke(receipt,life)
  outside.unlink();f.chmod(0o400)
  with self.assertRaises(ValueError):self.invoke(receipt,life)
  f.chmod(rows[0]['mode']);(self.root/'unknown').write_bytes(b'not captured')
  with self.assertRaises(ValueError):self.invoke(receipt,life)
  self.assertTrue(self.root.exists())
 def test_replaced_inode_and_not_closed_refuse(self):
  rows,receipt,life=self.fixture();f=self.root/'data.ofd';data=f.read_bytes();f.unlink();f.write_bytes(data);os.utime(f,ns=(rows[0]['mtimeNS'],rows[0]['mtimeNS']))
  with self.assertRaises(ValueError):self.invoke(receipt,life)
  d=json.loads(life.read_text());d['managedProducerClosed']=False;life.write_text(json.dumps(d))
  with self.assertRaises(ValueError):self.invoke(receipt,life)
 def test_exclusive_output_and_no_fd_leak(self):
  _,receipt,life=self.fixture();(self.L/'draft-retirement.json').write_text('reserved');opened=[];original=os.open
  def op(*a,**k):fd=original(*a,**k);opened.append(fd);return fd
  with patch.object(rr.os,'open',op),self.assertRaises(ValueError):self.invoke(receipt,life)
  self.assertTrue(self.root.exists());self.assertEqual('reserved',(self.L/'draft-retirement.json').read_text())
  for fd in opened:
   with self.assertRaises(OSError):os.fstat(fd)
 def test_mid_restore_mutation_retains_original_and_closes_fds(self):
  _,receipt,life=self.fixture();opened=[];original=os.open
  def op(*a,**k):fd=original(*a,**k);opened.append(fd);return fd
  def mutate(*args,**kwargs):
   result=self.mock_restore(*args,**kwargs);(self.root/'data.ofd').write_bytes(b'changed after capture');return result
  with patch.object(rr.os,'open',op),patch.object(rr.native,'restore',mutate),self.assertRaises(ValueError):self.invoke(receipt,life)
  self.assertTrue(self.root.exists())
  for fd in opened:
   with self.assertRaises(OSError):os.fstat(fd)
 def test_traversal_rejected_before_inspection(self):
  _,receipt,life=self.fixture();m=self.C/'draft-snapshot/snapshot-manifest.json';d=json.loads(m.read_text());d['files'][0]['path']='../outside';m.write_text(json.dumps(d));r=json.loads(receipt.read_text());r['manifest']=cap.reference(self.store,m);receipt.write_text(json.dumps(r))
  with patch.object(rr,'inspect',side_effect=AssertionError('must not inspect unsafe manifest')),self.assertRaises(Exception):self.invoke(receipt,life)
  self.assertTrue(self.root.exists())
 def test_fifo_substitution_does_not_block_or_read(self):
  _,receipt,life=self.fixture();f=self.root/'data.ofd';original=os.open;changed=False
  def op(name,flags,*args,**kwargs):
   nonlocal changed
   if name=='data.ofd'and flags&os.O_NONBLOCK and not changed:
    changed=True;f.unlink();os.mkfifo(f)
   return original(name,flags,*args,**kwargs)
  with patch.object(rr.fd_tree.os,'open',op),self.assertRaises(ValueError):self.invoke(receipt,life)
  self.assertTrue(changed);self.assertTrue(self.root.exists())
 def test_symlink_refuse_without_follow(self):
  _,receipt,life=self.fixture();(self.root/'unknown').symlink_to(self.L/'outside')
  with self.assertRaises(ValueError):self.invoke(receipt,life)
  self.assertTrue(self.root.exists())
if __name__=='__main__':unittest.main()
