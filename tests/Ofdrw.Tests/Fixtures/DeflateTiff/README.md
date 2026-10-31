# Owned Deflate TIFF controls

All pixels, TIFF containers and manual bitstream controls are self-generated under MIT by `tests/reference/make_deflate_tiff_fixtures.py`. No third-party image or codec source was copied. Positive zlib controls are independently checked with Python zlib and TIFF sample bytes with Pillow/libTIFF before publication. The generator versions are recorded in `cases.json`.

48 positive and24 negative inputs cover byte order, Compression8/32946, row/plane prediction, strip resets, stored/fixed/dynamic blocks, incomplete/oversubscribed structures, long codes, distance/history/output limits, checksum/framing errors and a late-strip error. The tiny main RGB image is used in the actual CJK document sample. Expected grayscale uses the existing independent80-digit transfer reference, not product output.

Regenerate into an exclusive new directory and compare existing hashes; do not overwrite frozen observations to fit a decoder. The unsupported declared256-window/distance257 control is a deliberate header/history-boundary rejection even if another decoder ignores the header window.
