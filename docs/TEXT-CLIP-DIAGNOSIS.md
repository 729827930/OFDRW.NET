# Text-clip strict backend differences: bounded investigation

The original two-page input and all four increment174 strict-zero failures remain
unchanged. This investigation does not establish a Native/PDF product fix or a
complete backend-only attribution. No tolerance, default sampling, original
expected pixels or original input was changed.

`scripts/diagnose_text_clip_backends.py` reads the original owned OFD and makes
five role variants by setting only the other leaf objects' Alpha to0. It binds
all27 CLI runtime files, including license files, before and after execution.
Eight variants (five roles and three image controls), two pages,40 actual CLI
calls,16 PDF Cairo and32 standalone librsvg renders completed. Every variant's
actual SVG and raw-OFD/FontTools SVG has zero differing channels.

For every page and backend, the script independently verifies disjoint channel
contributions and the exact identity
`original == white + sum(role - white)` before attributing differences. The
role counts below sum exactly to the original2070/2152 Native and721/734 Cairo
channel counts. All comparisons keep tolerance0; nonzero entries are failures.

| Role | Native page1 | Native page2 | PDF Cairo page1 | PDF Cairo page2 |
|---|---:|---:|---:|---:|
| Template path |441/max18|441/max18|35/max1|35/max1|
| Direct path |429/max11|475/max12|15/max1|28/max1|
| Image |537/max63|537/max63|476/max63|476/max63|
| Clipped visible text |198/max23|198/max23|153/max46|153/max46|
| Caption without text clip |465/max26|501/max42|42/max9|42/max9|

Thus the maximum63 belongs to an image role, and text without a text clip also
differs. Calling all four failures a text-clip error is unsupported. The image
controls separately retain original alpha with constant RGB, original RGB with
constant opaque alpha, and constant RGB/alpha. ConstantRGBA reduces the image
role to335/max8 Native and240/max2 Cairo; it does not eliminate the difference.
The original source declares no PDF Interpolate flag or SVG image-rendering
policy. These facts do not by themselves prove the exact backend filters or
exclude every implementation defect.

A separate causal control keeps the visible PDF Type3 programs, colors,
transforms and ordering, and replaces only top-level clip soft-mask uses with
geometric clips built independently from the raw OFD and FontTools glyphs.
`tests/reference/text_clip_pdf_geometry_control.py` writes a separate PDF; it
never rewrites product code, the original PDF or the independent SVG reference.
The clipped-text Cairo comparison worsens from153/max46 to205/max53 on both
pages. This supplies no basis to replace the default PDF clipping mechanism.

Evidence: `artifacts/text-clip-diagnosis-175/report.json` and
`geometric-causal-control.json`; original failures remain under
`artifacts/svg-text-clip-174-probe/`. The runtime used for this diagnosis was
bound before the subsequent new SVG feature was compiled. Exact attribution
beyond these controlled observations remains incomplete. No browser, Java
renderer, full-library visual acceptance, cross-platform test, cryptographic
signature verification or remote delivery was performed by this investigation.
