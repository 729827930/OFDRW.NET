# Increment103 — measured recovery peak and FD-bound native restoration

This increment first resolves the next-run13,856,768-byte conservative capacity
shortfall. No archive-rule count or module parity is increased:17/23 bounded
rules and NOT_VERIFIED keep the102 scope, including the explicit SIGNATURE-only
index exception and default/mixed signed-input refusal.

The former draft TMPDIR held actual generated OFD/PDF/image/font test evidence,
not disposable data. A same-fd3 control rebuilt the existing solution, ran916
standalone tests, and verified that all27 files in the build-bin directory were
byte-identical to its existing canonical published inventory. A clean-path CLI
command actually ran from that bin. Draft debugging can therefore use build-bin
without making an extra publication copy; formal clean publication and all three
same-commit/SDK/Linux raw byte comparisons remain required.

The closed176-file draft temporary tree was captured against the existing CAS
catalog and actually restored with original bytes/SHA/CRC, file modes, nanosecond
mtime and nlink checks before its exclusive root was retired. The initial native
capture added only14 direct objects/75,949 raw bytes; full new catalog/manifest
cost was2,650,112 bytes, not merely payload size. Actual scoped retirement raised
persistent free space10,018,816 bytes including its proof overhead. Conservative
net temporary-tree saving is7,368,704 bytes. Avoiding the measured duplicate
publication2,490,368B plus unnecessary candidate bundle10,854,400B and duplicate
hash map688,128B brings supported peak avoidance to21,401,600B. A20MiB reduction
in the former draft/evidence ceiling is adopted, preserving the128MiB reserve
and original16MiB metadata/wave allowance. These are capacity-control measurements,
not a claim the complete next-run workflow or unlimited future growth passed.
If a real repair needs another source candidate, its evidence must be preserved
and the budget readmitted rather than silently discarded to fit this plan.

New run_paths.py derives explicit current-run paths from one checked batch/store
input and pins their original directory identities. It refuses occupied roots,
symlinks, incorrect older run names and replaced roots. Creation uses parent FDs
and exclusive writes; there is no search/fallback to a101/102 workspace. Native
restore now holds output/parent directory FDs through validation and writes,
uses O_NOFOLLOW component walks, exclusive file creation, FD-bound writes/time/
mode restoration, bounded reads with pre/post named/FD identity checks, and safe
reads of duplicate payloads from the original output inode. Callers may require
their original parent identity. Returned creation IDs prevent adopting a later
replacement tree as cleanup authority. Original caps, CRC/source/provider checks,
full-path closure and reserve refusal remain.

The draft retirement helper validates the complete retained point and typed
manifest before any original file read; binds lifecycle and metadata reads to
planned L/C/T identities; requires the closed producer and original snapshot
file IDs; performs actual native rehydration and its complete result contract;
rechecks every byte/mode/time/inode; durably writes and reads back the proof;
then quarantines/rechecks and removes only the original planned tree and its
new private verified rehydration. No process metadata discovery, unknown-root
cleanup, privilege escalation, authentication or certificate operation is used.
Empty directories carry no payload and their identities/names are recorded;
this is not an ACL/xattr/empty-directory-metadata or raw SDK-cache-encoding promise.
An empty file-set currently refuses rather than authorizing cleanup.

Small controls include wrong/older namespaces, replaced roots/inodes, malformed
or traversing manifests before source inspection, unknown/shared/symlink files,
FIFO substitution without blocking, existing proof outputs, closed-FD behavior
on errors, parent/output replacement during native validation/write, and exact
restored bytes/mode/time. Mocked boundary controls do not replace the actual CAS
restore or original capsule regression suite. Initial failed guard tests/reviews
are retained, corrected guards are independently reviewed before execution.

Final acceptance still requires one new final committed source/historical replay,
full standalone/clean-publication and affected CLI regressions, full native-row
cohort rehydration, independent review and original27 publication bytes across
three clean builds of the same commit, SDK10.0.403/Linux. Unchanged historical
independent controls and original visual failures are inherited with hashes,
not claimed freshly rerun or fixed. Windows/macOS/GUI/PDFUA and broad OFD
interoperability remain unverified. No new font/dependency/license is introduced.
All SDK callers retain env42, existing CLI Home and disabled certificate generation.
Full library migration, general conversion/editing/layout, shaping and crypto
remain unfinished.14 modules0 Complete/9 Partial/5 Pending;570 Java main-source
mappings195 Partial/375 Pending. These counts are not a function completion rate.
