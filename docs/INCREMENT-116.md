# Internal navigation during fixed document generation

`FixedDocumentBuilder.Navigation` accepts the existing immutable `OfdNavigation`
model, including named bookmarks, nested/targetless outlines and the supported
Fit, complete XYZ, FitH, FitV and FitR direct internal destinations. Page targets
use `FixedPageBuilder.Id`. Null or `OfdNavigation.Empty` keeps the old no-navigation
generation path. This closes a writer API gap; navigation reading, separate editing
and PDF conversion already existed.

Every Build snapshots the current body pages and referenced template models,
resolves all bookmark/outline destinations and validates actual body page IDs and
effective physical/application viewports before producing a package. Templates
cannot be targets. Subsequent page/template area changes are rechecked. Failed
Build does not consume IDs or repair/change navigation. Snapshots used for
validation are reused for output. Generation is not thread-safe.

Effective-area fallback matches the existing Reader: explicit page Area first,
otherwise the first referenced template with the highest definition Order and an
EffectiveBox, then document default Area. A reference Order still controls drawing
independently. This is a documented existing implementation boundary, not a new
claim of general OFD viewer equivalence. Navigation has the existing per-model
256 bookmark,512 outline occurrence,depth16 and64KiB text limits; writer navigation
adds a1000 body-page lookup bound and mirrors Reader's4096-reference rejection
when inheriting a template area. Existing no-navigation document behavior remains.

Pinned MIT upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
`Document.setOutlines/setBookmarks` and `CT_OutlineElem` title/actions/children
provide the underlying document structure. The fixed builder property is a
bounded managed adaptation, not a same-named OFDDoc method or complete Java
Writer/layout/DOM parity. The exact primary sources and hashes are retained in
local116; no runtime dependency or font asset was added. Existing MIT, actual
Apache-origin notices and OFL test-font rights remain unchanged.

`create-navigation-sample <caller-licensed-font> <new.ofd> [--body-only]` exercises
the API directly on two Chinese pages with nonzero origins. Validation records
must distinguish actual published CLI/XML/PDF/native checks, raw legacy baseline
comparison and inherited unchanged evidence. Generated navigation must survive
supported page reordering/quarter-turns/merge; dangling targets and bookmark-name
collisions still refuse. No external action, URL resolution, automatic execution,
GUI click acceptance, signing/verification, PDF/UA or full visual interoperability
is added. All existing visual false gates and the administrator-blocked HTML chain
remain unchanged; the local chain is not pushed.
