# Increment69: individual diagnosis of the original20 GIF discrepancies

This round does not expand the image subset or modify any src/ product algorithm.
It explains the exact original20 small interlaced GIF discrepancies using retained
original bytes, unchanged expected pixels, independent decoders and controlled
public Java ImageIO observations. Original Java failures remain false.

The owned original20 GIFs are now small tracked regression assets under
tests/Ofdrw.Tests/Fixtures/Gif/InterlaceCases. Their SHA256, original expected RGBA
and original failed Java RGBA are preserved in manifest.json. No GIF is re-encoded
or substituted to make an original failure pass. [The per-case table](GIF-INTERLACE-CASES.csv)
lists all20 original hashes, differences and causes. All25 original increment68
controls, including five successful noninterlaced/dictionary controls, were also
independently rechecked against the retained archive.

## Evidence and attribution

The [GIF89a specification](https://www.w3.org/Graphics/GIF/spec-gif89a.txt), sections12,
22and AppendixE/F, supplies block, code-stream and four-pass row semantics. A
deliberately limited independent parser validates these owned full-canvas streams:
each pixel is preceded by a clear code, so every code is3bits and every literal,
terminator, palette index and raster position can be checked without reproducing
the product dictionary decoder. It reconstructs exact original expected pixels.
Pillow, FFmpeg7.1.5 and ImageMagick7.1.1-43 independently decode all originals to
the same alpha and opaque RGB at zero tolerance. Invisible RGB is not a visual
comparison requirement, as in the original test.

For each original file the diagnostic creates four separately named controls:
original; first sub-block4bytes with all remaining sub-blocks1byte; interlace flag
cleared with original1byte blocks; flag cleared plus first4bytes. Every control
retains the identical compressed payload, LZW codes, palette, dimensions, origin
and transparency. Only the explicitly named block framing/flag changes. The
flag-cleared controls use their independently derived raster row order and are
never used as replacement expected images for the originals.

Actual .NET, Pillow, FFmpeg and ImageMagick agree on all80controls. The tested
Java runtime is Debian21.0.12.1, reader com.sun.imageio.plugins.gif.GIFImageReader,
actual class SHA2565d370110116b9de816d23f3661cbeac9548b9303570b55dcef4d13409c50d308.
The public-API trace reports palette indices, actual RGBA, warnings, pass events
and written rows, without reflection, access-opening flags, JDK patches or copied
OpenJDK implementation. Trace outputs on the original25 files are byte-identical
to the original ImageIOProbe results.

All20originals expose a short-first-block lookahead defect in this reader. Changing
only initial framing to4bytes makes the12height1/7/9cases correct; clearing only
the interlace flag while retaining the short first block leaves all20incorrect.
The installed reader bytecode has four unconditional initial byte loads and sets
the next-byte cursor to4without checking the actual first block length. Its
method/class fingerprints and exact read-only reproduction command are retained.
Public [OpenJDK source](https://github.com/openjdk/jdk21u/blob/master/src/java.desktop/share/classes/com/sun/imageio/plugins/gif/GIFImageReader.java)
shows the corresponding path; a moving public branch is not claimed to be the
exact source revision of the installed Debian binary.

Eight originals, heights2and3across local/global palettes and transparency, also
expose an empty-interlace-pass defect. After isolating the short-block problem,
Java writes only row0at height2 and rows0,2at height3, as observed by public update
callbacks; required rows are skipped or receive the wrong stream row. With the
same payload and only the interlace flag cleared, all20first4controls decode
correctly. The installed bytecode/source advances just one pass instead of
skipping consecutive offsets outside the image before consuming another row.
The12other cases have no such empty intermediate pass. These are two overlapping
causes, not28different failing originals.

No product defect or invalid original sample was found in these20cases. No product
fix, JDK workaround, input rewriting, threshold relaxation or change to original
expected images was applied. The precise conclusion concerns this installed
reader and these cases, not every Java version or arbitrary GIF. Original20Java
failures and historical false receipts remain preserved; diagnosis passing is
distinct from Java interoperability passing.

## Reproduction and retained acceptance

From the repository, publish the real CLI using the approved SDK environment,
then run the diagnostic into an exclusive new directory:

```sh
python3 -B scripts/diagnose_gif_interlace.py --published /absolute/published --dotnet-root /absolute/dotnet --work-dir /absolute/new-gif-diagnosis
```

Validation requires Python/Pillow, FFmpeg, ImageMagick and the tested Java compiler
module/runtime; none is added to the pure.NET product runtime. The script refuses
python -O. It retains original/control bytes, raw tool outputs, hashes, public
callback events and a per-case JSON report, with all subprocesses closed before
success. Source/fixture licenses remain MIT and existing GIF notices apply; no
GPL JDK decoder source is shipped as product code.

One meaningful regression group adds all20original inputs/hash/pixel checks to the
unchanged684tests:685tests total. The existing88-call Chinese GIF image flow,
9-command sample and all historical regressions remain required. Full fresh
recovery, independent review and27raw publication files matching two clean
same-commit/SDK10.0.403/Linux builds are separate final-delivery gates.

Old stage50exits1for3Splash misses; original62remains83passing controls plus4now
superseded Unsupported assertions false. Other old visual failures/thresholds
remain unchanged. Windows/macOS/GUI/PDF-UA, complete image/font/layout/action and
signature parity are not claimed.14modules remain0Complete/7Partial/7Pending;
570main Java source-file mappings remain0Complete/137Partial/433Pending. Neither
test counts nor mappings are a completion percentage.
