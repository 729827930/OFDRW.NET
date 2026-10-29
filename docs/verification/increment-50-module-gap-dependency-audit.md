# Increment 50 independent non-paint gap review

Baseline: 20eb162; pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Read AGENTS.md. Reviewed increment50 underline adaptation; this audit does not claim module completion. Inventory has 14 actual modules; no Complete status.

| Actual upstream module | Status | Current behavior / gap | External production dependency declarations |
|---|---|---|---|
| ofdrw-core | Partial | Typed basic models, resources, annotations, PageBlock and bounded paint subsets exist. General model/API coverage and group opacity remain incomplete. | jaxen:jaxen, org.bouncycastle:bcprov-jdk18on, org.dom4j:dom4j |
| ofdrw-pkg | Partial | Safe ZIP/path/read/write foundation exists. Upstream virtual-container hierarchy/API parity pending. | commons-io:commons-io, net.lingala.zip4j:zip4j |
| ofdrw-layout | Partial | Real paginated plain/rich paragraphs, left/center/right alignment and weighted tables exist. Typed styled cells now support independent font/size/spacing/alignment/color, measured vertical placement and minimum row height inside existing unsplit/header pagination. Rich span text, bounded span underlines and explicit-size PNG/JPEG cells exist. Row splitting, merged/spanned cells, mixed image/text cells and full upstream engine remain gaps; pinned upstream has no justification enum and no automatic Table API. | com.twelvemonkeys.imageio:imageio-tiff, org.slf4j:slf4j-api |
| ofdrw-font | Partial | Metrics and selected glyf/CFF1 outlines plus explicit liga/kern exist. Broad shaping, discovery and font formats pending. | com.itextpdf:kernel, commons-io:commons-io, org.apache.pdfbox:fontbox, org.slf4j:slf4j-api |
| ofdrw-full | Pending | Aggregator/distribution parity pending; not a behavior-complete .NET module. | commons-io:commons-io |
| ofdrw-reader | Partial | Metadata/pages/templates/resources/annotations/navigation exist. Bounded region-filtered source baselines and immutable scalar/provenance hits exist; increment46 extends TextCode-local declared-origin inheritance including empty-code anchor updates. Semantic reading order, glyph-ink bounds and general extensible filters remain absent. | commons-io:commons-io, org.apache.commons:commons-compress, org.apache.pdfbox:jbig2-imageio, org.slf4j:slf4j-api |
| ofdrw-sign | Pending | Signing/verification workflow pending; deliberately outside this increment. | org.bouncycastle:bcprov-jdk18on |
| ofdrw-gv | Pending | Upstream module pending. | None directly declared |
| ofdrw-gm | Pending | GM cryptographic/signature structures and behavior pending. | org.bouncycastle:bcpkix-jdk18on, org.bouncycastle:bcprov-jdk18on |
| ofdrw-converter | Partial | Native raster/vector-PDF selected subsets exist. General input conversion/render parity and known strict visual checks remain incomplete. | com.itextpdf:font-asian, com.itextpdf:kernel, com.itextpdf:layout, org.apache.pdfbox:fontbox, org.apache.pdfbox:pdfbox, org.apache.xmlgraphics:batik-all, org.bouncycastle:bcprov-jdk18on, org.ujmp:ujmp-core |
| ofdrw-crypto | Pending | Encryption/decryption pending; outside this increment. | org.bouncycastle:bcprov-jdk18on |
| ofdrw-tool | Partial | Bounded merge/edit/attachments/navigation/links/text replacement exist. Full tool/API parity pending. | None directly declared |
| ofdrw-graphics2d | Pending | General Java2D-compatible drawing adapter pending; native Graphics project is selected behavior, not module parity. | None directly declared |
| ofdrw-archive | Pending | Archival workflow/API parity pending. | commons-io:commons-io |

## Increment 50 reviewed adaptation

Increment50: optional nonpositional FlowSpan.Underline/FlowUnderline (Offset=1.2mm, Width=0 automatic 5% run font size) shared by rich paragraph/table spans. Each nonempty run emits text then same-RGBA Butt stroke over full advance including tail spacing. Stroke-aware expanded line height, bounded parameter/fit rejection and MaxDecorations=20000 are intentional stricter adaptations: original Span setters are unchecked and original line height ignores underline. CellContentDrawer underline/delete-line is a different contract and remains unimplemented. No strikeout, merged cells, mixed inline images or full class/API parity; status stays Partial. Splash three blank underline lines missing at 240x200 remains failed despite Native/Cairo passes; correction of tiny bottom enclosure deficits affecting 19 paths is separate.

570 mappings: 129 Partial / 441 Pending / 0 Complete; 14 modules: 7 Partial / 7 Pending. All 92 production dependency declarations remain unchanged.

Existing binding repair: ContentExtractor now declares TextRegions.cs alongside OfdReader.cs for GetPageTextInRegion; DeltaTool target symbol drops explanatory `(local Deltas)` suffix so it names the real method. Before/final audit retained. Neither correction changes behavior/status.
