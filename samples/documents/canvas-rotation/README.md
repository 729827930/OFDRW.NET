# Fractional rotation in Chinese drawings

Self-generated two-page OFD with local rotations 37.5° and -30°. Each canvas includes a captured rectangular clip, translucent Chinese CFF text, a dashed line and an RGBA PNG. Page two reuses the drawing through nested vector resources and a template. This is drawing support, not the full upstream WatermarkDrawer. Product/source is MIT; the embedded CJK font is covered by [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt).

`native-1.png`/`native-2.png` are Native previews, `page-1.svg`/`page-2.svg` are vector exports. The independent matrix control uses separately computed high-precision trigonometry. The merged document has five searchable PDF pages. The published demo command also accepts an optional angle; omitting it preserves its existing 90° drawing:

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- create-vector-canvas /tmp/rotation.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf 37.5
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf /tmp/rotation.ofd /tmp/rotation.pdf
```

Use fresh output names. In the managed execution environment, SDK callers first source `/tmp/ofdrw-env42.sh`, retain its existing CLI Home and explicitly set `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`.

Strict limitation: `quarter-turn-actual.png` compared with `quarter-turn-reference.png` retains **2 differing channels, maximum difference 1, tolerance 0: FAIL**. These two images are the actual edited-page render and direct transpose reference; they have not been modified to agree. The independently calculated matrix control reproduces the difference, as does a separate clipped translucent Chinese-text-only document. Exact numerical root and safe renderer correction remain unresolved. Same-backend source/control Native, Cairo and SVG comparisons and the Native merge comparison pass at zero tolerance; this does not make the quarter-turn failure pass. The full probe retains exit 1.

Negative/out-of-range/nonfinite inputs, invalid tiny-radian input, original API compatibility, work/operation bounds, state snapshots, editing, merge and PDF Unicode have separate checks. Full shaping, Java bit parity, cross-platform/GUI/PDF-UA and full cross-backend visual acceptance remain unsupported or unverified. Legacy ExtractText excludes template/vector text; the renderable sequence and PDF are used for that content. [Detailed boundary](../../../docs/CANVAS-ROTATION.md).
