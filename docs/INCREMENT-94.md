# Increment 94: bounded recovery workspace and SVG precision isolation

This increment changes recovery/test tooling, not the .NET rendering algorithms.
The full pure .NET migration remains incomplete. The inventory remains 14 Java
modules (0 Complete, 8 Partial, 6 Pending) and 570 main Java source mappings
(0 Complete, 175 Partial, 395 Pending). These counts are not a completion rate.

`capsule_recovery.py restore --share-immutable-audits` is an explicit, optional
working-space policy. Only duplicate original frozen files matching
`increment-N/upstream/history-audit/*.json` share an inode inside one fresh
restore. The 50 groups/474 paths retain all original lengths and SHA256 values.
The shared files are created read-only. Code, native snapshots, providers,
additional direct/native aliases and other samples keep separate inodes. The
default restore still creates separate files. Held no-follow directory
descriptors anchor writes; exact group link counts reject external aliases.
Consumers must copy an immutable report before changing it. The full corpus
must be checked again after consumers run.

The original corpus gives an actual 119,074,816-byte reduction in allocated file
blocks, measured by inode-aware `st_blocks`, not a deletion of historical data.
This creates room for one bounded run under the existing reserve and variation
allowances. It does not solve indefinite evidence growth or authorize deleting
unique evidence. Reflinks were tested on an owned fixture and are unsupported
on this filesystem (errno 95).

Run the focused safety tests with:

```sh
python3 -B -m unittest discover -s scripts -p test_immutable_audit_sharing.py -v
```

SVG precision reproduction uses the original checked-in OFD/SVG sample:

```sh
python3 -B tests/reference/svg_precision_probe.py \
  --project "$PWD" --output /tmp/ofdrw-svg-precision-new
```

The original zero-tolerance quarter-turn gate remains **false**: 146 pixels,
382 channels, maximum error 16. Isolation separates 106 text pixels/300 channels
(maximum 16) and 40 image pixels/82 channels (maximum 3). Direct FontTools+Cairo
glyph drawing from source OFD reproduces both RSVG frames exactly; direct Cairo
image drawing with GOOD/BILINEAR filtering also reproduces both image frames
exactly. Rotating those direct renderings reproduces the respective original
differences. NONE antialiasing and NEAREST filtering are diagnostic controls;
they do not replace the original output or reference. The internal scan-converter
and filter arithmetic is not established by this black-box experiment.

For the two existing annotation color gates, exact source-over arithmetic gives
RGB (162,100,87), while the original ARGB32 render remains (162,99,87). Direct
Cairo with no exporter or SVG parsing gives the same result. Its observed
transparent premultiplied source is RGBA (151,62,12,160); source-over with those
8-bit values accounts for (162,99,87). A separate RGB96F floating-surface control
rounds to (162,100,87). This isolates a surface precision effect for this scene,
not a proof of universal backend or product parity. Cairo documents native-endian
premultiplied ARGB32 and floating RGB formats in its
[image-surface API](https://www.cairographics.org/manual-1.17.2/cairo-Image-Surfaces.html).

The measurements apply to installed Cairo 1.18.4 and this Debian/Linux test
environment. The original inputs, expected values, false gates and zero
tolerances remain unchanged. No product coordinates, opacities or sampling
settings were adjusted. All older visual failures and superseded Unsupported
assertions keep their previous classification. Windows, macOS, GUI interaction,
PDF/UA, full shaping and cryptographic signature verification remain unverified
or unsupported as previously documented. `NOT_VERIFIED` is not signature validity.

The run's immutable evidence and final acceptance status are recorded under
`artifacts/local-increment-94` and its checkpoint. Do not equate diagnostic
completion with all visual acceptance passing. All SDK callers must use env42,
the existing CLI Home and `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`.
