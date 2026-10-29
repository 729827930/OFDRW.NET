# Increment37 actual replay against verified36 outputs

**31/31 historical-pair PDF exports are whole-file byte-exact to the independently audited increment36 current exports.** All31 conversions actually ran with `artifacts/local-increment-37/packaged-clip/published/Ofdrw.Cli`, from a fresh working directory with empty PATH and explicit DOTNET_ROOT. The baseline is36's generated PDF output, not the frozen35-era tracked PDF reference. Each baseline36 output SHA was checked against its existing audit receipt before use.

The copied, corrected36 pypdf inspector independently read both PDFs in every pair. Page counts/boxes, content and geometric operators, graphics states including opacity, extracted text and baseline/transform matrices, image and mask payloads, font data, attachment payload hashes, outlines/open state, named destinations and page-link rectangles/targets all agree. There are no conversion or inspection failures. All218 currently tracked sample/document files retained their pre-run SHA values.

| Actual measured scope | Result | Boundary of claim |
|---|---|---|
|31 tracked historical same-stem OFD/PDF pairs, export37 vs verified export36 |31 whole-PDF files byte-exact; all inspected semantic categories equal | Does not include new37 gradient samples or all historic commands |
|36 precision source4pages plus edited5pages, native37 vs archived36 |9 RGB buffers exact,9 PNG files byte-exact; maxchannelerror0 | Nine unique pages; merged/explicit variants not replayed |
|Existing36 history-audit deliverables |All102 prior manifest file hashes still valid | No36 script/reference/output was modified |

The Native control uses the immutable archived `increment-36/precision-guarded` source/edited OFDs and reference PNGs, each verified against the36 archive manifest. The current renderer ran9 actual commands with each reference image's exact dimensions. There are11 verified input files (2OFD+9PNG), **not11 native buffers**. `native-precision.json` records commands, dimensions, input/output hashes, pixel/PNG equality and diff bounds. This is a focused Paint-cache/old-solid-style regression check, not an independent new-feature visual oracle or full historical Native replay.

The31-pair table is `impact-table.md`; `audit.json` records actual commands/current runtime hashes, every baseline/current output hash and exact pypdf categories. Full historical/current inspection JSON is retained per pair. `proof-summary.json` and `manifest.json` provide compact recovery evidence and payload hashes. The37 audit driver is an authored evidence-only adaptation of36's corrected `audit.py`; `harness-provenance.json` records original/adapted hashes and scope changes.

The existing36 precision change is not erased:36/37 styles/source and styles/edited differ from frozen35 references by their already-recorded exact `/ca` product. **Current37-vs-36 exactness is true for these31 PDFs; all historical runtime bytes across all versions is not claimed.** Original109/225/29 and other historical failed visual gates, reference payloads and thresholds remain unchanged. No Java/PDF raster backend, GUI, full old-runtime rebuild, downloads, services, product edit or Git mutation was performed. Full-library visual acceptance stays false/unverified outside the existing bounded evidence.

One tool-orchestration JavaScript syntax error occurred before the new audit script was created or executed; it is retained in `harness-errors.json`. The corrected call completed. No product/harness execution failure occurred in the31 export or9 native commands.
