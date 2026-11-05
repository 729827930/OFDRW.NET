# Canvas quadratic/cubic clip samples

`source.ofd` uses Canvas mixed path/image/Chinese text in a shared template. The filled
clip captures both Q and B control points under a shear/translation, followed by a
different paint CTM. `literal-control.ofd` is built without Canvas capture, using the
independent literal transformed path documented in `validation.json`. The original
Q/B commands remain in the OFD, rather than a producer-flattened approximation.

`merged.ofd`/PDF contains the edited source pages1/2/3, then original pages1/2. Edited
pages1 and3 are90-degree rotations. `edit.json` is the exact edit plan. The seven
source/merged occurrences have complete extracted Chinese Unicode, dimensions and
ordering checked against their corresponding pre-merge literal-control pages.

All21 pixel pairs in `validation.json` are zero at the original zero tolerance:
seven each in Native, Cairo and RSVG. Images ending `actual.png`/`control.png` are
Native; `*-cairo.png` and `*-svg.png` are independent renderers of the respective
same-backend controls. This is not cross-backend equality or full renderer/API parity.
The unchanged legacy visual failures remain recorded. No browser was invoked.

Source images and code are repository-authored. Embedded font subsets use the existing
LayoutFont fixture, with [copyright](Licenses/COPYRIGHT.txt) and [OFL](Licenses/OFL.txt)
retained. No third-party renderer implementation is distributed. Usage, limits and
upstream evidence: [Canvas curve clipping](../../../docs/CANVAS-CURVE-CLIPS.md).
