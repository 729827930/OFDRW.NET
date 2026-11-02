# Body PageBlock internal links

`FixedBlockBuilder.SetLastObjectLink(NavigationTarget? target)` now sets, replaces
or clears a single CLICK internal Goto on the last direct Text/Path/Image inside
a body PageBlock callback. Nested blocks inherit body eligibility; template and
Composite resource descendants remain refused. The block itself is not a link
owner. No Region, external action, automatic event or network access is added.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` CT_PageBlock preserves
ordered child graphics and nested PageBlock without a transform/style scope;
CT_GraphicUnit carries Actions and CT_Action documents omitted Region's Boundary.
This adaptation reuses the existing Core/Reader contract: leaf Boundary is already
in page coordinates. It adds no local-origin transform or larger hit rectangle.
Primary source hashes and the prior bounded structural semantics are retained in
the local recovery evidence. This is not complete Java mutable DOM/canvas parity.

Build detects descendant actions even without document navigation, so current
bookmarks, actual body-page targets and host/target viewports are rechecked. Existing
256 links/page,4096 aggregate,1000 target-page lookup and PageBlock depth/node/XML
budgets still apply. Hidden/clipped leaves, containers and Composite owners remain
refused. AddBlock snapshots its callback content; retaining and later editing the
callback builder does not modify the installed group. Builders are not thread-safe.
Removing actions does not remove content or provide redaction.

`create-writer-links <caller-licensed-font> <new.ofd> [--body-only] [--grouped]`
exercises Chinese text/path/image links, including two nested levels and nonzero
page origins. The existing independent XML, exact PDF Rect/Dest, unchanged native
body pixels, page reorder/rotation, merge and failure controls are run against the
grouped output. Existing direct sample behavior is retained. No font/dependency or
license change; MIT, actual Apache-source notices and OFL remain separate.

Old visual failures, signature NOT_VERIFIED and untested Windows/macOS/GUI/PDFUA/
broad interoperability remain. No blocked HTML/browser experiment or push is done.
