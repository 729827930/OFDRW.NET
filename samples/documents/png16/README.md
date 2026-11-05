# Gray16/RGB16 PNG in real OFD workflows

`png16-T-I-K.png`: T=0gray/2RGB, I=0plain/1Adam7, K=0opaque/1full16-bit
color key. The paired `-rgba8.png` files contain the declared high-byte display codes.
The source words and filters are project-authored, with equal high bytes but different
low bytes next to a transparent key. No external photo or user document is included.

`source.ofd/pdf` uses a Chinese template, clipped body image with object Alpha179 and
an image annotation Alpha203. `rgba8-control.ofd` is the explicit8-bit control.
`edited.ofd/pdf` rotates page1 and duplicates it; `merged.ofd/pdf` contains5pages.
Embedded CJK font notices are in `Licenses/OFL.txt` and `Licenses/COPYRIGHT.txt`.
`original64-gray16.png` is the unchanged old valid black input whose Unsupported
assertion was superseded by an exact[0,0,0,255] assertion; original failed logs remain.

FFmpeg RGBA64BE words and4 gray Pillow raw16 rasters validate the source values;
8 declared high-byte reference cases and9 same-backend Native/Cairo/RSVG pairs agree.
`strict-differences.json` retains **six Pillow12.3.0 convertRGBA zero failures**:
gray174/186 channels (max241/255), keyedRGB12 channels/max255. The actual surface
and raw-word upper-byte reference images are saved. The specialized probe exits1.
This is not a claim of complete PNG, Pillow display, color management or visual parity.
[Support policy and limits](../../../docs/PNG16.md). Continuous16-bit Alpha remains
unsupported; RGB lower8bits are not retained in RGBA8/PDF/SVG display output.
