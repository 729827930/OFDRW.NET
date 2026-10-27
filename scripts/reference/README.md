# Independent reference tools

These tools are **tests only**. The published .NET application has no Java, FontTools, Pillow, Poppler or test-font dependency.

The pinned Java reader can be reconstructed from a separate public checkout and the audited, SHA-256-pinned Maven artifacts:

```sh
python3 scripts/reference/prepare_java_reference.py \
  --upstream /path/to/public/ofdrw \
  --work-dir /tmp/new-ofdrw-java-reference
```

It requires a JDK with `jdk.compiler` and makes public artifact downloads without Maven/user credential settings. It checks exact upstream commit, preserves LICENSE, extracts only five source modules and compiles 267 upstream files plus the two small test harnesses. Java 21's source-8 warnings are retained in `build.log`; no complete upstream Java build/test success is implied.

Read `classpath.txt`, then run `java -Duser.home=/tmp/new-ofdrw-java-reference/home -Djava.awt.headless=true -cp <that-classpath> ReferenceRead /path/to/generated.ofd`. `ReferenceRead` checks direct text/page/resource access and decodes embedded PNG through the original reader/ImageIO; it does not render complete OFD pages. `DateProbe` exercises the pinned metadata date getter on a constructed date string without importing an unverified document asset.

Run packaged native acceptance with `python3 scripts/acceptance.py --work-dir /tmp/new-ofdrw-native-acceptance`. The directory must be new. It builds/tests/publishes locally, runs the apphost in a fresh working directory with an empty executable PATH, checks output with FontTools/Pillow and tests failure behavior. Current audited test tool versions are FontTools 4.61.1 (MIT with retained external notices) and Pillow 12.3.0 (MIT-CMU). No tool is automatically installed. On the selected container, set the SDK/XDG environment as documented in `docs/DOTNET.md` first.

`make_pdf_fixture.py <new.pdf>` constructs an original two-page PDF using core Helvetica references and authored RGB pixels. It is an independent **input/reference fixture**, not a .NET PDF conversion result. The recorded Poppler render used a controlled fontconfig file selecting the installed unmodified Liberation Sans font, whose SIL-OFL-1.1 notice was checked and retained. This fixture predates the implemented limited OFD→PDF exporter; PDF input/import remains Unsupported.

See `docs/verification/increment-03-*` for actual test/runtime/license evidence. Runtime Java/codec JARs, font binaries, generated PDFs/OFDs and rendered images are not committed. Test-tool license evidence does not clear the unverified upstream font assets for later use.

Increment10 isolated closed-dash seam reference: `java -Djava.awt.headless=true scripts/reference/StrokeRef.java /tmp/fresh-stroke-reference`. It writes two authored8x/BOX PPMs using `BasicStroke.createStrokedShape`/`Shape.contains`; the closed dashed square/bevel shape and analytically merged solid on-run must match. This harness is test-only original MIT code using the already-audited JDK, not a product Java wrapper. Main new CLI acceptance is `scripts/acceptance_strokes.py`; Cairo/Poppler/FreeType results include retained below-gate low-resolution backend diagnostics, see INCREMENT-10.md.
