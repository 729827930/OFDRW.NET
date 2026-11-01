"""Focused FD/namespace controls; real provider/CRC controls remain capsule tests."""
from pathlib import Path
import sys,tempfile,unittest,io,json,hashlib,os
from contextlib import ExitStack
from unittest.mock import patch
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'scripts'))
import capsule_snapshot as n
import fd_tree
class NativeFD(unittest.TestCase):
 def setUp(self):
  self.t=tempfile.TemporaryDirectory(prefix='native-fd103-',dir=R/'artifacts');self.base=Path(self.t.name);self.parent=self.base/'parent';self.parent.mkdir();self.output=self.parent/'out';self.stack=ExitStack();data=b'bounded test payload';h=hashlib.sha256(data).hexdigest();row=dict(root='Assets',path='a.bin',bytes=len(data),sha256=h,mode=0o600,mtimeNS=123000000000,kind='direct');raw=json.dumps(dict(schema=3,roots=['Assets'],files=[row])).encode();self.mh=hashlib.sha256(raw).hexdigest();payload={h:data,self.mh:raw};owner=self
  class Store:
   def __init__(this,*a,**k):this.objects={h:dict(bytes=len(v))for h,v in payload.items()};this.work=0
   def __enter__(this):return this
   def __exit__(this,*a):pass
   def direct(this,h):return io.BytesIO(payload[h])
  self.stack.enter_context(patch.object(n.cr,'load_point',return_value=({},dict(providers=[],originals=[]))));self.stack.enter_context(patch.object(n.cap,'Store',Store));self.stack.enter_context(patch.object(n.cr,'validate_point',return_value=({}, {}, {}, {}, {})))
 def tearDown(self):self.stack.close();self.t.cleanup()
 def run_restore(self):return n.restore(self.base,{},self.mh,self.output,expected_parent_identity=n.cap.directory_identity(self.parent))
 def test_parent_mismatch_before_loading(self):
  with patch.object(n.cr,'load_point',side_effect=AssertionError('must not load')),self.assertRaises(Exception):n.restore(self.base,{},self.mh,self.output,expected_parent_identity=(0,0))
  self.assertFalse(self.output.exists())
 def test_actual_fd_written_bytes_mode_time(self):
  r=self.run_restore();self.assertTrue(r['outputAndParentFDAnchored']);p=self.output/'Assets/a.bin';self.assertEqual(b'bounded test payload',p.read_bytes());self.assertEqual(0o600,p.stat().st_mode&0o777);self.assertEqual(123000000000,p.stat().st_mtime_ns)
 def test_parent_replacement_during_validation_no_output(self):
  def mutate(*a,**k):self.parent.rename(self.base/'held');self.parent.mkdir();return({}, {}, {}, {}, {})
  with patch.object(n.cr,'validate_point',mutate),self.assertRaises(Exception):self.run_restore()
  self.assertFalse(self.output.exists());self.assertFalse((self.base/'held/out').exists())
 def test_output_replacement_keeps_writes_in_original_fd(self):
  original=fd_tree.read_owned;changed=False
  def mutate(*a,**k):
   nonlocal changed
   if not changed:self.output.rename(self.parent/'held');self.output.mkdir();changed=True
   return original(*a,**k)
  with patch.object(n.fd_tree if hasattr(n,'fd_tree')else fd_tree,'read_owned',mutate),self.assertRaises(Exception):self.run_restore()
  self.assertFalse((self.output/'Assets/a.bin').exists());self.assertEqual(b'bounded test payload',(self.parent/'held/Assets/a.bin').read_bytes())
 def test_component_symlink_is_not_followed(self):
  root=self.base/'walk';root.mkdir();outside=self.base/'outside';outside.mkdir();(outside/'data').write_bytes(b'not read');(root/'link').symlink_to(outside,target_is_directory=True);fd=os.open(root,fd_tree.FLAGS)
  try:
   with self.assertRaises(Exception):fd_tree.read_owned(fd,'link/data')
  finally:os.close(fd)
if __name__=='__main__':unittest.main()
