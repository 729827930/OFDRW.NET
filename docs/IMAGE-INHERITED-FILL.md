# Images under inherited fill

Current update: [inherited radial image fills](IMAGE-INHERITED-RADIAL.md) now
receive the same bounded validation-only policy. The171 axial evidence below
is historical and remains unchanged; neither image policy paints a gradient.

An ImageObject can now coexist with a valid inherited axial FillColor in its
own DrawParam/Relative chain, layer or Composite parent. Previously the shared
paint resolver misclassified it as a gradient-fill consumer and refused the
whole conversion. Images use their decoded RGB/alpha and object Alpha; a pen
fill must not tint pixels, multiply their opacity or create a gradient shader.

The exception is narrow: `ResolvePaintStyle` on an Image, an inherited rather
than inline color, and the existing supported Direct axial declaration. The
outer and every stop color space are validated in the current catalog, with
all existing RGB8/model/style limits, before returning an unused fill. Axial,
radial and pattern shader fields remain null. `Style.Fill` is the unused
transparent placeholder; image consumers must use `Style.Alpha` with the
intrinsic pixel alpha. The legacy solid-only `ResolveStyle` still refuses a
complex fill rather than claiming a solid color.

Basic image queries/output remain unchanged. Text gradient consumers, inline
Image color children, gradient strokes and resource pattern fills remain
unsupported. Unknown maps, bad stops and missing/wrong color-space resources
are not silently ignored. A hidden Image still validates the selected inherited
axial declaration. Returning no fill shader must not bypass image resource
lookup or decoding, even when the pen color Alpha is0. Existing object visibility,
geometry, clipping and image-codec policies are not broadened.

Native still uses intrinsic alpha × object Alpha, SVG uses the image opacity,
and PDF keeps its existing image alpha and isolated image/soft-mask representation.
No new gradient paint, CTM-inverse requirement or geometric-clip mode is applied
to the image. Native/PDF/SVG drawing algorithms and their strict visual thresholds
were not changed.

## Evidence and scope

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
`ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java`,
`drawImageUnit`, obtains pixels and object/style alpha and calls
`renderer.drawImage(handle, imageMatrix, alpha, ...)` without a tint color.
Its `style/StyleResolver.java` keeps Alpha local rather than inheriting it like
pen fields. This supports the selected managed image policy, not complete Java
axial-DP loading/renderer equivalence or general normative OFD conformance.

[The Chinese two-page fixture](../samples/documents/image-inherited-fill/README.md)
combines real RGBA PNG, an actual gradient Path, explicit solid Text, nested
Composite instances, template/layer parameters, normalized image clips and a
sheared image. The control uses a transparent basic nearest image parameter,
which was already supported; gradient Paths keep the same inherited paint.
PageRes resources and duplicate/quarter-turn/merge have additional actual tests.

Final targeted6/0, logical suite1328/0 and23 ordinary published checks pass.
Six color/object-alpha combinations preserve Native/PDF/SVG output byte-for-byte
against their basic controls; color Alpha0 does not erase the image. Wrong maps,
stop color spaces, inline colors, hidden bad references and malformed images
still refuse; style failure caching and atomic stream output are checked.
The old170 image-refusal assertion is superseded by a positive pixel comparison
on its original input. Its Text gradient refusal remains.

The fresh-directory probe executes13 CLI calls:12 success and1 expected bad-PNG
refusal. In the negative input the inherited color Alpha is0, but decoding still
fails with `PNG lacks IEND.` and no new PDF output. Independent ZIP/FontTools/
Pillow inspection resolves **12 objects and6 image placements total across two
pages**, with one RGBA payload. It explicitly checks source unused Axial/173
against control transparent basic/0 before comparing other effective fields.

Pypdf reads back one unique4x1 RGB image and its exact12 RGB/4 soft-mask bytes;
the zero-alpha pixel's hidden RGB is preserved. Chinese text remains readable
on the2 source and5 merged PDF pages. Only the **first page** has Native/Cairo
source/control whole-buffer comparisons at200x160, tolerance0: both zero. Both
source SVG pages and both PDFs are also actually byte-identical. These checks
prove selected unused-fill equivalence, not all-page/all-backend visual parity
or complete image/codec compatibility. Twenty-six older generated payloads
remain byte-identical; old strict probes are inherited, not rerun.

Earlier168 SVG1/1/2max1,167 ideal-circle96/max8, default8ppm, Splash/radial/rotation
and version-scoped PNG/Java/TIFF/GIF/JPEG failures keep their original boundaries.
Signatures remain NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF/UA and broad
interoperability remain unverified. No new full recovery, binary reproduction,
module promotion, push or deployment is claimed. Actual records are in
`artifacts/local-increment-171/` and `artifacts/image-inherited-171-probe/report.json`.

Later[radial Path parameters](RADIAL-PARAMETERS.md) expand only Path consumption;
the179 image update validates inherited radial declarations without consumption.
