# Current visual status: original105 clip/glyph case

The original105/106 **170-channel/max187 Cairo** covering/degenerate-clip case
is no longer reproduced by the current159 exporter. Using the original two OFDs,
240×200 output and tolerance0, current native, Cairo and Splash source/control
comparisons are all zero-difference. This closes this specific current-version
compatibility case; it does not turn its frozen old PDFs/results into passes.

No production C# changed in160. The existing opaque visible Glyph Form isolation
introduced in149 has a demonstrated role in the current159 source chain. To test
that role, a separate copy of each current PDF replaces only the13 matching
Glyph Form `/Group` clauses with equal-length spaces. All other bytes, streams,
xref offsets, paths, BBox, matrices, clipping, Unicode and page count remain
unchanged. The counterfactual Cairo comparison exactly restores170/max187 at
tolerance0; Splash remains zero. This is a **retained expected false control**,
not a new visual pass. It supports the mechanism's causal role in the current
combination, not a unique Cairo internal cause or proof that149 alone was
sufficient. The original149 publication was not executed in this investigation.

| Actual160 replay | Different channels / maximum | Zero gate |
|---|---:|---|
| Current source vs baseline, native | 0/0 | Pass |
| Current source vs baseline, Cairo | 0/0 | Pass |
| Current source vs baseline, Splash | 0/0 | Pass |
| Only Glyph Groups removed, Cairo | 170/187 | **False**, expected control |
| Only Glyph Groups removed, Splash | 0/0 | Pass |

The two input hashes remain:

- Covering rectangle plus degenerate sibling Area:
  `0283a5c2514d43105b15cad0bd38341f04e8cf01c000d391423aeb3da710992a`.
- Original unclipped baseline:
  `2118cbfff4212c423df567db2b85c593febf07aec3ad8209c767e61aa9fd0fdb`.

`tests/reference/opaque_glyph_clip_regression.py` reconstructs these exact bytes
from the already versioned `samples/documents/archive-preflight/source.ofd`;
no new permanent duplicate input archive is needed. It binds **all27 published
files**, including license payloads, before and after execution. Default replay
uses a new private output directory; `--reuse` verifies existing completed files
without rerunning rendering/CLI processes. Its report's `passed` means current
zero gates plus the deliberately failing ablation relation were verified, never
that every individual control was a pass.

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 tests/reference/opaque_glyph_clip_regression.py \
  --published artifacts/glyph-cluster-159-acceptance/published \
  --work /tmp/a-new-owned-glyph-clip-check
```

The new `PdfGlyphIsolationTests.CoveringDegenerateClip` verifies independent
opaque glyph isolation, retained DeviceGray mask/degenerate and covering paths,
two visible glyph calls, unchanged bounds and native source/control pixels.
This run executed **3/3 affected cases**, including this new case. The prior
**1253/0 full suite and23 published checks are inherited from159**, not rerun
or represented as a new1254-case full-suite result. Production source is unchanged;
the previously validated publication was exercised directly. There was no new
full recovery, source bundle or binary-reproduction run.

The fresh replay executes4 CLI calls and8 external PDF renders; the earlier
bounded investigation separately executed4 CLI calls and8 renders. The
`--reuse` reconstruction/byte checks execute neither, but still write
`replay-verification.json`; this invocation is not read-only. Counts are recorded
separately rather than treating repeated controls as more migrated capability.
The initial publication checker incorrectly assumed a flat directory; its
assertion is retained, and the final checker also binds the existing Licenses
subdirectory. No pixel input, output expectation or tolerance changed.

Actual local tools in160: **pdftocairo25.03.0 and pdftoppm25.03.0**, Linux,
SDK10.0.403/.NET10.0.14. These actual version outputs take precedence over
inherited labels for the current replay; historical records are not rewritten.
No tool installation or environment-change explanation is inferred.

## Other failures and unverified scope

This is a focused status update, not an exhaustive count of visual failures.
Other historical false gates keep their original records and thresholds; absence
of a new replay is not evidence that every old count still describes the current
binary. In particular:

- [161 round dots](ROUND-DOTS.md) now work in native preview, but the unchanged
  PDF export's strict selected-pixel probe is false: Cairo first row180/max255
  (including an extra terminal dot), Splash four rows111/93/102/141 channels,
  max4/4/3/2. It is a new retained PDF compatibility boundary; no tolerance or
  sample predicate was loosened and Splash causes are not all located.
  The later [explicit SourceCircles PDF option](PDF-SOURCE-DOTS.md) makes those
  four Cairo rows zero on the original selected page, while keeping default
  literal dashes unchanged. Its Splash rows remain93/99/81/150 channels false;
  this is a bounded optional representation, not a completed visual fix.

- [8ppm/cap-boundary precision](VISUAL-PRECISION.md) and the default device-space
  half-open policy remain limited. [Source-space boundaries](STROKE-BOUNDARIES.md)
  are an explicit optional convention, not a universal fix or revised reference.
- [PNG crop/backend controls](INCREMENT-146.md) and nonopaque color quantization
  retain their precise sample/version boundaries and false comparisons.
- [Raw PNG low-gray tRNS differences](PNG-NORMALIZATION.md), TIFF/GIF and other
  Java/reference failures are not promoted to general decoder or platform parity.
- [149/150 glyph/rectangle fixes](PDF-RECTANGLE-CLIPS.md) and the
  [159 cluster-position fix](GLYPH-CLUSTER-POSITIONS.md) cover their documented
  current cases; they do not settle arbitrary clips, opacity or complex shaping.

Signatures remain NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF-UA and broad OFD
interoperability remain unverified.14 modules remain0 Complete/9 Partial/5 Pending;
570 main-source mappings remain212 Partial/358 Pending/0 Complete. These are not
function completion percentages. No push, deployment, certificate operation,
network access or new dependency was involved.

Increment174 adds [SVG filled text clips](SVG-TEXT-CLIPS.md). Actual SVG versus
independent raw-OFD/FontTools SVG is zero on both200x160 pages. Native comparisons
are2070/2152 channels,max63; PDF Cairo721/734,max63, all original tolerance0 false.
The strict probe exits1 although functional CLI and structural checks complete.
At the common maximum image-transition pixel, a nearest-pixel alpha computation
matches Native/PDF; this is limited evidence, not a complete attribution of all
differences. No Native/PDF implementation or threshold was changed. Sources,
controls and receipts remain in `artifacts/svg-text-clip-174-probe/`; numeric and
location evidence is in `artifacts/local-increment-174/`. The public SVG1.1
format source was read; no browser, runtime network or new dependency was used.
