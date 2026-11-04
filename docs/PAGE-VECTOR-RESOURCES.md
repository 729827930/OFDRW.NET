# Page and template vector resources

The reader can now resolve bounded `CompositeGraphicUnit` definitions from a
page or template's `PageRes`, together with nested vectors, drawing parameters,
colors, embedded fonts and images visible in that declaration view. Native,
PDF and static SVG use the same retained scoped scenes. Editing and merging
rebind effective resources to fresh output IDs and keep their existing strict
limits; no page-local resource is silently substituted from another page.

```csharp
var scope = reader.GetPageResources(1);
var definition = reader.GetScopedComposite(resourceId, scope);
reader.ValidateAllComposites();
```

`GetComposite(id, documentIndex)` keeps its existing document-only contract,
including source compatibility of `GetComposite(id, default)`.
`GetScopedComposite` accepts only catalogs created by this reader for the selected
canonical document. True document aliases share that identity; foreign readers
and distinct document roots refuse. Template callers use `GetTemplateResources`.
A returned definition remains an immutable model; it does not execute actions.

A vector resolves dependencies in its **declaration** view. A document-level
vector cannot capture a page-only font, parameter or nested vector just because
one placement happens to have that overlay. Each nested vector is checked in
its parent's view before recursively validating its own declaration closure,
including already cached children. Page/template instances do not lend resources
to each other. Host layer/owner parameters may be local to their own scene.

The existing document-wide numeric-ID audit still refuses collisions and
shadowing, including hidden definitions. Cycle/depth8, dependency traversal,
physical definition, per-occurrence expansion and retained failure budgets are
not enlarged. `ValidateAllComposites` now checks effective page and declared
template catalogs, including unused invalid vectors; merger scope copying also
validates them before rebinding. General resource shadowing, group opacity,
actions within vectors and full Composite/API parity are not added.

## Upstream boundary

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` core
`ofdrw-core/src/main/java/org/ofdrw/core/basicStructure/pageObj/Page.java` models
`addPageRes/getPageResList`. Its reader
`ofdrw-reader/src/main/java/org/ofdrw/reader/ResourceManage.java`, however,
explicitly ignores page resources in `loadDocRes`. This is a managed scoped
capability using the existing core/resource model, **not Java loading parity**.
No Java renderer run or full normative OFD conformance is claimed.

## Actual verification

The [two-page Chinese fixture](../samples/documents/page-vectors/README.md)
contains a shared page/template resource descriptor, two nested vectors,
Relative pens, embedded OFL font and a document-level PNG dependency. A second
OFD keeps equivalent declarations at document scope. The new API, visibility,
foreign-reader/document rejection, cached-child isolation, wrong kinds, hidden
bad references, duplicate IDs, unused cycles and failure budgets are tested.
Duplicate/quarter-turn/merge creates five pages with fresh IDs.

Final targeted scope6/0, style10/0, full logical suite1315/0 and23 ordinary
published checks pass. The actual fresh-directory probe executes13 CLI calls
(12 success,1 expected unsupported refusal) and2 Cairo renders. Independent raw
ZIP scope traversal plus FontTools/Pillow checks confirms both declarations and
embedded payloads. Pypdf reads two source/control pages and five merged pages,
retaining Chinese text. No system font fallback or external resource is used.

The **first page only** has native and Cairo source/control whole-buffer
comparisons at200x160, tolerance0: both0 differences. Both source SVG pages are
byte-identical to the document-resource controls; the two PDF files are also
actually byte-identical, although that probe field is observational. This proves
this fixture's resource-placement equivalence, not an independently reproduced
whole-document rendering model or all-page/all-backend visual acceptance.
Sixteen older actual generated OFD/PDF/SVG/native payloads match retained bytes.
Old strict visual probes are inherited rather than rerun.

Draft failures remain in `artifacts/local-increment-169/`: an incorrect test
assumption about the writer's document-level image; the old page-only host-style
refusal superseded by this capability; a positive style assertion comparing
collection identity instead of values; and an incorrectly relocated test font
path when adding the warm-cache counterexample. These were harness/assertion
fixes, not relaxed numeric expectations. The shadow assertion remains a refusal,
and every style field plus dash sequence is compared. Original draft XML/logs
are retained; final results are separate.

The two source-review findings were fixed before final acceptance: nested-vector
declaration visibility and an ambiguous overload. No production rendering
algorithm, frozen reference or tolerance was changed. Earlier168 SVG1/1/2max1,
167 ideal-circle96/max8, default8ppm and Splash/radial/rotation gates keep their
original boundaries. Signatures remain NOT_VERIFIED; Windows/macOS, GUI/HTML,
PDF/UA and broad interoperability remain unverified. No new full restoration or
binary reproduction, module promotion, push or deployment is claimed.
