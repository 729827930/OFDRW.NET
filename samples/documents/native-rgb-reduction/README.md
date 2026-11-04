# Native RGB reduction correction

This small regression sample reuses the unchanged [two-page fractional-rotation OFD](../canvas-rotation/canvas-rotation.ofd). It does not add another package or recovery tree. Its embedded CJK font retains the existing [OFL](../canvas-rotation/OFL.txt) and [copyright](../canvas-rotation/COPYRIGHT.txt); product/source is MIT.

`native-original.png` is the corrected original-page render. `native-quarter-turn.png` is the actual edited-page render; `current-transpose-reference.png` is the original-page image transposed using the original test rule. Those last two images are identical at tolerance 0. The original183 discrepancy of two channels, max1, is fixed through compensated final RGB reduction, without moving samples or changing opacity/quantization.

The historical183 images and failure records remain untouched. Each current original/quarter-turn image differs from its historical image in three channels by at most1. Comparison to the frozen old reference therefore remains false; no old expected PNG was updated. Independent integer opacity controls and the captured64-sample numerical proof justify the correction. Exact retained-sample rational rounding and double-then-byte rounding are distinct; [details](../../../docs/NATIVE-RGB-REDUCTION.md).

Reproduce with fresh outputs using the configured SDK:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet run --project samples/Ofdrw.Cli -c Release -- render samples/documents/canvas-rotation/canvas-rotation.ofd 1 200 160 /tmp/reduction-original.png
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/canvas-rotation/edit.json /tmp/reduction-edited.ofd samples/documents/canvas-rotation/canvas-rotation.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- render /tmp/reduction-edited.ofd 3 160 200 /tmp/reduction-quarter-turn.png
```

The unchanged `scripts/acceptance_canvas_rotation.py` now completes all24 CLI checks and eight zero-tolerance pixel pairs with exit0. This closes the specific dynamic rotation comparison; it does not close old Cairo/Splash/GIF/TIFF/Java or other visual failures, full shaping, platform/GUI/PDF-UA acceptance or signature authentication. No full cross-backend or arbitrary-summation invariance is claimed.
