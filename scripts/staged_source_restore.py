"""Opt-in source-first admission for a same-volume capsule restore.

The historical 656 MiB admission path is unchanged. This path spends that
source-stage budget first, then charges the still-missing evidence against
actual remaining free space. It does not shrink the 128 MiB reserve.
"""
from pathlib import Path
import json, os, shutil, stat, tempfile
import compact_recovery as c

rc = c.rc
M = rc.M
RESERVE = 128 * M
METADATA = 16 * M


def tree_budget(raw, source):
    """Validate the complete Git tree before any source blob is checked out."""
    rc.require(raw.endswith(b'\0'), 'Source tree must be NUL terminated')
    entries = {}; directories = {'.'}; total = allocation = 0
    for row in raw[:-1].split(b'\0'):
        header, name = row.split(b'\t', 1)
        mode, kind, oid, size = header.split()
        name = name.decode('utf-8', errors='strict'); path = rc.relative(name)
        rc.require(kind == b'blob' and mode in (b'100644', b'100755')
                   and len(oid) == 40 and all(x in b'0123456789abcdef' for x in oid),
                   'Nonregular source tree entry')
        rc.require(name not in entries and path.parts[0].casefold() != 'artifacts'
                   and all(p.casefold() not in ('.git', '.gitmodules') for p in path.parts),
                   'Reserved or duplicate source path')
        rc.require(size.isdigit(), 'Invalid source blob size')
        length = rc.integer(int(size), 64 * M)
        entries[name] = length; total += length
        rc.require(len(entries) <= 10000 and total <= 512 * M, 'Source tree budget')
        allocation += (length + 4095) // 4096 * 4096
        directories.update(str(p) for p in path.parents)
    rc.require(len(entries) == source['trackedFiles'], 'Source tree count')
    rc.require(len(directories) <= 65536, 'Source directory budget')
    rc.path_closure(entries)
    return entries, dict(sourceRawBytes=total, sourceFiles=len(entries),
                        checkoutAllocationCeilingBytes=allocation + 4096 * len(directories),
                        sourceParentDirectories=len(directories))


def attributes_safe(raw, names):
    """Reject checkout transforms rather than budgeting compressed blob sizes."""
    if not raw:
        return
    rc.require(raw.endswith(b'\0'), 'Malformed source attributes')
    fields = raw[:-1].split(b'\0')
    rc.require(len(fields) % 3 == 0, 'Malformed source attribute triples')
    for n, key, value in zip(fields[::3], fields[1::3], fields[2::3]):
        rc.require(n.decode('utf-8', errors='strict') in names, 'Unexpected attribute path')
        if key in (b'filter', b'ident', b'working-tree-encoding'):
            rc.require(value == b'unset', 'Source checkout transform unsupported')
        if key == b'eol':
            rc.require(value in (b'lf', b'unset'), 'Source checkout newline transform unsupported')


def stage(store, source, bundle, output, evidence_allocation, parent_identity):
    rc.require(os.statvfs(output.parent).f_frsize == 4096,
               'Source-first restore currently requires 4096 byte filesystem fragments')
    stages = []
    def admit(label, required):
        free = shutil.disk_usage(output.parent).free
        stages.append(dict(stage=label, freeBytes=free, requiredFreeBytes=required))
        rc.require(free > required, 'Source-first ' + label + ' capacity/reserve admission')
    admit('before-clone', max(656 * M, evidence_allocation + RESERVE + METADATA))
    temp = Path(tempfile.mkdtemp(prefix='.capsule-source-first-', dir=output.parent))
    temp_identity = c.parent_identity(temp)
    flags = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW
    parent_fd = os.open(output.parent, flags)
    temp_fd = project_fd = output_fd = None
    project_identity = output_identity = None
    git_options = ['--no-optional-locks', '-c', 'core.attributesFile=/dev/null',
                   '-c', 'core.eol=lf']
    def identity(st):
        rc.require(stat.S_ISDIR(st.st_mode), 'Source-first non-directory binding')
        return st.st_dev, st.st_ino
    def stable(*, moved=False):
        rc.require(c.parent_identity(output.parent) == parent_identity
                   == identity(os.fstat(parent_fd)), 'Source-first parent changed')
        rc.require(identity(os.stat(temp.name, dir_fd=parent_fd, follow_symlinks=False))
                   == temp_identity == identity(os.fstat(temp_fd)), 'Source-first temp changed')
        if project_fd is not None and not moved:
            rc.require(identity(os.stat('project', dir_fd=temp_fd, follow_symlinks=False))
                       == project_identity == identity(os.fstat(project_fd)),
                       'Source-first project changed')
        if output_fd is None:
            rc.require(not output.exists() and not output.is_symlink(), 'Source-first output changed')
        else:
            rc.require(identity(os.stat(output.name, dir_fd=parent_fd, follow_symlinks=False))
                       == output_identity == identity(os.fstat(output_fd)), 'Source-first output changed')
    def git(args, cwd=None):
        stable()
        result = rc.git([*git_options, *args], cwd)
        stable()
        return result
    try:
        temp_fd = os.open(temp.name, flags, dir_fd=parent_fd)
        stable(); project = temp / 'project'
        git(['clone', '--no-local', '--no-hardlinks', '--no-recurse-submodules',
             '--no-checkout', bundle, project])
        project_fd = os.open('project', flags, dir_fd=temp_fd)
        project_identity = identity(os.fstat(project_fd))
        stable()
        rc.require(git(['cat-file', '-t', source['commit']], project).strip() == b'commit',
                   'Source identity is not a commit')
        rc.require(git(['rev-parse', source['commit'] + '^{tree}'], project).decode().strip()
                   == source['tree'], 'Source tree identity')
        entries, budget = tree_budget(git(['ls-tree', '-rz', '--long', source['commit']], project), source)
        # Populate only the index. Attributes are read from that authenticated
        # tree, not from the unrelated live working directory or a new Home.
        git(['read-tree', source['commit']], project)
        names = list(entries)
        for offset in range(0, len(names), 32):
            batch = names[offset:offset + 32]
            attributes_safe(git(['check-attr', '--cached', '-z', '--all', '--', *batch], project), set(batch))
        stable()
        admit('before-checkout', evidence_allocation + budget['checkoutAllocationCeilingBytes']
              + RESERVE + METADATA)
        git(['checkout', '--force', '--detach', source['commit']], project)
        git(['fsck', '--full'], project)
        count, source_bytes = c.old.source_check(project, source)
        c.checked(store, source['file'], 64 * M)
        stable(); admit('before-evidence', evidence_allocation + RESERVE + METADATA)
        os.mkdir(output.name, mode=0o700, dir_fd=parent_fd)
        output_identity = identity(os.stat(output.name, dir_fd=parent_fd, follow_symlinks=False))
        output_fd = os.open(output.name, flags, dir_fd=parent_fd)
        # Identical parent filesystem: rename, never a second source copy.
        stable()
        os.rename('project', 'project', src_dir_fd=temp_fd, dst_dir_fd=output_fd)
        stable(moved=True)
        rc.require(identity(os.stat('project', dir_fd=output_fd, follow_symlinks=False))
                   == project_identity, 'Source-first renamed project identity')
        rc.require(os.listdir(temp_fd) == [], 'Source-first unexpected temporary files')
        os.rmdir(temp.name, dir_fd=parent_fd)
        return count, source_bytes, dict(mode='source-first', reserveBytes=RESERVE,
                metadataAllowanceBytes=METADATA, evidenceAllocationCeilingBytes=evidence_allocation,
                **budget, stages=stages, sameFilesystemSourceRename=True,
                default656MiBPathUnchanged=True, allocationEstimateIsNotMeasuredPeak=True)
    except BaseException as error:
        # An incomplete private source stage is diagnostic, not a successful
        # recovery point. Keep it for the managed caller to inspect/retire.
        if temp_fd is not None:
            # Do not follow a substituted path even for the failure receipt.
            try:
                rc.require(identity(os.stat(temp.name, dir_fd=parent_fd, follow_symlinks=False))
                           == temp_identity == identity(os.fstat(temp_fd)), 'Diagnostic temp changed')
                name = 'incomplete-source-stage.json'
                fd = os.open(name, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                             0o600, dir_fd=temp_fd)
                with os.fdopen(fd, 'w') as f:
                    named = os.stat(name, dir_fd=temp_fd, follow_symlinks=False); held = os.fstat(f.fileno())
                    rc.require(stat.S_ISREG(named.st_mode) and named.st_nlink == 1
                               and (named.st_dev, named.st_ino) == (held.st_dev, held.st_ino),
                               'Diagnostic receipt binding changed')
                    json.dump(dict(passed=False, error=type(error).__name__, message=str(error),
                                   stages=stages, output=str(output)), f, indent=2)
                    f.flush(); os.fsync(f.fileno())
            except (OSError, rc.RecoveryError):
                pass  # Original refusal remains authoritative; no substitute write.
        raise
    finally:
        for fd in (output_fd, project_fd, temp_fd, parent_fd):
            if fd is not None:
                os.close(fd)
