# Increment 47 independent non-paint gap review

Baseline: 5dc1a51; pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Read AGENTS.md. Reviewed increment47 styled-cell adaptation; this audit does not claim module completion. Inventory has 14 actual modules; no Complete status.

| Actual upstream module | Status | Current behavior / gap | External production dependency declarations |
|---|---|---|---|
| ofdrw-core | Partial | Typed basic models, resources, annotations, PageBlock and bounded paint subsets exist. General model/API coverage and group opacity remain incomplete. | jaxen:jaxen, org.bouncycastle:bcprov-jdk18on, org.dom4j:dom4j |
| ofdrw-pkg | Partial | Safe ZIP/path/read/write foundation exists. Upstream virtual-container hierarchy/API parity pending. | commons-io:commons-io, net.lingala.zip4j:zip4j |
| ofdrw-layout | Partial | Real paginated plain/rich paragraphs, left/center/right alignment and weighted tables exist. Typed styled cells now support independent font/size/spacing/alignment/color, measured vertical placement and minimum row height inside existing unsplit/header pagination. Justification, row splitting, rich/image cells and full upstream engine remain gaps. | com.twelvemonkeys.imageio:imageio-tiff, org.slf4j:slf4j-api |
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

## Increment 47 reviewed adaptation

Four bounded cell behavior mappings become Partial: Cell, CellContentDrawer, canvas TextAlign and VerticalAlign. New .NET FlowTableCell/AddStyledTable/FlowVerticalAlignment adapt independent text style and Top/Center/Bottom placement into existing automatic unsplit rows/header pagination. Whole-cell MinimumHeight and table row pagination are original .NET extensions, not invented upstream Table APIs. Default Center matches original drawer; legacy AddTable retains Top behavior. Measured line boxes, explicit fonts, safe scalar wrapping, null/enum validation and strict unfit failure intentionally differ from original canvas font-size baselines/overflow. No module status changes or Complete claims.570mainJavafiles now129Partial441Pending0Complete. Upstream dependencies above remain declarations, not .NET packages; no new dependency/font/asset. See increment-47-upstream-report.md and source manifest for exact pinned original controls.
