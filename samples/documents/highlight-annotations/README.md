# Static Highlight annotation samples

`source.ofd` is a two-page Chinese form with one rectangle and one quadratic/cubic
Highlight per page. Type spelling (`Highlight`/`hIgHlIgHt`), explicit document RGB
resource references and independent color/object Alpha fields are retained. The
test-only input variant adds those references to the existing RGB resource before
CLI use; `original-unbound.ofd` retains the original authored input. No product output
or expected pixels are patched. `body-control.ofd` independently authors equivalent
ordinary page Paths, without annotations.

`validation.json` records45 published CLI calls, seven source/merged occurrences and
21 zero Native/Cairo/RSVG same-backend pixel comparisons at2 pixels/mm. PDF Unicode, page dimensions
and mapping match the corresponding pre-merge body-control pages. This is not equality
between different renderers. The Native pixel with foreground red253 and two alpha128
fields is64 by independent integer arithmetic; prequantizing alpha would give63.

`moved.ofd` wraps the first Highlight in two transparent blocks and moves it to page2,
updating LastModDate while retaining type. `move.json` is the actual plan. The three
`inspection-*.json` files are additional actual read-only CLI captures, not inferred
model output. `merged.ofd`/PDF follows edited pages1/2/3 then original pages1/2; edited
pages1/3 are rotated90 degrees. `edit.json` records the exact edit plan.

PDF/SVG flattening requires explicit consent. `unsupported-blend.ofd` declares an
unsupported special blend on a hidden record and must refuse. Source Highlight
geometry adds no selected text, OCR, special blend, interactive PDF metadata or
signature validity. Previous visual failures remain; no whole-module acceptance.

Synthetic geometry/code are repository-authored. Existing embedded CJK font copyright
and OFL are under [Licenses](Licenses/). No third-party renderer code is distributed.
See [support and limits](../../../docs/HIGHLIGHT-ANNOTATIONS.md). No browser, push or
deployment was used, and no full restore duplicate was created.
