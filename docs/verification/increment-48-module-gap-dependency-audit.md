# Increment 48 independent non-paint gap review

Baseline: 20dc04d; pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Read AGENTS.md. Reviewed increment48 image-cell adaptation; this audit does not claim module completion. Inventory has 14 actual modules; no Complete status.

| Actual upstream module | Status | Current behavior / gap | External production dependency declarations |
|---|---|---|---|
| ofdrw-core | Partial | Typed basic models, resources, annotations, PageBlock and bounded paint subsets exist. General model/API coverage and group opacity remain incomplete. | jaxen:jaxen, org.bouncycastle:bcprov-jdk18on, org.dom4j:dom4j |
| ofdrw-pkg | Partial | Safe ZIP/path/read/write foundation exists. Upstream virtual-container hierarchy/API parity pending. | commons-io:commons-io, net.lingala.zip4j:zip4j |
| ofdrw-layout | Partial | Real paginated plain/rich paragraphs, left/center/right alignment and weighted tables exist. Typed styled cells now support independent font/size/spacing/alignment/color, measured vertical placement and minimum row height inside existing unsplit/header pagination. Justification, row splitting, rich cells, mixed image/text cells and full upstream engine remain gaps; explicit-size bounded PNG/JPEG image cells now exist. | com.twelvemonkeys.imageio:imageio-tiff, org.slf4j:slf4j-api |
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

## Increment 48 reviewed adaptation

Cell,CellContentDrawer,canvasTextAlign andVerticalAlign remain Partial with bounded explicit-size PNG/JPEG image-cell placement notes/evidence extended. Typed immutable assets use existing decoders, resource writing and aggregate input/output budgets; automatic unsplit rows/repeated headers remain original .NET table behavior. Explicit independent dimensions and nine alignment combinations follow original cell placement. Natural sizing/partial dimension reset, nullswitch exceptions and negativeoverflow source behavior remain unsupported; .NET validates and strictly rejects unfit output. No new file/module status and no Complete claim:570mainJavafiles129Partial441Pending0Complete. All14module statuses and92dependency declarations remain unchanged; no new .NET package, font or asset dependency.
