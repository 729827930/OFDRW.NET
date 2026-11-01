import unittest,tempfile,sys,hashlib,json,os
from pathlib import Path
from unittest.mock import patch
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'scripts'))
import serial_evidence_restore as s
class SerialEvidence(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory(prefix='serial-evidence108-',dir=R/'artifacts');self.root=Path(self.tmp.name);self.out=self.root/'out';self.proofs=self.root/'proofs';self.out.mkdir();self.proofs.mkdir();self.data={'nested/a':b'content','b':b'content','empty':b''};self.index={n:dict(bytes=len(b),sha256=hashlib.sha256(b).hexdigest())for n,b in self.data.items()}
    def tearDown(self):self.tmp.cleanup()
    def run_restore(self,payload=None):return s.restore(self.index,payload or(lambda n,e:self.data[n]),self.out,self.proofs,expected_output_parent=s.cap.directory_identity(self.out),expected_proof_parent=s.cap.directory_identity(self.proofs))
    def test_actual_restore_and_closed_retirement(self):
        r=self.run_restore();self.assertTrue(r['passed']);self.assertTrue(r['everyLogicalPathActuallyRehydratedExactlyOnce']);self.assertEqual(3,r['plan']['files']);self.assertEqual([],list(self.out.iterdir()));self.assertEqual(2,len(list(self.proofs.iterdir())))
    def test_explicit_oversize_single_group_and_full_union(self):
        index={'a':dict(bytes=2*s.M,sha256='1'*64),'b':dict(bytes=1,sha256='2'*64)};groups,p=s.plan(index,s.M);self.assertEqual([['a'],['b']],[list(g)for g in groups]);self.assertEqual(2*s.M,p['maxGroupRawBytes'])
    def test_malicious_paths_shapes_and_bounds(self):
        for index in [{'../escape':self.index['b']},{'a':self.index['b'],'a/b':self.index['b']},{'a':dict(bytes=True,sha256='0'*64)},{'a':dict(bytes=64*s.M+1,sha256='0'*64)},{'a':dict(bytes=0,sha256='Z'*64)}]:
            with self.assertRaises(Exception):s.plan(index)
    def test_wrong_payload_preserves_output_without_retirement(self):
        with self.assertRaises(ValueError):self.run_restore(lambda n,e:b'wrong')
        self.assertTrue((self.out/'cohort-0000').exists());self.assertFalse(list(self.out.glob('retired-*')))
    def test_existing_output_and_symlink_not_selected(self):
        (self.out/'cohort-0000').symlink_to('/NEVER-READ-THIS')
        with self.assertRaises(ValueError):self.run_restore()
        self.assertTrue((self.out/'cohort-0000').is_symlink())
    def test_proof_replacement_refuses_before_deletion(self):
        original=s.durable
        def replaced(fd,name,value):
            result=original(fd,name,value)
            if name.endswith('-proof.json'):
                p=self.proofs/name;p.rename(self.proofs/'held-proof');p.write_text('replacement')
            return result
        with patch.object(s,'durable',side_effect=replaced),self.assertRaises(ValueError):self.run_restore()
        self.assertTrue((self.out/'cohort-0000').exists());self.assertTrue((self.out/'cohort-0000/nested/a').exists())
    def test_identity_and_reserve_refuse_before_output(self):
        with self.assertRaises(ValueError):s.restore(self.index,lambda n,e:self.data[n],self.out,self.proofs,expected_output_parent=(0,0),expected_proof_parent=s.cap.directory_identity(self.proofs))
        with patch.object(s.shutil,'disk_usage',return_value=type('D',(),{'free':128*s.M})()),self.assertRaises(ValueError):self.run_restore()
        self.assertEqual([],list(self.out.iterdir()))
    def test_generated_metadata_mode_and_no_extra_guard(self):
        original=s.inventory;calls=0
        def changed(fd,index,links):
            nonlocal calls
            result=original(fd,index,links);calls+=1
            if calls==1:
                (self.out/'cohort-0000/b').write_bytes(b'changed')
            return result
        with patch.object(s,'inventory',side_effect=changed),self.assertRaises(ValueError):self.run_restore()
        self.assertTrue((self.out/'cohort-0000').exists())
    def test_second_cohort_capacity_loss_refuses_before_creation(self):
        data={'a':b'a'*s.M,'b':b'b'*s.M};index={n:dict(bytes=len(b),sha256=hashlib.sha256(b).hexdigest())for n,b in data.items()}
        def capacity(path):return type('D',(),{'free':128*s.M if(self.proofs/'cohort-0000-retirement.json').exists()else 1024*s.M})()
        with patch.object(s.shutil,'disk_usage',side_effect=capacity),self.assertRaises(ValueError):s.restore(index,lambda n,e:data[n],self.out,self.proofs,expected_output_parent=s.cap.directory_identity(self.out),expected_proof_parent=s.cap.directory_identity(self.proofs),cohort_bytes=s.M)
        self.assertTrue((self.proofs/'cohort-0000-retirement.json').exists());self.assertEqual([],list(self.out.iterdir()))
    def test_proof_volume_capacity_checked_before_output(self):
        def capacity(path):return type('D',(),{'free':128*s.M if Path(path)==self.proofs else 1024*s.M})()
        with patch.object(s.shutil,'disk_usage',side_effect=capacity),self.assertRaises(ValueError):self.run_restore()
        self.assertEqual([],list(self.out.iterdir()))
