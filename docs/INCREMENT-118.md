# Writer direct-body internal object links

`FixedPageBuilder.SetLastObjectLink(NavigationTarget? target)` replaces a single
CLICK Goto on the last direct body Text/Path/Image object. `null` removes that
Actions element without changing IDs, content or resources. It does not redact
content. Assignment validates a detached XML candidate before changing state.

The Region is omitted: the existing Reader contract uses the object's page-world
Boundary as the hit rectangle. This matches pinned upstream
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3` CT_Action's documented default region and
Goto's direct Dest / named Bookmark target choice. Exact retained primary hashes
are in local118/source-scope.json. Existing Core action parsing and destination
validation are reused; no external action, event sequence or automatic execution
is introduced. A URL-looking bookmark name remains an exact internal name.

Templates, PageBlock/Composite owners, Visible=false and nonempty drawing Clips
are explicitly refused. General Region coordinates, arbitrary transformed action
frames and GUI hit acceptance remain outside this slice. Graphic CTM still follows
the existing default-Boundary Reader contract; this API does not claim a new hit
region or alter drawing coordinates. The builder is not thread-safe.

Every Build with navigation or generated links snapshots current body pages,
validates host rectangles against effective physical/application viewports,
resolves exact current bookmark declarations and requires all targets to be actual
body pages. Fit, complete XYZ and the existing bounded FitH/FitV/FitR are reused.
Later page/template-area or Navigation changes are rechecked. The no-action path
remains unchanged. Existing bounds remain256 links/page,4096 physical links and
1000-page target lookup, in addition to Core's action/text checks. Failed builds
write no stream prefix and do not consume identities or repair the requested links.

`create-writer-links <caller-licensed-font> <new.ofd> [--body-only]` exercises four
internal links across real Chinese text, a filled path and a two-pixel image on
two pages with nonzero origins. The body-only control explicitly clears the same
links before Build. The independent probe checks raw XML, exact PDF annotation
rectangles/destinations, unchanged native body pixels, reorder/quarter-turn and
merge rebinding, dangling-target/overwrite/invalid-option failure and the retained
legacy no-navigation raw baseline. This is a small writer adaptation, not complete
Java mutable DOM/canvas/layout parity or complete OFD support.

No runtime dependency/font asset/license change. Existing MIT, Apache-source
notices and OFL rights remain. Old visual false gates, NOT_VERIFIED signature
status, Windows/macOS, GUI/PDFUA and broad interoperability unverified scope are
unchanged. The administrator-blocked HTML chain is not retried or pushed.
