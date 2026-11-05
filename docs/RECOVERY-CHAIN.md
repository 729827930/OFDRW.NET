# Persistent baseline and increment recovery

> **Historical workflow:** new development follows [current handoff recovery](handoff/RECOVERY.md). This document is not a fresh-clone prerequisite; some historical local payloads were deliberately retired and are no longer replayable. Do not recreate cumulative copies each iteration.


The user approved this layout on2026-10-30. The immutable full baseline is commit `3feceed51be9526031d99e0e33b8c1b4617b471a`, tar SHA256 `e60f5f3913349588df7bb6b77bee07d45c6b779f6ded1341fea6e7be183ca8c8` (196010758 bytes). Existing baseline bundle/sourceZIP/samplesZIP/tar, all prior data and old directories remain unchanged. `artifacts/checkpoints/baseline-57.json` pins its five members and13337 evidence entries.

Each new checkpoint directory persists a full source Git bundle, only its new evidence ZIP, an immutable preparation descriptor and final checkpoint.json. The descriptor records the exact parent path/size/SHA256, commit/tree/tracked count, both component sizes/SHA256s and every new evidence entry path/size/hash. Namespace prefixes isolate increments; old entries cannot be overwritten. This is a complete recovery **chain**, not a new self-contained full tar for every round. All required components must remain persistent together. A missing/corrupt parent, bundle, ZIP or entry is an explicit failure. A branch is an explicitly different chain: subsequent production rounds must parent the last verified production checkpoint, not silently restart from57.

Example after obtaining the baseline and corresponding persistent components under one store:

```sh
python3 scripts/recovery_chain.py restore --store /absolute/artifacts --checkpoint checkpoints/increment-58/checkpoint.json --output /new/empty-parent/restored
```

`verify` checks integrity without creating a recovered output. `restore` first validates the complete descriptor chain and snapshots components in newly created temporary scratch, validates the fixed regular tar members and complete ZIP inventories, locally checks the latest full bundle/tree and rejects source symlinks/submodules, then creates output/project and restores the evidence. Its own scratch alone is removed afterwards; input stores and prior outputs are never removed. `restore-report.json` distinguishes integrity from runtime acceptance. Restoration itself never builds or executes project code, hooks, submodules or network operations.

Only use trusted checkpoint descriptors and source bundles: SHA256 establishes integrity/dependency identity, not cryptographic authenticity, and this utility is not a sandbox for arbitrary hostile Git projects. All relative component paths are bounded POSIX paths inside the selected store; static symlinks, traversal, duplicate fields/entries, file/directory prefix conflicts, ZIP64/multidisk/encryption, nonregular members, PAX path/size overrides, depth/cycles and bounded expanded work are rejected. The store must not be concurrently edited. Git system/global/environment configuration and external protocols are disabled for these local operations. Evidence bytes are restored; executable permission preservation or Windows/GUI acceptance is not claimed.

Runtime verification is separate and required. In this selected execution environment, every SDK caller must source `/tmp/ofdrw-env42.sh`, explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`, using default permissions. No alternate Home, elevation or certificate read/export/trust/delete is authorized.

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
python3 /absolute/source/scripts/replay_recovery_regressions.py --restored /new/empty-parent/restored --dotnet /workspace/.toolchains/dotnet/dotnet --report /new/runtime-report.json
```

The baseline+canary was actually restored and rebuilt before feature work:2829 source bytes exactly match the pinned57 sourceZIP,606 tests/0failures and23 packaged checks. The final production increment must additionally restore/rebuild the new code and replay original43/44 precision,46 anchors/2400 pagination,47–57 products and the new feature. Old50 still exits1 with three Splash failures; all prior visual thresholds remain. Verification reports record what actually ran. Other historical PDF diagnostics are hash-retained, not automatically re-rendered. Full visual/Windows/macOS/GUI/PDFUA/signature/library parity remains unverified or unfinished.

`create_recovery_increment.py` requires a clean reviewed commit, verifies its parent, creates a full source bundle and exact bounded new ZIP, checks available persistent space, writes newly named components without overwriting an existing checkpoint, verifies a preparation descriptor, then creates the final descriptor. It neither publishes nor marks runtime acceptance nor writes an automatic LATEST pointer. A failed package remains unaccepted for inspection. Actual runtime/review receipts bind the final descriptor SHA separately.

The current planning bound is32MiB of new persistent data per round plus128MiB remaining free; actual usage is measured. Necessary evidence is never omitted merely to meet a cap. Large intermediate builds, snapshots and execution clones can use the separate/tmp filesystem; the baseline and every source/evidence/descriptor component remain persistent in the project. Increment storage reduces growth, not to zero: under a maximum32MiB/round budget only finitely many rounds fit. No historical cleanup or migration is implicit in this layout.

Increment62 reduces temporary peak without dropping persistent proof: execute one fresh full main restore and all runtime regressions, then create the same-source proof child, verify its entire closure and materialize only the new proof namespace into that already-tested workspace. Its separate materialization receipt must check every expected evidence byte against the baseline tar's pinned samples ZIP and increment ZIPs. It does not overwrite the original main restore-report, claim a second fresh child restore, or rerun child SDK work. Standard `restore --checkpoint <final-child>` remains the independent reconstruction entry; the final manifest names all required parents/components. Transient audit ZIP extraction is owned scratch and removed by normal tool lifetime. Only explicitly verified, lifecycle-closed temporary duplicates may be cleaned; historical unknown-usage candidates remain untouched.
