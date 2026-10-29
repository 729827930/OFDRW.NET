# Increment43 Pattern edge diagnosis and bounded precision repair

The original60 failures in the fixed70-point corpus are explained by unstable binary inverse/modulo/polygon predicates. For this corpus, no additional Reader transform provenance is needed: all19 actual expanded Pattern matrices in the original source/edited OFDs equal the original XML hierarchy composed with exact fractions. This does not establish exact original-hierarchy behavior for arbitrary decimal transforms.

## Preserved reference and actual reproduction

The original42 OFDs, images,70-point expected values and tolerances remain unchanged. A read-only public Reader probe, compiled in this artifact directory against the audited frozen42 libraries, obtained7 source and12 edited Pattern instances, including shared templates, two-level Composite placement, quarter-turn and crop. `matrix-provenance.json` compares every actual canonical world coefficient with an independent Fraction composition:19/19 matrices, all6 coefficients equal, every difference0. Reader/Core matrix implementation hashes also remain equal to the42 reviewed source snapshot.

`subsample-diagnosis.json` preserves every original70 expected RGB value. With exact outer eligibility held fixed, the old binary inverse/modulo/cross calculation predicts all70 actual source pixels and all70 corresponding rotated pixels. There are83 differing source subsamples producing60 failed source pixels, and62 differing subsamples producing44 failed rotated pixels in that same fixed set. Exact source/rotation hit counts agree for every point. No finite-expansion image is used to redefine the expected values.

For example, source pixel(18,88), subsample(3,5), has world position(295/32,1419/32). Its exact local point is(23/32,1), outside the half-open dot. The old inverse produces approximately(0.7187500000000008,0.9999999999999971), admitting one extra sample:41 hits rather than40. ExpectedRGB(108,196,146) becomes the observed(104,194,143).

`minimal-nested-quarter.ofd` is a separate two-page, five-XML, font-free and image-free reproduction. It retains the two-level dot resource and the two original world placements, followed by the corresponding quarter-turn. Two actual frozen42 renders reproduce70/70 original source values,70/70 corresponding quarter-turn values, all60 original failures, and the complete97-pixel/291-channel/max8 rotation disagreement. The new fixture contains no template or unrelated brush/text/image dependency. Commands and hashes are in `minimal-repro-calls.json`.

## Outer ownership is a separate part of the repair

Do not label all subsequent outer-eligibility failures as binary rounding defects. The original42 whole-quarter97-point disagreement set contains two pixels beyond the fixed70 set at quarter coordinates(23,156)/(23,157). Three contributing ties have original leaf-local v=20 and u=3/32,13/32,23/32. A diagnostic local half-open owner/path Boundary excludes these ties, while the actual transformed device scan spans include them. Old source periodic inverse lands just below20, giving modulo near4; quarter inverse lands at20, giving modulo0. `outer-boundary-controls.json` separates these effects explicitly.

The additional32 candidate eligibility cases are independently retained by the main thread in `eligibility32-candidate.json`: all have exact source path/clip-edge witnesses,28 negative and4 positive sample-count deltas. That receipt is geometry witness classification, not a runtime trace identifying every rejecting Scan/mask operation. These cases combine a local-half-open oracle versus device scan/clip ownership convention with numerical effects. Neither this report nor those witnesses establish a normative pixel tie policy.

The implemented joint repair uses one bounded canonical local-half-open policy for the periodic cell, eligible straight owner contours and eligible filled straight Path clip groups. It retains Area union/group intersection and their canonical transforms, and evaluates rational grid samples together rather than accepting the old device Scan/mask decision first. This is an explicit bounded adaptation for consistent coverage, not a claim that GB/T33190 mandates these digital tie decisions. The original70 and preselected ROI expectations are not changed.

Exact periodic membership remains available when joint straight coverage is ineligible; other path/clip shapes retain existing coverage behavior. Arithmetic, retained geometry and per-sample work remain bounded and charged. This change adds no new paint family, group-opacity interpretation or broader Pattern semantics. Composite wrapper Alpha remains255-only.

## Canonical precision limit

`precision-counterexample.ofd` is a separate valid model-only control. Original decimal transforms0.1×0.2 compose to1/50. The actual public Reader canonical matrix contains0.020000000000000004. Its remaining coefficients are(0,0,1,261/50,43), as detailed in `hierarchy-loss-counterexample.json`. This control proves coefficient information loss; it was not rendered and is not asserted to demonstrate a visible defect.

Consequently the new predicate is exact in its bounded canonical scalar frame. It cannot reconstruct arbitrary original decimal hierarchy information already lost before that frame. A future claim of exact raw-hierarchy arithmetic would require carrying exact composed coefficients or original transform provenance before double composition/serialization. That broader change is unnecessary to explain and repair the original19-matrix corpus and is not claimed here.

## Mapping and verification scope

Only the existing Partial ImageMaker mapping is extended to the actual managed native precision repair, `ExactPatternSampler.cs`, named FortyThirdTests functions and these source/diagnostic receipts. No source class or module is promoted. Counts remain123Partial/447Pending/0Complete across570 main files and7Partial/7Pending/0Complete across14modules.

Source inspection and the isolated frozen42 reproduction above are this agent's completed work. Current-joint runtime tests and final published acceptance belong to the main thread; their final receipts are separate. Existing fixed bitmap/native-expansion and external backend failures remain recorded against their original references. Full-library visual parity, universal nested exactness and standard-mandated pixel ownership are not claimed.
