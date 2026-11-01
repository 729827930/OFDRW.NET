"""Opt-in restore-local sharing, restricted to frozen historical audit JSON.

No source, native snapshot, provider or other-sample inode is shared. All writes
are anchored to held directory descriptors; a replaced pathname is rejected.
"""
from pathlib import Path
from contextlib import contextmanager
import collections
import hashlib
import os
import re
import stat

POLICY = 'restore-local-readonly-frozen-history-audit-json-v1'
PATTERN = re.compile(r'increment-[0-9]+/upstream/history-audit/[^/]+\.json\Z')
DIR_FLAGS = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW


def require(value, message):
    if not value:
        raise ValueError(message)


def groups(frozen_index):
    selected = collections.defaultdict(list)
    for name, entry in frozen_index.items():
        if PATTERN.fullmatch(name):
            require(all(p not in ('', '.', '..') for p in name.split('/')), 'Unsafe audit path')
            selected[(entry['sha256'], entry['bytes'])].append(name)
    return [dict(sha256=d, bytes=size, paths=names)
            for (d, size), names in selected.items() if len(names) > 1]


class Materializer:
    def __init__(self, root, frozen_index):
        self.root = Path(root)
        require(self.root.resolve(strict=True) == self.root, 'Noncanonical sharing root')
        require(not any(self.root.iterdir()), 'Sharing requires a fresh empty evidence root')
        self.root_fd = os.open(self.root, DIR_FLAGS)
        try:
            self.identity = self._id(os.fstat(self.root_fd))
            self._root_live()
            self.groups = groups(frozen_index)
            self.by_path = {n: g for g in self.groups for n in g['paths']}
            self.first = {}
        except BaseException:
            self.close()
            raise

    @staticmethod
    def _id(s):
        return [s.st_dev, s.st_ino]

    def close(self):
        if self.root_fd is not None:
            os.close(self.root_fd)
            self.root_fd = None

    def __enter__(self):
        return self

    def __exit__(self, *args):
        self.close()

    def _root_live(self):
        s = self.root.lstat()
        require(self.root.resolve(strict=True) == self.root and stat.S_ISDIR(s.st_mode)
                and self._id(s) == self.identity
                and self._id(os.fstat(self.root_fd)) == self.identity, 'Sharing root changed')

    @contextmanager
    def _parent(self, name, create=False):
        self._root_live()
        p = Path(name)
        require(not p.is_absolute() and all(x not in ('', '.', '..') for x in name.split('/')),
                'Unsafe materialization path')
        fd = os.dup(self.root_fd)
        try:
            for component in p.parts[:-1]:
                if create:
                    try:
                        os.mkdir(component, dir_fd=fd)
                    except FileExistsError:
                        pass
                next_fd = os.open(component, DIR_FLAGS, dir_fd=fd)
                os.close(fd)
                fd = next_fd
            self._root_live()
            yield fd, p.name
            self._root_live()
            # Re-walk the named parents, detecting replacement during an action.
            check = os.dup(self.root_fd)
            try:
                for component in p.parts[:-1]:
                    next_fd = os.open(component, DIR_FLAGS, dir_fd=check)
                    os.close(check)
                    check = next_fd
                require(self._id(os.fstat(check)) == self._id(os.fstat(fd)), 'Audit parent changed')
            finally:
                os.close(check)
        finally:
            os.close(fd)

    def write(self, name, data):
        g = self.by_path.get(name)
        if g:
            require(len(data) == g['bytes'] and hashlib.sha256(data).hexdigest() == g['sha256'],
                    'Shared payload digest mismatch')
        with self._parent(name, create=True) as (parent_fd, leaf):
            key = (g['sha256'], g['bytes']) if g else None
            if g is None or key not in self.first:
                mode = 0o400 if g else 0o666
                fd = os.open(leaf, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                             mode, dir_fd=parent_fd)
                with os.fdopen(fd, 'wb') as stream:
                    stream.write(data)
                s = os.stat(leaf, dir_fd=parent_fd, follow_symlinks=False)
                require(stat.S_ISREG(s.st_mode) and s.st_nlink == 1, 'Initial evidence inode')
                if g:
                    require(stat.S_IMODE(s.st_mode) == 0o400, 'Initial audit mode')
                    self.first[key] = (name, self._id(s))
                return
            source_name, identity = self.first[key]
            with self._parent(source_name) as (source_parent_fd, source_leaf):
                fd = os.open(source_leaf, os.O_RDONLY | os.O_NOFOLLOW, dir_fd=source_parent_fd)
                try:
                    s = os.fstat(fd)
                    named = os.stat(source_leaf, dir_fd=source_parent_fd, follow_symlinks=False)
                    require(self._id(s) == self._id(named) == identity and stat.S_ISREG(s.st_mode)
                            and stat.S_IMODE(s.st_mode) == 0o400 and s.st_nlink < len(g['paths']),
                            'Shared source changed or external alias')
                    os.link(source_leaf, leaf, src_dir_fd=source_parent_fd,
                            dst_dir_fd=parent_fd, follow_symlinks=False)
                    actual = os.stat(leaf, dir_fd=parent_fd, follow_symlinks=False)
                    require(self._id(actual) == identity and actual.st_nlink == s.st_nlink+1,
                            'Audit link identity changed')
                finally:
                    os.close(fd)

    def verify(self):
        self._root_live()
        records = []
        for g in self.groups:
            identities = set()
            for name in g['paths']:
                with self._parent(name) as (parent_fd, leaf):
                    fd = os.open(leaf, os.O_RDONLY | os.O_NOFOLLOW, dir_fd=parent_fd)
                    try:
                        s = os.fstat(fd)
                        require(stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode) == 0o400
                                and s.st_nlink == len(g['paths']) and s.st_size == g['bytes'],
                                'Shared audit drift, write permission or external alias')
                        with os.fdopen(fd, 'rb', closefd=False) as stream:
                            data = stream.read(g['bytes']+1)
                        after = os.fstat(fd)
                        named = os.stat(leaf, dir_fd=parent_fd, follow_symlinks=False)
                        require(self._id(s) == self._id(after) == self._id(named)
                                and s.st_nlink == after.st_nlink == named.st_nlink
                                and s.st_mtime_ns == after.st_mtime_ns == named.st_mtime_ns
                                and hashlib.sha256(data).hexdigest() == g['sha256'], 'Shared audit drift')
                        identities.add(tuple(self._id(s)))
                    finally:
                        os.close(fd)
            require(len(identities) == 1, 'Audit group not shared exactly')
            records.append(dict(g, identity=list(next(iter(identities)))))
        require(len({tuple(g['identity']) for g in records}) == len(records),
                'Different audit groups alias')
        self._root_live()
        return dict(policy=POLICY, root=str(self.root), rootIdentity=self.identity,
                    groups=records, groupsVerified=len(records),
                    logicalPathsShared=sum(len(g['paths']) for g in records),
                    fileAllocationCeilingSaved=sum((len(g['paths'])-1)*
                        ((g['bytes']+4095)//4096*4096) for g in records),
                    sourceNativeProvidersAdditionalAliasesAndOtherSamplesShared=False,
                    allAliasesLocalReadOnlyAndExact=True)


def verify_existing(root, frozen_index):
    """Read-only revalidation after consumers; never enables an existing writer."""
    verifier = object.__new__(Materializer)
    verifier.root = Path(root)
    verifier.root_fd = os.open(verifier.root, DIR_FLAGS)
    try:
        verifier.identity = verifier._id(os.fstat(verifier.root_fd))
        verifier.groups = groups(frozen_index)
        result = verifier.verify()
        result['writesPerformed'] = False
        return result
    finally:
        verifier.close()
