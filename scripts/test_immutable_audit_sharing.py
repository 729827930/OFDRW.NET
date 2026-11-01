"""Adversarial tests for explicit restore-local immutable-report sharing."""
import hashlib
import os
from pathlib import Path
import tempfile
import unittest
import immutable_audit_sharing as sharing


class AuditSharingTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='ofdrw-audit-sharing-')
        self.root = Path(self.temp.name) / 'samples'
        self.root.mkdir()
        self.data = b'{"original":"read-only historical report"}\n'
        e = dict(bytes=len(self.data), sha256=hashlib.sha256(self.data).hexdigest())
        self.a = 'increment-36/upstream/history-audit/a.json'
        self.b = 'increment-36/upstream/history-audit/b.json'
        self.other = 'increment-36/consumer/Program.cs'
        self.index = {n: dict(e) for n in (self.a, self.b, self.other)}

    def tearDown(self):
        for m in getattr(self, 'materializers', []):
            m.close()
        self.temp.cleanup()

    def materializer(self, index=None):
        m = sharing.Materializer(self.root, self.index if index is None else index)
        if not hasattr(self, 'materializers'):
            self.materializers = []
        self.materializers.append(m)
        return m

    def create(self):
        m = self.materializer()
        for name in self.index:
            m.write(name, self.data)
        return m

    def test_exact_local_readonly_group_other_path_independent(self):
        m = self.create()
        r = m.verify()
        self.assertEqual((r['groupsVerified'], r['logicalPathsShared']), (1, 2))
        self.assertEqual((self.root/self.a).stat().st_ino, (self.root/self.b).stat().st_ino)
        self.assertNotEqual((self.root/self.a).stat().st_ino, (self.root/self.other).stat().st_ino)
        self.assertEqual((self.root/self.other).stat().st_nlink, 1)

    def test_external_alias_refused(self):
        m = self.create()
        os.link(self.root/self.a, Path(self.temp.name)/'outside')
        with self.assertRaisesRegex(ValueError, 'external alias'):
            m.verify()

    def test_external_alias_before_second_write_refused(self):
        m = self.materializer()
        m.write(self.a, self.data)
        os.link(self.root/self.a, Path(self.temp.name)/'outside')
        with self.assertRaisesRegex(ValueError, 'external alias'):
            m.write(self.b, self.data)

    def test_changed_payload_refused(self):
        m = self.materializer()
        with self.assertRaisesRegex(ValueError, 'digest'):
            m.write(self.a, b'changed')

    def test_preexisting_destination_refused(self):
        m = self.materializer()
        m.write(self.a, self.data)
        with self.assertRaises(FileExistsError):
            m.write(self.a, self.data)

    def test_symlink_parent_refused(self):
        m = self.materializer()
        (self.root/'increment-36').symlink_to(Path(self.temp.name), target_is_directory=True)
        with self.assertRaises(OSError):
            m.write(self.a, self.data)

    def test_nonempty_root_refused(self):
        (self.root/'existing').write_bytes(b'unique')
        with self.assertRaisesRegex(ValueError, 'fresh empty'):
            sharing.Materializer(self.root, self.index)

    def test_traversal_refused(self):
        m = self.materializer()
        with self.assertRaisesRegex(ValueError, 'Unsafe'):
            m.write('../outside', self.data)

    def test_missing_alias_refused(self):
        m = self.create()
        (self.root/self.b).unlink()
        with self.assertRaises((ValueError, FileNotFoundError)):
            m.verify()

    def test_hash_drift_refused(self):
        m = self.create()
        # A buggy writer replaces its pathname; it cannot mutate the other
        # read-only alias. No permission or ownership changes are needed.
        (self.root/self.a).unlink()
        (self.root/self.a).write_bytes(b'changed')
        with self.assertRaisesRegex(ValueError, 'drift'):
            m.verify()

    def test_no_selection_does_not_share_other_sample(self):
        m = self.materializer({self.other: self.index[self.other]})
        m.write(self.other, self.data)
        self.assertEqual(m.verify()['groupsVerified'], 0)
        self.assertEqual((self.root/self.other).stat().st_nlink, 1)

    def test_root_replacement_rejected_without_writing_replacement(self):
        m = self.materializer()
        moved = self.root.with_name('original')
        self.root.rename(moved)
        self.root.mkdir()
        with self.assertRaisesRegex(ValueError, 'root changed'):
            m.write(self.a, self.data)
        self.assertEqual(list(self.root.iterdir()), [])

    def test_extra_alias_name_not_added_to_frozen_plan(self):
        m = self.materializer()
        for name in self.index:
            m.write(name, self.data)
        extra = 'increment-999/upstream/history-audit/native.json'
        m.write(extra, self.data)
        self.assertEqual((self.root/extra).stat().st_nlink, 1)
        self.assertEqual(m.verify()['logicalPathsShared'], 2)


if __name__ == '__main__':
    unittest.main()
