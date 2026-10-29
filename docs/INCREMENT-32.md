# Increment32: Composite clipping reliability investigation

Continues `026cf055ebfcfcf31cf892ebc9f069872283be05` in the same independent .NET10 project. The pinned MIT upstream remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`; copyright and existing dependency/font notices remain. This checkpoint adds reproducible diagnostics and honest sample limitations, **no runtime rendering fix or expanded feature**.

## What the four-page failure actually shows

The original owned OFD/PDF are frozen in [the diagnostic sample](../samples/documents/composite-clipping/README.md), with their original SHA256 values. `scripts/diagnose_composite_clips.py` independently reads the actual XML using Fraction matrices and intersects the painted path, child clip, wrapper clip, child Boundary, nominal unit box and outer Boundary. It does not use the product expander or a product-generated flat PDF as its geometry oracle.

The exact world rectangles are `[26,27,28,30]`, `[26,29,34,35]`, empty, `[28,29,36,37]` mm on 60×60mm pages. At120×120 pixels, Cairo is exact on all four. Splash remains **29>1 on all four**, with11/28/3/32 pixels exceeding tolerance1. The empty intersection still produces3edge pixels. These are actual output defects against the chosen geometric pixel requirement, not a passed compatibility gate.

The same default Splash maxima29 persist at240×240 and480×480. Bad-pixel counts become21/56/5/64 and41/112/9/128. All12native buffers and all12Cairo product buffers exactly match independent geometry. Increasing resolution does not turn the original120px gate into a pass.

## Layered evidence, and its limits

The owned classic PDF1.7 control contains no OFD conversion, fonts or product code. A direct final rectangle, and a Form without a transparency Group, match the analytic buffers. An otherwise identical isolated transparency Group already produces Splash edge errors29; a softmask is not required. One final Alpha mask reproduces those edge errors, and two intersected Alpha masks reproduce the original product's four default buffers. Cairo matches every control at all three resolutions.

The independent reviewer tested88raw PDF pages: Alpha/Luminosity, Gray/RGB/omitted group colour space, explicit backdrop, AIS, tight BBox, isolation/knockout and identity transfer variations did not remove the error. An exact integer page/CTM control, without millimetre conversion, still fails29. That rules out millimetre roundoff as a necessary cause in this reproduction. Turning vector AA off worsens these product buffers to235; it is diagnostic evidence only.

PATH Splash is actually **Poppler26.05.0** from the environment wrapper, while `/usr/bin/pdftoppm` and Cairo are25.03.0. Earlier generic25.03 labels did not distinguish the wrapper. Both actual Splash versions produce identical original four RGB buffers, so this case is not explained by that version difference. Current tool paths, versions and hashes are recorded.

The source/installed-binary investigation separately records4×4coverage and gamma contributions. Edge RGB `(226,236,248)` equals source `(20,100,200)` over white at mask alpha32/255; it also rounds to the same RGB at31/255, so colour alone does not uniquely identify alpha. Corner RGB `(251,253,254)` is consistent with alpha4/255. Observations support transparency-group boundary coverage and subsequent mask composition as the mechanism in these files. They do not establish the exact fixed-version source line or a formal PDF conformance violation. The retrieved maintainer-mirror source is a mechanism aid, not an asserted exact source match for the installed binaries; it is not copied into this project's source or deliverable.

A separate authored read-only probe of the exact installed26.05x86-64 binary actually observed940fractional AA coverages:924were4/16samples→gamma32,16were1/16→gamma4, with line adjustment false. The probed four output buffers are unchanged. This is stronger than an RGB-only inference, but the private-ABI probe does not map every call to an individual PDF object or establish why plain/group scanning differs. Its source/log are retained for bounded diagnosis; no preload binary, copied Poppler source or disassembly is distributed.

No safe semantics-preserving product correction was established. We kept the runtime source and output unchanged. The earlier hard-clip candidate remains rejected; there is no coordinate snapping, reference replacement, different renderer substituted for acceptance, increased tolerance or silently dropped group/clip. No claim is made that the discrepancy is impossible to fix.

## Public sample impact

The existing public Composite source sample is **affected**. Independent Fraction geometry and straight-alpha source-over in unobstructed pixel regions find a third-page nominal-box edge at world y75: Splash produces15pixels below that edge at360×300, max18>1. The colour `(252,238,237)` is consistent with source `(220,40,20)` at effective alpha20/255, and with object alpha160 multiplied by mask coverage32/255. Native is exact and Cairo stays within1 in that selected region. The source page2 repeated translucent-fill region separately has Cairo max2>1; it is retained as a quantization discrepancy, not a pass. The edited sample also inherits these limits: pages1/2 repeat source2 (Cairo2), page3 rotates source1 (selected ROI within1), page4 crops source3 (Splash18 on15pixels). All21native/Cairo/Splash ROI comparisons retain their individual results. Selected regions are not full-page or full-font visual certification.

The old14representative flat-control gates remain passing, but both sides use the same PDF clip exporter. They establish expansion/rewriting agreement, not an independent proof against shared rasterization errors. The new independent geometry evidence corrects that practical limit without changing the original controls or samples. See the committed independent ROI report for coordinates, hashes, and edited-page mapping.

## Verification, coverage and recovery

On Debian13linux-x64 / .NET SDK10.0.403/runtime10.0.14, a fresh build and publish pass419standalone tests and23packaged checks. The125-call Composite CLI pipeline passes actual page editing/merge, Unicode, attachment extraction, navigation and its documented flat controls. The new diagnostic runs the published CLI from an empty-PATH directory, regenerates the exact original PDF, retains180pixel records, and **returns1 with `passed:false`**. That expected failed diagnostic is not counted as a visual pass.

All90tracked runtime source/project files match the starting checkpoint. Fresh DLLs are not byte-identical to the pre-commit31publish: their embedded informational Git revision changed from5c54b4d to026cf055, and deterministic identifiers also differ. We do not use a false binary-identity assertion; actual OFD/PDF/native outputs, source bytes and independent references are checked instead.

The fixed570-source inventory remains **112Partial /458Pending /0Complete**,7Partial/7Pending modules. This investigation earns no API or parity status. The next selected core dependency is bounded structural nested PageBlock: pinned `CT_PageBlock.java` and `PageBlockType.java` are still Pending, while original ContentExtractor/PdfboxMaker/AWTMaker really recurse into them. First support only ordered structural grouping with explicit depth/node/expanded-work limits; refuse ambiguous group Boundary/CTM/style/opacity rather than ignore them. That read/write/extract/render/PDF/merge/edit chain is separate work, not implemented in this checkpoint. Wrapper opacity/inheritance and Region expansion remain deferred.

Historical rich Splash IoU `.9430892125931396<.95`, extra native TTF rotation3pixels/max13, composed Cairo2>1, PNG Splash128/160/192, original Java AWT coordinate/image/font discrepancies and Region getter failures remain. Windows/macOS/OFDGUI/PDFUA/accessibility/fullschema/complex shaping/fullAPI/signing remain unverified. Crop/delete/hide/flatten are not redaction. No external action is executed, and no signature key, business repository, account permission, deployment, NuGet or Release is involved.

Independent review, full bundle restore and the exact authorized private-remote SHA/tree are recorded in this checkpoint's delivery receipts. The recovery package retains every prior sample payload and the new owned diagnostic sources, PDF/OFD/PNG buffers and reports; installed binaries, preload `.so`, downloaded Poppler source, caches and restored build trees are excluded.
