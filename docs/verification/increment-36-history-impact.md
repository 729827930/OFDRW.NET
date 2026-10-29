# Current36 historical tracked-PDF replay

Actually executed31 `convert-pdf <same-stem.ofd> <new-output.pdf> --flatten-annotations --embed-attachments` commands using `artifacts/local-increment-36/packaged/published/Ofdrw.Cli`, from a fresh clean directory with empty PATH and explicit DOTNET_ROOT. All31 conversions succeeded. Independent pypdf inspection covers each historical/current pair. All205 tracked files under samples/documents retained their pre-run SHA256 values. No goldens, thresholds or original visual gates were changed.

**29 PDFs are byte-exact. Two differ: styles/source.pdf and styles/edited.pdf.** Each changed PDF has exactly9 changed bytes in one shared ExtGState fill-opacity operand. Replacing the single literal `/ca 0.39215686274509803` with `/ca 0.39369473279507883` makes the **entire original PDF byte-identical to the current export**; file length remains unchanged. This is stronger evidence than semantic inspection alone. The former is100/255; the latter is the normalized product25600/65025. The actual unchanged source resource contains PathObject ID19, objectAlpha128 and FillColor Value20 160 80/Alpha200. The resource is used3 times in source.pdf and5 times in edited.pdf.

Across all31 PDFs the independent comparisons agree on page counts/boxes, complete content operators other than alpha-bearing gs states, all parsed coordinate operators and other graphics-state fields, extracted text and text-baseline/transform matrices, image payloads/masks, embedded font data, attachment payload hashes, outlines/open state, named destinations and page-link destinations/rectangles. The changed files' alpha invocations are recorded separately. No coordinate adjustment or source-colour compensation occurred.

| Tracked historical sample scope | Actual export result | Other PDF bytes |
|---|---|---|
| styles/source.pdf | ca100/255 → ca25600/65025;3 uses of one state | Exact after that literal substitution |
| styles/edited.pdf | ca100/255 → ca25600/65025;5 uses of one state | Exact after that literal substitution |
| Remaining29 same-stem manifest PDF/OFD pairs | PDF bytes exact | Exact |

The complete31-row table is `impact-table.md`; actual commands, runtime hashes, comparison categories and input/output hashes are in `audit.json`. Per-file historical/current inspection JSON retains operator sequences, baseline matrices and retrieved payload hashes. `alpha-impact.json` independently binds the changed operands to source XML and proves the whole-file literal replacement. `manifest.json` hashes these authored evidence/output files.

The first own inspector mishandled non-clickable outline headings with null page targets. Its receipt is retained as `audit-before-outlinefix.json`; the corrected inspector reread the already-generated outputs without rerunning exports. Numeric recording was also corrected to avoid pypdf FloatObject's eight-digit string formatter: final records use the actual parsed native-float representation, while the byte proof retains every emitted digit. These were audit-tool corrections, not product/reference changes.

`allHistoricalRuntimePDFBytesExact` is explicitly **false**. This is a scoped current-publish replay of31 tracked manifest pairs, not the full historical command corpus or a native-preview audit. No PDF raster backend, native render, Java, GUI or historical-runtime rebuild was run here. Original109/225/29 and other visual failures remain recorded unchanged; pypdf structural agreement is not a visual acceptance result. No services, downloads, dependency installation, product edits or Git mutations were performed.
