"""Real source-first recovery plus early admission/unsafe-checkout controls."""
from pathlib import Path
import copy, hashlib, json, os, shutil, sys, unittest
from unittest.mock import patch
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts'))
import staged_source_restore as staged
import capsule_recovery as cr
import test_capsule_recovery as fixture


class SourceFirstTests(unittest.TestCase):
    def setUp(self):
        fixture.CapsuleRecovery.setUp(self)

    def tearDown(self):
        fixture.CapsuleRecovery.tearDown(self)

    def test_actual_source_and_all_original_bytes(self):
        for ref in self.base_refs:
            (self.store / ref['path']).unlink()
        out = self.root / 'staged'
        result = cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertTrue(result['integrityVerified'])
        self.assertIsNone(result['persistentRecoveryPeakBudgetBytes'])
        self.assertEqual(result['sourceFirstAdmission']['reserveBytes'], 128 * staged.M)
        self.assertEqual([s['stage'] for s in result['sourceFirstAdmission']['stages']],
                         ['before-clone', 'before-checkout', 'before-evidence'])
        self.assertEqual((out / 'project/hello.txt').read_bytes(), b'original source\n')
        self.assertEqual((out / 'project/artifacts/samples/sample/b.txt').read_bytes(), b'A' * 8192)
        self.assertFalse(list(self.root.glob('.capsule-source-first-*')))

    def test_low_source_admission_no_clone_no_destination(self):
        out = self.root / 'low'
        fake = shutil._ntuple_diskusage(1000 * staged.M, 500 * staged.M, 500 * staged.M)
        with patch.object(staged.shutil, 'disk_usage', return_value=fake), \
             patch.object(cr.rc, 'git', wraps=cr.rc.git) as git:
            with self.assertRaisesRegex(cr.rc.RecoveryError, 'before-clone'):
                cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertFalse(out.exists())
        self.assertFalse(list(self.root.glob('.capsule-source-first-*')))
        self.assertFalse(any('clone' in args.args[0] for args in git.call_args_list))

    def test_checkout_admission_keeps_diagnostic_no_success(self):
        out = self.root / 'low-checkout'
        real = shutil.disk_usage(self.root)
        fake = shutil._ntuple_diskusage(real.total, real.used, 129 * staged.M)
        with patch.object(staged.shutil, 'disk_usage', side_effect=[real, fake]):
            with self.assertRaisesRegex(cr.rc.RecoveryError, 'before-checkout'):
                cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertFalse(out.exists())
        scratch, = self.root.glob('.capsule-source-first-*')
        self.assertFalse((scratch / 'project/hello.txt').exists())
        self.assertFalse(json.loads((scratch / 'incomplete-source-stage.json').read_text())['passed'])

    def test_last_admission_before_materialization(self):
        out = self.root / 'low-evidence'
        real = shutil.disk_usage(self.root)
        fake = shutil._ntuple_diskusage(real.total, real.used, 128 * staged.M)
        with patch.object(staged.shutil, 'disk_usage', side_effect=[real, real, fake]):
            with self.assertRaisesRegex(cr.rc.RecoveryError, 'before-evidence'):
                cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertFalse(out.exists())
        scratch, = self.root.glob('.capsule-source-first-*')
        self.assertEqual((scratch / 'project/hello.txt').read_bytes(), b'original source\n')

    def test_wrong_tree_no_checkout(self):
        point = copy.deepcopy(self.point); point['source']['tree'] = '0' * 40
        out = self.root / 'bad-tree'
        with self.assertRaisesRegex(cr.rc.RecoveryError, 'tree identity'):
            cr.restore_point(self.store, point, out, source_first=True)
        self.assertFalse(out.exists())
        scratch, = self.root.glob('.capsule-source-first-*')
        self.assertFalse((scratch / 'project/hello.txt').exists())

    def test_replaced_output_cannot_redirect_source_rename(self):
        out = self.root / 'replaced-output'; outside = self.root / 'outside'; outside.mkdir()
        real_mkdir = os.mkdir
        def substitute(name, *args, **kwargs):
            value = real_mkdir(name, *args, **kwargs)
            if name == out.name:
                out.rename(self.root / 'original-output')
                out.symlink_to(outside, target_is_directory=True)
            return value
        with patch.object(staged.os, 'mkdir', side_effect=substitute):
            with self.assertRaises((cr.rc.RecoveryError, OSError)):
                cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertFalse((outside / 'project').exists())

    def test_replaced_project_after_validation_cannot_be_moved(self):
        out = self.root / 'project-race'; outside = self.root / 'outside'; outside.mkdir()
        original = cr.c.old.source_check
        def substitute(project, source):
            result = original(project, source)
            project.rename(project.parent / 'original-project')
            project.symlink_to(outside, target_is_directory=True)
            return result
        with patch.object(cr.c.old, 'source_check', side_effect=substitute):
            with self.assertRaises((cr.rc.RecoveryError, OSError)):
                cr.restore_point(self.store, self.point, out, source_first=True)
        self.assertFalse(out.exists())
        self.assertFalse(list(outside.iterdir()))

    def test_substituted_diagnostic_temp_is_not_written(self):
        out = self.root / 'diagnostic-race'
        def substitute(*args):
            scratch, = self.root.glob('.capsule-source-first-*')
            scratch.rename(self.root / 'original-temp')
            scratch.mkdir()
            raise cr.rc.RecoveryError('injected diagnostic binding change')
        with patch.object(staged, 'tree_budget', side_effect=substitute):
            with self.assertRaisesRegex(cr.rc.RecoveryError, 'injected diagnostic'):
                cr.restore_point(self.store, self.point, out, source_first=True)
        scratch, = self.root.glob('.capsule-source-first-*')
        self.assertFalse(list(scratch.iterdir()))
        self.assertFalse(out.exists())

    def test_unsafe_encoding_real_git_tree_refused_before_checkout(self):
        repo = self.root / 'source'
        (repo / '.gitattributes').write_text('hello.txt working-tree-encoding=UTF-16\n')
        cr.rc.git(['add', '.gitattributes'], repo)
        cr.rc.git(['-c', 'user.name=fixture', '-c', 'user.email=fixture@example.invalid',
                   'commit', '-m', 'unsafe checkout encoding fixture'], repo)
        bundle = self.store / 'changed.bundle'
        cr.rc.git(['bundle', 'create', bundle, 'HEAD'], repo)
        point = copy.deepcopy(self.point)
        point['source'] = dict(file=cr.c.old.reference(self.store, bundle),
            commit=cr.rc.git(['rev-parse', 'HEAD'], repo).decode().strip(),
            tree=cr.rc.git(['rev-parse', 'HEAD^{tree}'], repo).decode().strip(), trackedFiles=2)
        out = self.root / 'encoding'
        with self.assertRaisesRegex(cr.rc.RecoveryError, 'checkout transform'):
            cr.restore_point(self.store, point, out, source_first=True)
        self.assertFalse(out.exists())
        scratch, = self.root.glob('.capsule-source-first-*')
        self.assertFalse((scratch / 'project/hello.txt').exists())


class TreeAdmissionTests(unittest.TestCase):
    def row(self, name='a.txt', size=1, mode='100644', kind='blob'):
        return f'{mode} {kind} {"a"*40} {size}\t{name}\0'.encode()

    def test_regular_tree_budget(self):
        entries, v = staged.tree_budget(self.row('nested/a.txt', 4097), {'trackedFiles': 1})
        self.assertEqual(entries, {'nested/a.txt': 4097})
        self.assertEqual(v['checkoutAllocationCeilingBytes'], 16384)

    def test_unsafe_or_conflicting_tree(self):
        for raw in [self.row('../escape'), self.row('artifacts/data'), self.row('.gitmodules'),
                    self.row('a/.git/config'), self.row(mode='120000'), self.row(mode='160000', kind='commit'),
                    self.row(size=64*staged.M+1), self.row()[:-1], self.row()+self.row(),
                    self.row('a')+self.row('a/child')]:
            with self.subTest(raw=raw[:120]), self.assertRaises((cr.rc.RecoveryError, ValueError)):
                staged.tree_budget(raw, {'trackedFiles': 1})

    def test_total_raw_budget_and_count(self):
        raw = b''.join(self.row(str(i), 64*staged.M) for i in range(9))
        with self.assertRaisesRegex(cr.rc.RecoveryError, 'budget'):
            staged.tree_budget(raw, {'trackedFiles': 9})
        with self.assertRaisesRegex(cr.rc.RecoveryError, 'count'):
            staged.tree_budget(self.row(), {'trackedFiles': 2})

    def test_attribute_transform_guard(self):
        for attr, value in [('filter','custom'), ('ident','set'), ('working-tree-encoding','UTF-16'), ('eol','crlf')]:
            with self.subTest(attr=attr), self.assertRaises(cr.rc.RecoveryError):
                staged.attributes_safe(f'a.txt\0{attr}\0{value}\0'.encode(), {'a.txt'})
        staged.attributes_safe(b'a.txt\0text\0auto\0a.txt\0eol\0lf\0a.txt\0filter\0unset\0', {'a.txt'})


if __name__ == '__main__':
    unittest.main()
