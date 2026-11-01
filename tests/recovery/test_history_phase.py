"""Small rejection and successful reconstruction controls for history phasing."""
from pathlib import Path
import sys,os,tempfile,hashlib,unittest,json,subprocess
from contextlib import ExitStack
from unittest.mock import patch
R=Path(__file__).resolve().parents[2];sys.path.insert(0,str(R/'scripts'))
import retire_restored_history as phase
import fd_tree

class HistoryPhase(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory(prefix='history-phase104-',dir=R/'artifacts');self.root=Path(self.temp.name);(self.root/'nested').mkdir();(self.root/'nested/a').write_bytes(b'exact');self.index={'nested/a':dict(bytes=5,sha256=hashlib.sha256(b'exact').hexdigest())}
    def tearDown(self):self.temp.cleanup()
    def check(self,links=None):
        fd=os.open(self.root,fd_tree.FLAGS)
        try:return phase.inventory(fd,self.index,links or {})
        finally:os.close(fd)
    def test_exact_regular_tree_and_state_digest(self):
        a=self.check();self.assertEqual({'nested/a'},set(a[0]));self.assertEqual({'','nested'},set(a[1]));self.assertEqual(phase.state_digest(a),phase.state_digest(self.check()))
    def test_optimized_entry_refuses_before_any_run(self):
        p=subprocess.run([sys.executable,'-O','-B','-c',"import sys;sys.path.insert(0,'scripts');import retire_restored_history"],cwd=R,capture_output=True)
        self.assertNotEqual(0,p.returncode);self.assertIn(b'Optimized history retirement is forbidden',p.stderr)
    def test_missing_extra_and_corrupt_bytes_refuse(self):
        (self.root/'extra').write_bytes(b'x')
        with self.assertRaises(ValueError):self.check()
        (self.root/'extra').unlink();(self.root/'nested/a').write_bytes(b'wrong')
        with self.assertRaises(ValueError):self.check()
        (self.root/'nested/a').unlink()
        with self.assertRaises(ValueError):self.check()
    def test_links_and_fifo_refuse_without_follow_or_block(self):
        p=self.root/'nested/a';p.unlink();p.symlink_to('/DO-NOT-READ')
        with self.assertRaises(ValueError):self.check()
        p.unlink();os.mkfifo(p)
        with self.assertRaises(ValueError):self.check()
    def test_external_hardlink_not_implicitly_admitted(self):
        os.link(self.root/'nested/a',self.root/'alias')
        with self.assertRaises(ValueError):self.check()

class HistoryLifecycle(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory(prefix='history-lifecycle104-',dir=R/'artifacts');self.S=Path(self.tmp.name);self.L=self.S/'local-increment-104';self.C=self.S/'checkpoints/capsule-104';self.H=self.S/'restore-work-104';self.P=self.H/'project';self.A=self.P/'artifacts';self.E=self.A/'samples'
        for p in [self.L,self.C/'delivery',self.E]:p.mkdir(parents=True)
        (self.E/'a.bin').write_bytes(b'exact');self.index={'a.bin':dict(bytes=5,sha256=hashlib.sha256(b'exact').hexdigest())};self.source=dict(commit='1'*40,tree='2'*40,trackedFiles=1);self.plan=dict(batch=104,paths=dict(local=str(self.L),checkpoint=str(self.C),functional=str(self.H)),identities=dict(local=list(phase.cap.directory_identity(self.L)),checkpoint=list(phase.cap.directory_identity(self.C))))
        self.put(self.C/'point-canonical.json',dict(source=self.source));self.put(self.L/'restore-lifecycle.json',dict(phase='full-restore-closed-before-SDK',allManagedConsumersClosed=True,SDKConsumersStarted=False,createdByClosedManagedRestore=True,allHandlesClosed=True,source=self.source,rootIdentity=list(phase.cap.directory_identity(self.H)),sourceIdentity=list(phase.cap.directory_identity(self.P)),artifactsIdentity=list(phase.cap.directory_identity(self.A)),historicalRootIdentity=list(phase.cap.directory_identity(self.E))))
        self.put(self.L/'restore-report.json',dict(integrityVerified=True,commit=self.source['commit'],trackedFiles=1,allOriginalLogicalBytesActuallyMaterialized=True,originalDiskArchiveFallback=False,evidenceEntries=1))
        class Store:
            def __init__(self,*a):pass
            def __enter__(self):return self
            def __exit__(self,*a):pass
        self.stack=ExitStack();self.stack.enter_context(patch.object(phase.run_paths,'validate',return_value=self.plan));self.stack.enter_context(patch.object(phase.cr,'load_point',return_value=({},{})));self.stack.enter_context(patch.object(phase.cap,'Store',Store));self.stack.enter_context(patch.object(phase.cr,'validate_point',return_value=({},self.index,{},{},{})));self.stack.enter_context(patch.object(phase.cr.c.old,'source_check',return_value=(1,5)));self.stack.enter_context(patch.object(phase.cr.rc,'git',return_value=b''))
    def tearDown(self):self.stack.close();self.tmp.cleanup()
    def put(self,p,x):p.write_text(json.dumps(x)+'\n')
    def approve(self):
        ref=phase.run(self.S,self.plan);self.put(self.C/'delivery/history-retirement-review.json',dict(passed=True,inspection=ref,helperSHA256=phase.cap.rc.digest_file(Path(phase.__file__))));return ref
    def test_whole_small_retirement_requires_exact_approval(self):
        self.approve();r=phase.run(self.S,self.plan,retire=True);self.assertFalse(self.E.exists());self.assertTrue(self.P.exists());v=json.loads(phase.cap.checked(self.S,r).read_text());self.assertTrue(v['passed']);self.assertEqual(1,v['files'])
    def test_final_phase_preserves_candidate_inputs(self):
        for src,dest in [(self.C/'point-canonical.json',self.C/'point-delivery.json'),(self.L/'restore-report.json',self.L/'restore-report-final.json'),(self.L/'restore-lifecycle.json',self.L/'restore-lifecycle-final.json')]:dest.write_bytes(src.read_bytes())
        ref=phase.run(self.S,self.plan,phase_name='final');self.put(self.C/'delivery/history-retirement-review-final.json',dict(passed=True,inspection=ref,helperSHA256=phase.cap.rc.digest_file(Path(phase.__file__))));phase.run(self.S,self.plan,retire=True,phase_name='final');self.assertTrue((self.L/'historical-retirement-final.json').exists());self.assertFalse((self.L/'historical-retirement.json').exists());self.assertTrue((self.C/'point-canonical.json').exists())
    def test_unknown_phase_refuses_before_any_metadata(self):
        with self.assertRaises(ValueError):phase.run(self.S,{},phase_name='../other')
    def test_missing_or_wrong_approval_keeps_original(self):
        phase.run(self.S,self.plan)
        with self.assertRaises(FileNotFoundError):phase.run(self.S,self.plan,retire=True)
        self.put(self.C/'delivery/history-retirement-review.json',dict(passed=True,inspection={},helperSHA256='wrong'))
        with self.assertRaises(ValueError):phase.run(self.S,self.plan,retire=True)
        self.assertEqual(b'exact',(self.E/'a.bin').read_bytes())
    def test_original_root_identity_and_closed_phase_required(self):
        life=json.loads((self.L/'restore-lifecycle.json').read_text());life['historicalRootIdentity']=[0,0];self.put(self.L/'restore-lifecycle.json',life)
        with self.assertRaises(ValueError):phase.run(self.S,self.plan)
        life['SDKConsumersStarted']=True;self.put(self.L/'restore-lifecycle.json',life)
        with self.assertRaises(ValueError):phase.run(self.S,self.plan)
        self.assertTrue(self.E.exists())
    def test_reserved_result_replacement_before_rmtree_refuses(self):
        self.approve();original=phase.inventory;calls=0
        def change(*a):
            nonlocal calls
            result=original(*a);calls+=1
            if calls==3:
                p=self.L/'historical-retirement.json';p.rename(self.L/'held-result.json');p.write_text('replacement')
            return result
        with patch.object(phase,'inventory',side_effect=change),self.assertRaises(ValueError):phase.run(self.S,self.plan,retire=True)
        owned=list(self.A.glob('retire-history-104-*/tree/a.bin'));self.assertEqual(1,len(owned));self.assertEqual(b'exact',owned[0].read_bytes())
    def test_quarantined_named_tree_replacement_does_not_delete_it(self):
        self.approve();original=phase.inventory;calls=0
        def change(*a):
            nonlocal calls
            result=original(*a);calls+=1
            if calls==3:
                tree=next(self.A.glob('retire-history-104-*/tree'));tree.rename(self.A/'held-original');tree.mkdir();(tree/'sentinel').write_bytes(b'do not delete')
            return result
        with patch.object(phase,'inventory',side_effect=change),self.assertRaises(ValueError):phase.run(self.S,self.plan,retire=True)
        self.assertEqual(b'exact',(self.A/'held-original/a.bin').read_bytes());self.assertEqual(b'do not delete',next(self.A.glob('retire-history-104-*/tree/sentinel')).read_bytes())

if __name__=='__main__':unittest.main()
