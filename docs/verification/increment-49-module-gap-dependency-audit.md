# Increment 49 independent non-paint gap review

Baseline: b44f127; pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Read AGENTS.md. Reviewed increment49 rich-cell adaptation; this audit does not claim module completion. Inventory has 14 actual modules; no Complete status.

| Actual upstream module | Status | Current behavior / gap | External production dependency declarations |
|---|---|---|---|
| ofdrw-core | Partial | Typed basic models, resources, annotations, PageBlock and bounded paint subsets exist. General model/API coverage and group opacity remain incomplete. | jaxen:jaxen, org.bouncycastle:bcprov-jdk18on, org.dom4j:dom4j |
| ofdrw-pkg | Partial | Safe ZIP/path/read/write foundation exists. Upstream virtual-container hierarchy/API parity pending. | commons-io:commons-io, net.lingala.zip4j:zip4j |
| ofdrw-layout | Partial | Real paginated plain/rich paragraphs, left/center/right alignment and weighted tables exist. Typed styled cells now support independent font/size/spacing/alignment/color, measured vertical placement and minimum row height inside existing unsplit/header pagination. Justification, row splitting, rich span text and explicit-size PNG/JPEG cells now exist; mixed image/text cells and full upstream engine remain gaps. | com.twelvemonkeys.imageio:imageio-tiff, org.slf4j:slf4j-api |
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

## Increment 49 reviewed adaptation

Six existing Partial source bindings (Paragraph,Span,TxtLineBlock,ParagraphRender,Cell,CellContentDrawer) extend notes/evidence for bounded FlowSpan-rich cell content and shared snapshots/wrapping. TxtGlyph stays Pending: original width/spacing controls do not port its class/API. Typed rich-cell/table pagination is an original .NET adapter, not an upstream Table/rich-Cell/merged-cell API. Plain/rich/image are exclusive; common measured baselines/row alignment, strict fit, atomic shared MaxSpans and repeated-header emitted output/work limits apply. Null font/size/color inheritance, actual metric line boxes, scalar CRLF handling and overflow rejection intentionally differ from original Java behavior. No new statuses or Complete claim:570mainJavafiles129Partial441Pending0Complete. All14module statuses and92dependencies unchanged; no package/font/asset additions.
