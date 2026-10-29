# Increment38 actual frozen-publish historical replay

**38/38 current PDF exports are whole-file byte-exact to their appropriate verified prior outputs.** All38 conversion commands actually ran with frozen `artifacts/local-increment-38/publish-fixed/published/Ofdrw.Cli`, fresh working directory, empty PATH and explicit DOTNET_ROOT. No build or suite was run.

| Actual scoped comparison | Result |
|---|---|
|31 original historical pairs vs independently audited37 current exports |31 whole PDF files byte-exact |
|3 manifested36 precision PDFs |3 whole PDF files byte-exact |
|4 manifested37 axial PDFs |4 whole PDF files byte-exact |
|36 archived precision source4pages +edited5pages, current38 Native |9 RGB buffers and9 PNG files byte-exact, maximum channel difference0 |

Independent pypdf inspection of every PDF pair agrees on pages/boxes, complete parsed content/coordinate operations and graphics states including opacity, text and baseline matrices, image/mask/font payloads, attachment payload hashes, outlines, named destinations and page-link targets/rectangles. All232 tracked sample/document files kept their pre-run SHA values. The old36 precision differences relative to frozen35 are retained: styles/source and edited still use the exact opacity product, not their old byte-first constants. This report is not a claim that all historical runtime outputs across every version are byte-identical.

`audit.json` stores all actual38 commands, runtime/input/reference/output hashes and per-category comparisons. `impact-table.md` has38 sample rows, with full historical/current inspections retained separately. `native-precision.json` stores9 actual Native commands, reference dimensions, pixel/PNG results and hashes. Its11 reference inputs are2OFD+9PNG, not11 render buffers. Each is checked against the immutable36 sample manifest. Merged/explicit variants and a full historical Native corpus were not replayed.

`proof-summary.json` additionally records the31+3+4 subtotals, final frozen-publish hash check and verification that prior36/37 history-audit files remain unchanged. `harness-provenance.json` identifies the authored36 inspector used for the new38-only driver. `manifest.json` hashes the actual new evidence/outputs. No conversion, inspector or Native harness failure occurred in this batch.

No PDF raster backend, Java renderer or GUI was run here. The parent's existing9/24/16/48 visual failures and new nested Splash9>1 remain false; no golden, tolerance, source coordinate or result was replaced. Byte/structural regression evidence does not turn those failed independent pixel gates into passes. Complete API/schema/platform/GUI and full-library visual acceptance remain unclaimed. Only38/upstream evidence was written; no services/downloads, product edit, Git mutation or upload occurred.
