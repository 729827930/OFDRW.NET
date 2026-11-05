# Nonpainting text in PDF and SVG

`TextObject Fill="false" Stroke="false"` now converts without refusing the whole
document. The existing native renderer and painted-text writer already supported
this combination. PDF preserves source Unicode in its existing invisible `3 Tr`
text layer, without drawing visible glyph Forms. SVG retains
`data-ofd-source-text` on an empty graphic group and emits no glyph paths or uses
for that object. Filled/stroked text follows the previous routes unchanged.

This makes image-backed forms with a pre-existing source text layer usable in
conversion. It does not generate OCR or derive visible text from pixels. The
source text remains recoverable: this is not redaction. SVG metadata is not a
selectable browser text layer. `Visible=false` retains its previous handling.

The bounded text/font path remains in force: embedded supported font and
embedding permission, glyph mapping, positioning, quarter-turn orientation,
source Unicode, object/output/work limits and unknown-syntax refusals still
apply. Unsupported font shaping, absent glyphs and unresolved fonts are not
silently substituted. Supported body/template/nested Composite traversal is
reused; this change does not extend annotation-text or clipping-text parsing.

## Upstream evidence

Pinned OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:

- `ofdrw-core/src/main/java/org/ofdrw/core/text/text/CT_Text.java`, `getStroke`
  and `getFill`: independent optional flags, default false and true respectively.
- `ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java`, text style
  resolution around lines973–975 and `renderChar` at1238: disabled fill/stroke
  become null paint; drawing invokes each operation only for non-null paint.

These source checks support no ink for both disabled flags. They do not claim
Java PDF/SVG API parity. No restricted PDF specification or Actions endpoint
was fetched for this work.

## Reproduction and acceptance

Use the established SDK environment and existing CLI Home:

```sh
source /tmp/ofdrw-env42.sh
OFDRW_TEST_ASSET_DIR=/tmp/owned-unpainted-assets dotnet run --project tests/Ofdrw.Tests -c Release -- result.xml --class UnpaintedTextTests
python3 scripts/acceptance.py --work-dir /tmp/owned-new-acceptance
python3 scripts/acceptance_unpainted_text.py --published /tmp/owned-new-acceptance/published --assets /tmp/owned-new-acceptance/assets --work-dir /tmp/owned-new-probe --dotnet-root /workspace/.toolchains/dotnet
```

Directories must be fresh and owned by that invocation. The script uses installed
pypdf, librsvg/Cairo and Poppler Cairo/Splash, with no browser or network.
It checks blank pages at four quarter turns against literal white pixels;
Chinese image-backed pages against versions omitting only nonpainting text;
source Unicode in PDF and SVG; CLI edit/merge and selected PDF pages; and
malformed nonpainting objects refusing while preserving existing output files.
Every pixel comparison retains zero tolerance, within the named backend.

The first new test compile failed on a nonexistent `TextObject.Text` convenience
property; corrected to concatenate `Codes`. The pre-fix functional run then
reproduced two PDF no-paint refusals. Its third failure was an incomplete test
exception filter for an already rejected malformed Boolean; the filter now
accepts the actual `FormatException`. That is not a product fix. The two older
increment95 assertions expecting PDF/SVG refusal were replaced by affirmative
source-preservation/no-visible-glyph assertions; frozen historical results remain.

See [the recorded results](verification/increment-212-unpainted-text.json) and
[the small sample](../samples/documents/unpainted-text/README.md). Overall migration
and visual parity remain incomplete. Previous palette TIFF Java139/max1,
diagonal SVG and other strict failures are not rerun or reclassified by this
feature. Windows/macOS, GUI/browser, PDF/UA and broad interoperability remain
unverified; signature digest checks remain `NOT_VERIFIED` cryptographically.
