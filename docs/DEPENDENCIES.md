# Dependency and license audit

The current .NET runtime implementation uses the .NET base class library and has no external NuGet runtime dependencies. The Java coordinates below describe the pinned upstream baseline; they are not dependencies selected for the .NET port. Audit tooling uses Python standard-library modules and public Maven Central URLs.

Audit date: 2026-10-27 UTC. Baseline: `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, root POM version 2.5.0. [All POM declarations](inventory/pom-dependencies.json), [complete POM structures/properties](inventory/poms.json), [published POM/license evidence](inventory/dependency-licenses.json) and [structured review findings](inventory/license-review.json) are retained for inspection.

## Evidence levels

“Declared” is the exact published POM's license metadata, following its published parent when necessary. “Text observed” means a license/notice or sample source-file header was independently fetched from the exact artifact and read; it is stronger than metadata, but does not establish rights for every file, bundled font, transitive dependency or modified copy. Sample headers cover the named source file only. A license identifier in this document is an audit classification, not a claim that the full dependency graph or a future redistribution has been approved.

All 19 direct external coordinates and six build plugins had published POMs retrieved, including parent inheritance (47 distinct POMs total). The audit does **not** resolve Maven transitives, run vulnerability scanning, inspect every class's provenance, or produce a complete distributable SBOM. Full transitive and chosen .NET replacement audits remain pending.

## All direct external Java coordinates

Module names below omit the `ofdrw-` prefix. Scope is `compile` unless marked `test`. Raw version expressions, effective versions, optionality and declaration source are recorded per POM in the machine inventory. `font-asian` needs per-file review; it must not be simplified to one blanket license based on iText branding.

| Exact coordinate | Declared license | Independently observed evidence / outstanding review | Direct modules and scope |
| --- | --- | --- | --- |
| `com.itextpdf:font-asian:7.2.6` | Various licenses (see individual files) | POM retrieved; source JAR URL 404; binary inspected for named notice entries and none found. Individual data/font licenses remain **unverified**. | converter |
| `com.itextpdf:kernel:7.2.6` | GNU AGPL v3 | Exact source header states AGPL/commercial choice; [iText's own licensing explanation](https://itextpdf.com/how-buy/AGPLv3-license) corroborates the model. No commercial license was checked or acquired. | converter; font (**optional**) |
| `com.itextpdf:layout:7.2.6` | GNU AGPL v3 | Exact source header states AGPL/commercial choice; full redistribution review pending. | converter |
| `com.twelvemonkeys.imageio:imageio-tiff:3.13.0` | The BSD License | Exact source header has BSD-style three-condition text. Full bundle/transitives pending. | layout |
| `commons-io:commons-io:2.16.1` | Apache-2.0 | Exact source JAR `LICENSE.txt` and `NOTICE.txt` retained. Additional included notices need preservation when applicable. | pkg, font, full, reader, archive |
| `jaxen:jaxen:1.2.0` | BSD License 2.0 (publisher's label) | Exact source header and [tagged project license](https://github.com/jaxen-xpath/jaxen/blob/v1.2.0/LICENSE.txt) show BSD-style terms including non-endorsement; do not infer “BSD-2-Clause” from the POM label. | core |
| `net.lingala.zip4j:zip4j:2.11.3` | Apache License 2.0 | Exact source header names Apache-2.0; full bundle review pending. | pkg |
| `org.apache.commons:commons-compress:1.28.0` | Apache-2.0 | Exact source JAR license and notice text retained. Included third-party notices require review. | reader |
| `org.apache.logging.log4j:log4j-slf4j-impl:2.16.0` | Apache License 2.0 | Exact source JAR license and notice text retained. Historical version recorded, no current security clearance implied. | converter (**test**) |
| `org.apache.pdfbox:fontbox:2.0.27` | Apache License 2.0 | Exact source JAR license and notice retained. This is distinct from copied parser source described as PDFBox 3.0.0. | font, converter |
| `org.apache.pdfbox:jbig2-imageio:3.0.3` | Apache License 2.0 | Exact source JAR license and notice retained; decoder behavior/native replacement review pending. | reader |
| `org.apache.pdfbox:pdfbox:2.0.27` | Apache License 2.0 | Exact source JAR license and notice retained; fonts/data/transitive notices require review. | converter |
| `org.apache.xmlgraphics:batik-all:1.19` | Apache License 2.0 | Source JAR URL 404; exact binary JAR license/notice and icon-license text retained separately. Binary not incorporated into the port. | converter |
| `org.bouncycastle:bcpkix-jdk18on:1.85` | No POM license declaration found | Exact source JAR `META-INF/LICENSE.md` is MIT; publisher [license text](https://www.bouncycastle.org/license.html) corroborates this. | gm |
| `org.bouncycastle:bcprov-jdk18on:1.85` | No POM license declaration found | Exact source JAR MIT notice plus `org/bouncycastle/LICENSE.java` retained. Full provider provenance/algorithm coverage pending. | core, sign, gm, converter, crypto |
| `org.dom4j:dom4j:2.1.4` | “Plexus” (publisher's label) | [Exact tagged project license](https://github.com/dom4j/dom4j/blob/version-2.1.4/LICENSE) contains custom DOM4J terms, including naming/credit conditions. Do not relabel as MIT/Apache based on metadata. | core |
| `org.junit.jupiter:junit-jupiter-api:5.5.2` | Eclipse Public License v2.0 | Exact source JAR EPL-2.0 and subcomponent notice text retained. | core, pkg, layout, font, reader, sign, gm, converter, crypto, tool, graphics2d, archive (**all test**) |
| `org.slf4j:slf4j-api:1.7.36` | MIT | Exact source header includes MIT grant and disclaimer. | layout, font, reader |
| `org.ujmp:ujmp-core:0.3.0` | GNU Lesser General Public License; URL names v3 | Exact source JAR `LICENSE.TXT` contains LGPL v3 and `NOTICE.TXT` is retained. An alternative implementation of the required matrix operations is a concrete option; no replacement was selected. | converter |

The converter's iText `kernel`, `layout` and `font-asian` dependencies are mandatory compile dependencies. Only the font module's `kernel` dependency is optional. Maven optionality does not grant a license exemption. JUnit in the reader POM omits its scope locally but inherits `test` from root dependency management.

## Dependency management and properties

The root declares these six managed coordinates. Managed declarations alone do not add dependencies; child declarations opt into them.

| Managed coordinate | Raw version | Effective version | Managed scope |
| --- | --- | --- | --- |
| `org.junit.jupiter:junit-jupiter-api` | `5.5.2` | 5.5.2 | test |
| `org.bouncycastle:bcprov-jdk18on` | `${bc.version}` | 1.85 | compile default |
| `org.bouncycastle:bcpkix-jdk18on` | `${bc.version}` | 1.85 | compile default |
| `commons-io:commons-io` | `2.16.1` | 2.16.1 | compile default |
| `org.apache.pdfbox:fontbox` | `${fontbox.version}` | 2.0.27 | compile default |
| `org.slf4j:slf4j-api` | `${slf4j.version}` | 1.7.36 | compile default |

Root properties are `project.build.sourceEncoding=UTF-8`, `maven.compiler.encoding=UTF-8`, `java.version=1.8`, `maven.compiler.source=1.8`, `maven.compiler.target=1.8`, `bc.version=1.85`, `fontbox.version=2.0.27`, `slf4j.version=1.7.36`, and `skipTests=true`. Converter adds `pdfbox.version=2.0.27` and `itext.version=7.2.6`; font adds `itext.version=7.2.6`; layout restates UTF-8 and Java 1.8; crypto/tool/graphics2d restate Java 8. Every raw/effective property is retained in `poms.json`. Internal module dependencies resolve `${project.version}` to 2.5.0; 44 internal direct declarations are recorded, including a test-only layout dependency in archive.

There are no profile, exclusion, system-path, classifier or plugin-dependency declarations in the audited POMs. The generator records these fields explicitly so later upstream additions are visible. This is a source-POM model for this fixed tree, not an invocation of Maven's effective-POM builder with environment/settings/super-POM defaults.

## All Java build plugins

All six are declared in the root build and inherited by children under Maven rules. Each exact published plugin POM declares Apache-2.0 (directly or through its parent); full plugin transitives and source/binary notices remain pending. These plugins are Java build/release tooling, not .NET runtime dependencies.

| Coordinate | Role |
| --- | --- |
| `org.apache.maven.plugins:maven-source-plugin:3.3.0` | Attach source JAR (`jar-no-fork`) |
| `org.apache.maven.plugins:maven-javadoc-plugin:3.6.3` | Attach Javadocs, doclint disabled |
| `org.apache.maven.plugins:maven-gpg-plugin:3.1.0` | Sign artifacts during verify; references Maven server configuration, which this audit does not read |
| `org.apache.maven.plugins:maven-surefire-plugin:3.2.5` | Test execution configured from `${skipTests}`, default **true** |
| `org.apache.maven.plugins:maven-compiler-plugin:3.12.1` | Java source/target/encoding |
| `org.sonatype.central:central-publishing-maven-plugin:0.12.0` | Publishing extension, `autoPublish=true`; never invoked by the inventory audit |

Because upstream skips tests by default, an upstream build success alone would not establish upstream test success. No Java release/publishing plugin is invoked here.

## Copied source and fixture rights

Preserve the upstream MIT [LICENSE](../LICENSE) and `Copyright (c) 2020 Quan guanyu`. Keep third-party notices separate; do not replace them with the root MIT license.

The following source-level evidence affects later migration even if the corresponding Maven dependency is removed:

- The font parser [README at the pinned commit](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-font/src/main/java/org/ofdrw/converter/font/README.md) says it is adapted from PDFBox v3.0.0. Multiple classes retain Apache headers, and several explicitly mention Batik-derived glyph code.
- `ItextOpenTypeParser.java` and `ItextTrueTypeFont.java` in converter explicitly identify iText 7.1.13 source as their origin. The declared runtime dependency is 7.2.6. Their exact copied-code provenance, original notices and licensing must be reviewed before adaptation; removing the Maven declaration does not resolve copied-code provenance.
- `OFDGraphics2DDrawParam.java` identifies a Batik-derived font-render-context method. `Type1SegSplitParser.java` identifies a Guava-derived helper. Exact origins/versions and applicable notices remain pending. The complete observed header/copied-code hint list is [source-provenance.json](inventory/source-provenance.json); it is a targeted text scan, not proof that no other copied code exists.

Seven standalone font files exist under upstream test resources: `simhei-cut1.ttf`, `NotoSerifCJKsc-Regular.otf`, `仿宋_GB2312_subset.ttf`, `NotoSerifCJKsc-Medium.otf`, `font_10.ttf`, `font_13132_0_edit.ttf`, and `type1_cff.otf`. Their paths and hashes are in [source-assets.json](inventory/source-assets.json). No per-file font license was found in the audited upstream tree. Names alone do not prove identity or embedding/redistribution rights. These files are not copied into the initial .NET fixtures. Embedded fonts/images in OFD/PDF fixture archives have not been exhaustively inspected and remain unverified.

## .NET adaptation decisions still required

Use the BCL for bounded XML/ZIP/filesystem/numeric work already in scope. Before adding fonts, graphics, PDF, image decoders or cryptographic providers, record the exact .NET package/native artifact and version, primary license text and notices, transitives, platform support, redistribution model and behavior evidence. iText's [AGPL/commercial model](https://itextpdf.com/how-buy) and UJMP's observed LGPLv3 text require an explicit implementation/licensing decision for any later use or derived code. No commercial entitlements or blanket third-party redistribution clearance are asserted by this foundation.

## Increment03 test-only tools and fonts

No NuGet or third-party runtime package was added. The managed SFNT reader and polygon pipeline are original C# implementations from format specifications/selected source semantics. The product does not link Java, FontTools, Pillow or Poppler.

Independent test tools were checked separately: FontTools 4.61.1 (MIT plus its external notices), Pillow 12.3.0 (MIT-CMU), installed Poppler utilities (Debian copyright records GPL-2 or GPL-3 and listed exceptions), and unmodified Liberation Sans (SIL-OFL-1.1). Exact installed notices are retained under [increment 03test-tool-notices](verification/increment-03-test-tool-notices/). Synthetic font outlines and PDF/vector/image fixtures are authored in this project; upstream fonts with unverified rights are not imported into that fixture set. Liberation bytes are used only in ignored local test outputs and are not committed.

The original Java reference runs in an isolated test directory. [Its 10 public artifact coordinates and hashes](verification/increment-03-java-dependencies.json) are separate from product dependencies; the added transitive `bcutil-jdk18on:1.85` MIT notice was read and retained. No Maven credential settings, signing keys or publish/deploy phases are used. Test-tool evidence does not establish a complete future distributable license graph or clear all upstream embedded assets.


## Increment04 licensed CJK asset and independent tools

Runtime still uses only .NET BCL. Original bounded glyf/CFF1/Type2/GSUB/GPOS and PNG/drawing code introduces no managed/native third-party runtime dependency. No existing Apache/iText font parser source was copied for this backend.

The exact official Noto CJK source and its Sans/LICENSE were read at noto-cjk commit `f8d157532fbfaeda587e826d4cd5b21a49186f7c`. Source SHA-256 `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`, Adobe copyright, SIL OFL1.1 name metadata and fsType=0 were verified. The separately OFL-licensed [renamed test derivative](../tests/Ofdrw.Tests/Fixtures/LicensedFonts/) retains complete license/copyright and source/derivative/license hashes; `prepare_cjk_fixture.py` records a deterministic FontTools4.61.1 derivation. Font embedding flags supplement, not replace, the license check. This audited external asset does not clear the unrelated upstream test fonts.

FontTools/Pillow/FreeType/RAQM and a system HarfBuzz10.2.0 test oracle are used only by independent acceptance; they are not linked/called by product binaries. The installed [HarfBuzz Debian notice](verification/increment-04-test-tool-notices/harfbuzz-debian-copyright) records MIT/Unicode/ISC and separately licensed test assets; no HarfBuzz test font was copied. Pillow's retained complete wheel license includes its FreeType/RAQM/bundled-library notices. Installed Liberation Sans and Java references retain the prior audit. Tool versions actually used and exact roles are in [drawing acceptance](verification/increment-04-drawing-acceptance.json). Future PDF/backend packages and transitives remain unselected and require a separate license/platform review before adoption.


## Increment05 PDF and notices

The PDF1.7 writer, vector Type3/ToUnicode programs, arc conversion, transparency forms and JPEG marker/table validator are original BCL code. No PDFBox/iText/PDFSharp/QuestPDF/native package is linked or installed as a product dependency. PDFBox/iText source-license findings remain pending for their untouched sources; selected exporter behavior is reimplemented without copying that code.

The PDF uses used-glyph outline programs rather than the original SFNT binary. Export rejects restricted/bitmap-only/no-subsetting flags and unsupported variable/color/SVG/bitmap appearances. The caller still needs rights. Audited Noto/renamed test derivative and Liberation assets retain their independent OFL audit. Selected Unicode source notices are copied into PDF metadata; a declared SIL OFL1.1 source also carries the full bundled [OFL text](../src/Ofdrw.Converter/Licenses/OFL-1.1.txt). This is notice preservation, not an automated rights decision for arbitrary fonts.

Independent PDF tests add only installed **pypdf6.10.0, BSD-3-Clause**, whose complete [notice](verification/increment-05-test-tool-notices/pypdf-LICENSE) was read and retained. Existing audited Poppler/Pillow/FreeType/RAQM/FontTools/HarfBuzz/Java remain test-only. JPEGs are generated from this project's own red/green pixels with Pillow; no external picture asset is adopted. PyMuPDF is not used. No tool/JAR/native library becomes a product dependency. Historical roles and runtime/platform limits are in [INCREMENT-05.md](INCREMENT-05.md).


## Increment06 managed JPEG adaptation

`Ofdrw.Imaging` adds original BCL JPEG Huffman/entropy/progressive/restart/IDCT/color reconstruction; PDF and native preview actually decode supported JPEGs. No ImageSharp, Skia, libjpeg, System.Drawing, native binary, Java service or third-party codec source is linked/copied. Primary JPEG T81/JFIF format references and selected unsupported profiles/resource limits are recorded in [INCREMENT-06.md](INCREMENT-06.md). Specification facts do not imply redistribution of specification text or full conformance. Existing test-only Pillow's decoder is an independent oracle with its previously retained notices; pypdf/Poppler/FreeType/HarfBuzz retain their existing audited roles, and no new test/runtime dependency was installed.

The72 JPEG fixtures and generated OFD/PDF/PNG samples contain authored pixels, project text and the licensed renamed CJK font. Persistent sample archives retain the font copyright, complete OFL1.1, exact source/derivative hashes and root code MIT text. PDF still uses Type3 vector glyph subsets/Unicode, not original binary-font embedding. fsType and notice declarations do not grant arbitrary font/image usage rights.


## Increment07 merge, ICC and licensed derivatives

The new Tool module uses original BCL XML/ZIP/SHA256 code. The ICC matrix/TRC engine is original format-based C#, not LCMS source; no new product/runtime dependency was linked. Format/reference facts and precise relative-colorimetric/noBPC subset are in [INCREMENT-07.md](INCREMENT-07.md). Unported inherited third-party source licenses remain separately pending; this increment does not adopt Java codec/CMM code.

Existing audited Pillow12.3.0's bundled **LittleCMS2.19** gains an explicit independent-test role: generated sRGB/matrix/curve fixtures and pixel conversion comparison. The full MIT LCMS notice is already retained inside [Pillow's notice](verification/increment-03-test-tool-notices/Pillow/LICENSE). No CMM binary is used by the product. FontTools4.61.1 generates a renamed OFL derivative with actual CFF outline/hmtx X scaling0.8; original Adobe copyright/OFL remains. Exact source/derivative hashes and method are in the acceptance report and durable sample notices. This is a modified licensed fixture, not an unknown external font. ICC charts and every preserved source OFD/PDF/PNG are authored test content. Existing pypdf/Poppler/FreeType/HarfBuzz and isolated Java licensing/roles remain unchanged.


## Increment08 layout font and tooling

`Ofdrw.Layout` is original BCL C# using existing project libraries; no Java/AWT/shaping/native layout runtime is linked. New118608-byte [OFL LayoutFont](../tests/Ofdrw.Tests/Fixtures/LayoutFont/) is subset/renamed from the same already-audited pinned official Noto original. It covers coherent Chinese prose and intentional negative-test glyphs. Exact source/derivative/license hashes, Adobe copyright, complete OFL and reproduction script are retained; previous fixture hashes unchanged. Runtime users must separately hold rights to their supplied assets.

Existing audited FontTools4.61.1 creates this derivative; Pillow12.3.0/FreeType and pypdf6.10.0/Poppler independently verify layout/output; isolated original Java only reads text/resources/pages/images. No new test/runtime dependency was installed. Native4x smalltext accuracy fails some added diagnostic masks despite passing PDF masks; notice retention and font legality do not establish raster fidelity or full typography conformance.

## Increment09 raster evidence and sample rights

The historical4x diagnostic above is resolved at its unchanged thresholds/references by original managed8x bounded-tile sampling; [INCREMENT-09.md](INCREMENT-09.md) separates the root-cause evidence from full raster/typography conformance. Filled arcs reuse the project's existing original bounded endpoint geometry; no third-party runtime code, test tool or new font was added. Independent analytic ellipse clipping and existing audited FontTools/FreeType/Poppler/pypdf remain test-only.

New ignored local sample archives contain owned text/geometry and unchanged renamed Noto OFL data. Optional glyf samples also contain the unmodified previously audited Liberation Sans Regular (SHA256 `bade59d822652f76e6941aa87b40a87c13d1cc70db98ededb5011127efafd1d3`); its complete retained Debian copyright/OFL notice accompanies those samples. No full font is newly committed. Earlier manifests/assets and the original failed diagnostic remain intact. Code MIT does not replace font licenses or grant arbitrary input rights.

## Increment10 original pen/layout code and independent Cairo role

The managed polygon stroker, sample-bit clip compiler and pagination planner are original BCL C#, not copied Java/AWT/native-library code. No new product package, runtime dependency, font asset or test installation was introduced. The same licensed renamed Noto CJK subset is used; unsupported missing glyphs still reject explicitly. Upstream MIT and all prior third-party/font notices are unchanged.

Existing Poppler-utils25.03.0-5+deb13u4 gains the `pdftocairo` independent test role. Installed Cairo1.18.4-1+b1's exact notice was read: LGPL2.1 or MPL1.1, with some more liberal per-file terms; both the complete bundled MPL notice and LGPL2.1 text are retained. Pixman0.44.0-3's MIT copyright/permission notice was read and retained. [Exact notice hashes/versions](verification/increment-10-test-tools.json). These are external test executables, not linked/shipped product libraries. Existing audited OpenJDK21.0.12.1 additionally supplies isolated BasicStroke geometry/contains reference tests; no Java process is part of product execution. Existing FontTools/Pillow/FreeType/pypdf audits continue to apply. No Adobe standard PDF is redistributed; only normative references and authored fixtures are retained.

## Increment11 original rich layout, vector glyph Forms and color validation

No product/runtime/test dependency or font was added/installed. RichFlow, word-mask iteration, strict JSON DTO/converters, shared PDF glyph Forms and color bounds are original BCL C#. Existing audited FontTools/Pillow/FreeType/Poppler/Cairo/Pixman/pypdf and isolated Java only verify outputs. Renamed Noto LayoutFont and unmodified Liberation Sans Regular use their already retained OFL/copyright/provenance; both exact font hashes are checked from generated OFDs. No font search/fallback or arbitrary JSON path access exists: every font path is a caller CLI argument. PDF still does not embed original SFNT binaries; it draws outline Forms plus invisible Type3/Unicode text and retains existing embedding/subset-rights checks and notices. Code MIT never replaces font rights. Root-cause/failed d1 PDF candidates use the same owned geometry/text and licensed font; no standards PDF or external code is redistributed.


Increment12 adds no runtime dependency or new font source. After container restart removed/tmp, existing `scripts/reference/prepare_java_reference.py` reconstructed the same267source reference-reader files and already-audited SHA-pinned public Maven artifacts. The original Noto Sans CJK SC at fixed commit f8d157532fbfaeda587e826d4cd5b21a49186f7c was restored and SHA256 rechecked as2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b, OFL text6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2. Existing renamed OFL fixtures and retained tools/notices apply to editing/PDF samples. Java remains isolated test-only; no user's font, application file, credential or service was consulted.


Increment13 adds no runtime dependency. Its distinct-font collision fixture is an offline renamed CFF derivative of the existing OFL LayoutFont, with.8x outlines/hmtx, renamed name/CFF FD fields and retained Adobe/OFL notices. FontTools independently remeasures sourceDeltaX after changing metrics; the original wider-tracking variant remains a diagnostic. Generic96triangle PDF/PNG controls are authored, not imported user documents. Existing audited Python/Poppler/JDK/Java-reference tools remain tests only. Library attachment saving was attempted only through the current Library skill's required prepared helper and failed before preparation with a connection/network error; no alternative storage, credentials or ID was fabricated.

Existing NumPy2.3.5 is used only by independent array/pixel probes (not installed anew). Its NumPy BSD3 and full bundled-component notice text was read from the installed distribution and retained as `verification/increment-13-test-tool-notices/numpy-2.3.5-LICENSE.txt`, with SHA/version in increment13test-tools.json. No NumPy or bundled native binary is redistributed as a runtime dependency.


Increment14 adds no runtime/test dependency or font source. Actual object-edit fixtures reuse the licensed renamed LayoutFont; independent TTF proof uses the already-audited unmodified Liberation asset. Existing Python/NumPy/FontTools/Pillow/pypdf/Poppler/JDK tools are isolated reference tests with retained notices. Exact-fraction tie/candidate counterexample inputs are authored, not imported user content. A current Library helper refresh and exactly one authorized retry failed before preparation with a connection/network error and no Library identity; there was no direct/alternate-service fallback or credential creation/extraction.

Increment15 adds no runtime dependency/font/codec. Its owned appearance fixtures reuse the audited renamed OFL LayoutCJK program and existing pinned test-only Java/Pillow/pypdf/Poppler tools. Original notices/rights remain; no Library or alternate service upload was attempted.

Increment16 adds no runtime dependency or new font source. Public owned samples reuse the unchanged audited renamed LayoutCJK OFL program, with full source notice and Adobe copyright; no raw font/cache/archive duplicate is uploaded. FontTools/Pillow/pypdf/Poppler and pinned Java remain test-only. No Library or external-service upload occurs.

The increment16 two-reader cache oracle additionally uses a renamed, OFL hmtx-only derivative of the already audited LayoutFont; source/name/hash provenance is preserved with test evidence. Public sample font bytes remain unchanged.

Increment17 introduces no runtime dependency, font source or asset license. Multi-code tests and the updated small sample reuse the same unchanged renamed OFL LayoutFont and owned geometry/pixels; Java remains isolated reader reference only. No raw-font/cache/archive duplicate or external upload service is added.


## Increment18

Increment18 runtime remains BCL-only. Annotation index/model/editing and static-vector PDF flatten add no NuGet/native dependency. Owned sample text/pixels and unchanged audited renamed LayoutCJK embedded OTF retain MIT/OFL provenance. Original pinned Java annotation-reader adapter and existing independent Pillow/pypdf/Poppler are test-only; no uncertain upstream fonts, Java service or new runtime package is incorporated.

The isolated original AWT oracle additionally uses exact UJMP0.3.0(LGPLv3),FontBox/PDFBox2.0.27(Apache with included notices),CommonsLang3.18.0/CommonsLogging1.2(Apache),iTextkernel/io/commons7.2.6(AGPL per exact publisher POM/source headers). Publisher checksums, source pins/headers and available binary LICENSE/NOTICE text are retained in increment18 evidence. iText binary/source archives lack a full matching license file; official GNU full-text retrieval returned proxy403 and was stopped, not claimed obtained. This is a bounded test-only provenance/notice review, not full legal/transitive/asset clearance or an adoption decision for runtime/redistribution. No JAR/native/test-font asset from these dependencies is committed or linked into the product; the actual render asserts the existing audited embedded OFL CJK font is used without replacement.


## Increment19

Increment19 adds original BCL resource budget/cache and supported annotation copying; no runtime or test dependency is added/fetched. Real samples reuse the exact audited unchanged embedded LayoutCJK OFL font and owned pixels. Original Java reader/AWT classpaths reuse prior audited test-only jars and no fallback font; no JAR is committed or product-linked.

Increment22 introduces no external package, copied third-party source, new font or native runtime. The already owned managed PNG decoder moved from Graphics to the existing Imaging project with a compatibility facade and early pixel budget. New asymmetric2×3RGBA assets are self-generated. Existing OFL CJK subsets/embedded samples keep their original audited license/source; Java/Poppler/Pillow/pypdf remain isolated verification tools. PNG annotation acceptance does not establish arbitrary codec/ICC or font rights.

Increment23 adds no runtime package, native service or new licensed font. Text Watermarks reuse existing embedded document fonts after actual cmap/outline/rights-flag checks and the existing audited OFL test subsets. FontTools/FreeType/pypdf/Poppler/Java remain verification tools only. Owned synthetic font/PNG budget controls are generated by test code; sources/rights and original failure evidence are retained. Fonts without permitted outline subsetting are explicitly outside the exportable text-annotation subset; flags alone do not grant legal usage rights.

Increment24 introduces no runtime or test dependency/font download. Attachment payload fixtures are own UTF-8/empty files and an existing own MIT/OFL project-generated PDF. CRC-32 table implementation is original managed code, checked against the standard123456789 test vector and independent ZIP tooling; no copied third-party checksum source. Pinned Java reader is test-only reference. Existing font/OFL provenance and all prior failure assets remain.

Increment25 uses existingBCL, SHA256 and ZIP/Flate code with no newdependency/fontdownload. Test-only existing audited Poppler/pypdf/PDFBox/Java tools inspect actual embeddedpayloads; none enters .NET runtime or is copied into Git. New samples reuse previous ownMIT/OFL files. OfficialPDF32000 fullreference retrieval was blocked by toolsize/proxy403 and not retried or redistributed; limited tested syntax is not formalcertification.

Increment26 adds no runtime/test package/fontdownload or copied implementation. Navigation data/labels and bounded adversarial controls are ownMIT; existingOFLbodyfonts/attachmentPDFs reused. Existing audited JavaOFDRW/PDFBox, pypdf and Poppler are isolated test references. FullPDF32000 denied reference was not retried; inaccessibleofficial2.0.27Javadocs did not lead to a dependency/source fallback. Testinterop is not formalconformance certification.


Increment27 adds no runtime/test package/font or implementation download. Pinned MIT action/graphic source defines the bounded adaptation. Existing audited Java/PDFBox/pypdf/Poppler/Pillow remain isolated test references. A pre-existing bundled scanned GB/T reference was read locally for defaultBoundary/current-space interpretation; no standard PDF/scans are newly redistributed and its asset rights are not assumed from root MIT. All samples are owned plans/data over prior audited MIT/OFL bodies. No new network reference attempt or source fallback. GUI/full normative certification remains unverified.

The one-off local scanned-source inspection used already-installed PyMuPDF1.26.6, whose installed primary metadata states dual GNU AGPL3.0/Artifex commercial licensing. No PyMuPDF binary/code or standard PDF/scans are distributed or required by product/acceptance/recovery. This records a reference-tool boundary, not a new product dependency.


Increment28 introduces no runtime/test package/font download or copied implementation. Template/link/Region primary source was read at the same MIT pin; original adaptation uses BCL only. Existing owned mixed CJK/PNG/PDF payloads and audited OFL font are reused; original Java11controls and existing pypdf/Poppler/Pillow remain isolated test references. No standard scans, Java jars, new fonts or third-party runtime are distributed. Existing historical source/asset notices remain required.


Increment29 adds no package/font download, new runtime/native dependency or copied implementation. The original managed parser/hit and link lifecycle reuse BCL and existing audited OFL CJK/owned PNG/PDF payloads. Fourteen pinned MIT Java primary-source identities/quoted excerpts are recorded with hashes and full MIT notice, not product dependencies; already-audited JDK/JAR/Poppler/pypdf/Pillow remain isolated reference tools. Existing scanned standard was locally read, not redistributed or assigned root-MIT rights. Original Java getter failure and fullschema limits remain documented.

Increment30: [bounded nonzero owner-local Region/identityCTM and pure world translation evidence, validation and remaining ambiguity](INCREMENT-30.md). No new dependencies/fonts or Complete mappings;107Partial/463Pending/0Complete. Action-specific/OFDGUI hit semantics and all historical visual failures remain unverified/failed. Next recommended core chain: bounded reusable composite vector resource expansion, not implemented in30.

Increment31: [document-scoped single-level composite vector read/write/render/PDF/merge/page chain, budgets, P2 fix and explicit renderer limits](INCREMENT-31.md). Existing MIT/OFL assets only, no new dependency.112Partial/458Pending/0Complete; five new bounded core mappings. Raw scene identity remains separate from placed renderable snapshots; actual clipping/style/resource restrictions and new Splash29>1 false gates remain explicit. Rejected hard-clip candidate is preserved, not shipped. Region/GUI/full API parity is not expanded.
## Increment32 test-tool version precision

The environment's PATH `pdftoppm` is a wrapper using Poppler26.05.0; `/usr/bin/pdftoppm` and `pdftocairo` report25.03.0. Earlier generic25.03 labels should not be read as proof of the wrapper's actual binary version. Both Splash versions reproduce the four frozen failures byte-for-byte. The current receipt records actual paths/version output/hashes; these existing external GPL test tools are not runtime references or redistributed binaries. A maintainer-mirror Splash source was inspected as a mechanism clue, with its commit/version limitation and copyright/license recorded separately; no copied GPL implementation enters the MIT library, source delivery or recovery archive. An authored MIT private-ABI read-only diagnostic probe is test evidence only, not a supported native runtime adapter.

## Increment33 assets and reference

No newruntime/NuGet/test package or fontdownload. Small PageBlock documents are self-generated MIT with the existingOFL CJK fixture embedded only where needed; notices accompanysamples. PinnedJava model/render checks use the same20previously auditedjar/class inputs. Owned probe source, generatedPDF/PNG/OFD andhash receipts are preserved; an explicit three-file exception retains the original MIT pre-header-fix Ofdrw.Core.dll, HeaderProbe.dll and its runtimeconfig in ignored recovery evidence, solely for the measured before/after budget reproduction. It is not a current runtime distribution. No jars/native/testpreloadbinary added. Existing annotation/Composite rendererlimitations are not a license or compatibility certification.

Increment90: TIFF Deflate8/32946 adds an independently authored managed RFC1950/1951 dependency adapter (`ZlibInflater.cs`), no new NuGet/runtime/native codec package. Preset dictionaries and unsupported TIFF interpretations refuse. Python zlib/Pillow-libTIFF and public Java ImageIO are isolated reference tools; no codec implementation was copied or shipped. Existing root MIT, separately identified Apache-derived source and OFL font terms remain unchanged. See INCREMENT-90.md and the fixture provenance.


Increment91 adds no runtime dependency. Test-only `SourceSpanOracle.java` preserves four exact matching methods and the outer loop from MIT OFDRW KeywordExtractor at the fixed upstream commit; original author/copyright and MIT permission remain, with hashes in `tests/reference/source-span-provenance.json`. Owned adapters do not execute original AWT/font positioning. The independent Python string oracle and published-DLL consumer are test-only. Existing Apache-derived collection NOTICE and separate OFL font terms remain unchanged; the repository MIT license does not replace them.
