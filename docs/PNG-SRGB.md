# PNG declared sRGB and canonical companion chunks

The shared managed PNG reader now accepts an explicit sRGB chunk with optional
canonical gAMA/cHRM companions. Previously any gAMA/cHRM chunk rejected the image,
including a standard declared-sRGB image. The change flows through existing
image-page import, document resources, Canvas/flow, image annotations and native,
PDF and SVG conversion. It adds no runtime codec or platform dependency.

An sRGB declaration contains one intent byte0..3 and appears once, before PLTE
and IDAT. The accepted optional gamma is45455; chromaticities are
31270/32900,64000/33000,30000/60000,15000/6000. The companions can precede or follow
sRGB, but each appears once before PLTE/IDAT. Length/order/duplicate/intent errors
refuse. Noncanonical companions, companions without explicit sRGB, ICC, HDR and
APNG still refuse. Canonical gamma alone is not silently interpreted as the exact
sRGB transfer function. This admission is established before copying IDAT.

These are the sRGB declaration and backward-compatible values in the
[W3C PNG recommendation,11.3.2.5](https://www.w3.org/TR/png-3/#11sRGB), with chunk
order in table7. The samples already declare sRGB, so no additional gamma
transformation is applied. Existing straight RGBA8, full-word16-bit color-key
comparison and high-byte16-bit display reduction remain unchanged. Input and
pixel/raw-scanline budgets are not enlarged.

This is **not full color management**: no ICC conversion, display/printer gamut
mapping or intent-dependent output-device processing is added. Existing PDF
DeviceRGB and SVG/native output policies remain. Default image import preserves
the complete encoded source bytes, including rendering intent. Explicit
`NormalizePng`/`--normalize-png` emits the existing RGBA8 PNG form without the
source metadata; it does not preserve an intent/profile for later device mapping.

## Evidence and scope

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3:
`ofdrw-reader/src/main/java/org/ofdrw/reader/ResourceManage.java`, `getImage`,
delegates ordinary image loading to ImageIO. This is a bounded managed adapter to
that dependency behavior, not complete ImageIO/Java/reader/module parity.
Existing Partial mappings are extended; no module or file is promoted.

- Six new test cases cover20sample layouts (low-bit,8/16-bit, ordinary/Adam7),
  all four intent values, companion permutations/omissions, malformed/duplicate/
  late declarations, unsupported profiles, pre-inflate refusal, exact import and
  normalization budgets, Canvas crop/flow and Chinese annotation/edit/merge flows.
- Before the implementation, all six new cases failed. In particular malformed
  empty sRGB had been silently ignored. The original0/6 report remains evidence;
  the new runtime explicitly rejects it. After the change,6/6targeted and
  1579/0full functional tests pass, plus23ordinary packaged checks.
- A fresh published apphost under an empty PATH executes90targeted CLI calls:
  72successes and18expected rejections, including existing-target preservation.
  Default import retains exact encoded bytes; explicit normalization retains the
  expected sample values.
- Independent Python checks prove all noncolor chunks are identical in each
  authored tagged/bare pair. Pillow12.3.0 and Debian OpenJDK21.0.12.1 each yield
  identical pixels within all20pairs. These are metadata-effect comparisons
  inside each reference decoder, **not** Java/Pillow-versus-managed raw-pixel
  parity. Prior grayscale/16-bit reference differences are not relabeled.
- Actual two-page source, three-page rotate/duplicate and five-page merge have
  30whole-page Native/RSVG/Cairo source/control pairs at tolerance0. Twenty PDF
  pages retain Chinese text;32actual image Do uses have independently exact
  RGB/SMask bytes. These are same-backend controls, not cross-backend equality.

The first external probe stopped before any CLI call because this environment
has no standalone javac launcher. The next probe uses the existing JDK compiler
module, as the repository's older Java probes do; no install, permission change
or denied-access workaround occurred. Both records remain.

Tests used env42, existing CLI Home and DOTNET_GENERATE_ASPNET_CERTIFICATE=false,
SDK10.0.403/Linux. Independent verification is Python/Pillow/Java/pypdf/librsvg,
not a separate model review. No full recovery duplicate or new binary-reproducible
build claim is made; source/sample Git byte readback and compact evidence remain.

Earlier SVG diagonal10strict failures, original16reference-range failures, JPEG
and other visual gates keep their recorded outcomes. Signatures are NOT_VERIFIED;
Windows/macOS, browser/GUI/HTML, PDF/UA and broad interoperability remain unverified.
Actions reading remains Forbidden/unknown and is not retried. See
[the small authored sample](../samples/documents/png-srgb/README.md) and
[verification summary](verification/increment-210-png-srgb.json).
