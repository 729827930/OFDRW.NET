# Increment36 recovery design audit

Analysis only. No recovery/finalize/preservation helper was executed, no product or Git files were changed, and no new renderer/build/test/download was run. The observations below come from reading the existing helpers, hashing source/inventory files, checking the existing ZIP and its manifests, and reading the completed increment35 recovery receipt.

## What is verified now

- Existing `artifacts/OFDRW.NET.samples.zip`: **6596 unique entries**, no CRC errors, SHA256 `e9dfa36696bf67f389b555f8bebb7ec65149755379dc0f89d96ef7d7755cf7f2`. Every **6561 payload** listed by the per-increment manifests hashes correctly. The manifest files themselves are also among the6596 entries to preserve. This is archive integrity, not a new runtime replay.
- Baseline recovery receipt `artifacts/local-increment-35/independent/post-recovery-local.json` identifies **25317c6f174adf6c6aa88b8cfd429f4e3929f170**,449/0 tests, nine prior portable workflows, the87-call style workflow with expected exit1/strict0 false, and all original51 colour rows unchanged. This is a retained historical receipt; this audit did not rerun it.
- Current inventory independently counted from570 CSV rows: **116 Partial /454 Pending /0 Complete**. CSV/JSON path/status/SHA triples agree. All570 actual Java source SHA values match `/workspace/ofdrw-upstream-reference`. All14 module aggregate file counts agree; module statuses are **7 Partial /7 Pending /0 Complete**. No coverage promotion follows from changing numeric precision.

## Why the old helper cannot be called a current-runtime replay unchanged

`artifacts/local-increment-35/recover.py` binds the clone to the root HEAD (line10), asserts449 tests (line32), and then compares historical PDF bytes/native pixels against one published runtime. Examples include object-alpha outputs (around72–75), the180 increment32 diagnostic rows and four Splash29 failures (around284–290), grouped outputs (around315–327), all51 old style centre rows (around351–357), and six minimum native image/path/annotation buffers (around379–382). Its final report has many flat `...Exact`, `...Unchanged`, and historical-runtime claims. Those claims describe the25317 runtime, not automatically increment36.

The old `scripts/acceptance_styles.py` colour oracle (lines122–133) explicitly rounds `200*128/255` to alphaByte100 before RGB blending and asserts zero error for Native/Splash. A new exact product and an unquantized native working buffer intentionally change some outputs. Skipping those assertions, swallowing an AssertionError, replacing historical PNG/PDF files, or retaining the old final report booleans would lose the distinction between a historical record and current functional behavior.

`finalize-local.py` is a mutating commit/bundle/source-archive driver, not a reusable read-only verifier. `scripts/preserve_style_samples.py` guards6151 entries outside `increment-35/` and can replace that prefix. An increment36 preservation helper must instead guard **every one of the6596 existing names and payload hashes**, including all of increment35, then append only a fresh `increment-36/` prefix. Do not reuse the6151-prefix exclusion.

## Smallest honest complete checkpoint

Use **one complete-history bundle, one append-only cumulative sample ZIP and two clearly identified runtime replay lanes**. A second copy of the whole old repository or third-party runtimes is unnecessary: the bundle must contain both the final36 commit and25317, which can rebuild the baseline using the documented .NET10 environment. Keep own existing before-probe closures/licenses where already required. Do not claim rebuilt DLL byte identity merely because product output or behavior matches; assembly Git metadata can differ.

### Lane A:25317 historical behavior

Restore the new checkpoint into a fresh directory. Verify bundle integrity/history and explicitly select25317 in a separate disposable checkout. Build/publish **that revision's source**, with that revision's tracked samples/acceptance scripts and isolated output/cache paths. Reuse the old replay assertions and expected failure outcomes; all old inputs/reference payloads must come from the preserved archive.

The smallest driver change is path/commit parameterization and separating verification from packaging: the current helper hardcodes root/art/base/restore at line4, implicitly chooses HEAD at line10, and its footer rewrites recovery instructions/archive. Preserve the original helper bytes; save/hash a new, reviewable adapter that only selects the baseline checkout/input archive/output paths and omits the packaging footer. It must not alter old mathematical expectations, page dimensions, reference bytes, thresholds or expected exit codes. A generic replacement of assertions is not an adapter. The actual recorded clone/build/publish must identify25317; merely placing that commit string in JSON is insufficient.

This lane is where `historicalRuntimeOutputsByteExact`, old449 tests, old87 calls, original strict0 false, original109/225/Splash29 and old before/current-budget proofs belong. A fresh successful replay may restate the old claims with this explicit runtime scope. If full historical replay is not actually rerun, report `historicalReplayNotRerun` and cite the existing25317 receipt; do not describe it as new checkpoint recovery execution.

### Lane B: current36 functional/numeric behavior

Restore/build/test/publish the final36 commit independently. Run its current documented clean-directory/empty-PATH workflow and current independent precision/wrapper checks. Preserve actual suite/workflow counts rather than retaining449/87 literals. Validate exact opacity products and native accumulation against the new independent Fraction model, PDF opacity operands with an independent parser, and actual backend outcomes at their original/new explicitly named gates. GUI/platform/full-library parity stays unclaimed.

For the historical command corpus, retain input OFD/edit-plan/attachment/font bytes and behavior expectations. Run the same affected content/commands with the36 runtime and record each actual old/new output comparison in a **difference ledger**, not a blanket all-exact boolean. For commands outside intended changes, keep the original exact check. For a changed PDF/native output, preserve both hashes and the generated current file, then require case-specific independent evidence before marking the change accepted:

- Input SHA, command/page/dimensions, baseline/current commits and executable/source hashes, expected/actual exit codes, output kind, old/new SHA and exact-match flag.
- Native image size, changed-pixel count, maximum channel delta and diff bounds; affected ROI's raw input colour/objectAlpha/pixelAlpha, exact equation and resulting expected channel(s). A difference outside a demonstrated opacity/accumulation effect remains unresolved.
- PDF byte difference separately from semantics: independently verify page count/boxes, text/CJK baselines, link destinations/rectangles, outlines, attachment bytes, and relevant graphic transforms/clips/resources for the affected fixture. Check `/ca`/`/CA` product operands and decoded image masks where relevant. A PDF metadata/object-number-only difference must be explained as such; `pypdf` opening successfully or extracting the same text is not sufficient proof of unchanged graphics.
- Original mutation/edit/merge source preservation and refusal/no-output cases remain checks. Keep exact OFD/archive equality when generation/edit serialization is intended to be unchanged. A newly introduced wrapper-style document is a36 case, not a rewritten historical sample.

No broad `if PDF/PNG: skip equality`, no universal error tolerance, and no automatic acceptance of every changed alpha-containing page. It is acceptable for the ledger to list a changed case as failed/unresolved and for the checkpoint's current visual acceptance to remain false. Current whole-corpus replay completeness requires every old replay command be accounted for as executed, deliberately baseline-only with an explicit reason, or pending; a short precision probe alone must not be called complete historical replay under36.

## Records and failure history

Keep three top-level meanings separate:

1. `archiveIntegrityPassed`: all6596 prior payload hashes retained, manifest/CRC checks, source archive/bundle/recovery-tar member hashes.
2. `baseline25317HistoricalReplay`: actual replay result or explicitly cited retained receipt; old reference gates and byte-equality claims scoped here.
3. `current36FunctionalReplay` and `current36PrecisionChecks`: actual current results plus difference ledger; `allHistoricalRuntimeOutputsByteExact` must be **false** when any compared current output changes.

Old documents/JSON, especially old `passed:false`, expected exit1, tolerance0/1,109/225/29 and original PNG/PDF payloads, remain immutable in the archive. New current observations can differ but must use a different report namespace. Never copy an old `styleAll51CentreRowsUnchanged:true` into the current lane; never update the original references to make a current case pass. A successful packager is not a claim that every renderer or visual gate passed.

Finish packaging only after these actual results exist: append36 manifest/files; prove all6596 prior names and SHA values unchanged; verify new manifest entries; bundle full history; compare source ZIP to the selected tracked source tree; create recovery instructions naming both commits and both commands; hash recovery-tar members; extract/check the completed recovery package in a fresh directory. Report missing tools/tests/lane execution as pending, not inferred success. No push is part of this plan.

## Inspection receipts

| Read input | SHA256 |
|---|---|
| increment35/recover.py | `d40356e05d95b8b9e8f9d2d40571e9f329f3cc783661de13d02484accb35bf1d` |
| increment35/finalize-local.py | `e8ecff2939912e50cc4288ef40c56dc38092424daa7582315d1fe1244a2055dc` |
| scripts/preserve_style_samples.py | `1e5c193b331426fed54d46379d32c566cf311b242980699d256317d24eb0990d` |
| scripts/acceptance_styles.py | `ad91dd8effea63818a7951b285d24d117ff33c98030e984b30ece4ded6254d24` |
| inventory/java-main-files.csv | `3b0def5a8c810b1e43c13ee85c613957f8dc8c6f7fe1b7c37ec443e5ee1a57a0` |
| inventory/java-main-files.json | `2425895523a4449c2cba7336d148ea5691e97c5d5dc5f3026e65dd616b804ec6` |
| inventory/modules.json | `07c988391c1d30b7149509047f465478391510947b41881b5ed1cfc42c14dde4` |

No execution blocker occurred in this analysis. Implementation of the two replay lanes, actual current/baseline recovery execution and final packaging remain parent work; this report authorizes no inference that they have completed.
