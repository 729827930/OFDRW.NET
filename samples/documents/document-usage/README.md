# Document usage metadata sample

Self-generated Chinese/English OFD/PDF documents: source 4 pages (`EBook`), edited 5 pages (`EMagzine`), selected-metadata merge 9 pages (`EMagzine`). Documents contain synthetic text and licensed embedded CJK glyphs. Input is the adjacent `lzw-tiff/source.ofd`; its image was self-generated. Font provenance and SIL OFL 1.1 are in `tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json` and `OFL.txt`. Repository code and generated document structure use MIT; those font terms remain applicable to embedded font material.

From a Release CLI publish directory:

```sh
python3 scripts/replay_document_usage_sample.py --published /absolute/publish --dotnet-root /absolute/dotnet --work-dir /fresh/output
```

`replay.json` records nine commands and exact SHA256 outputs. The script runs the published executable with an empty PATH, independently opens the PDFs with pypdf and checks ordered page counts and per-document metadata XML. It does not require Java in the product runtime.

`EMagzine` intentionally retains the pinned Java enum spelling. Known CLI classifications are canonicalized; null clears the optional declaration. The core raw XML property retains unknown strings and exposes the upstream `Normal` fallback separately. `WithDocUsage(null)` follows the typed Java setter and writes explicit `Normal`; assigning raw null preserves absence. Classification is descriptive metadata, not DRM or permissions. Metadata merge requires an explicit selection policy. `Cover`, complete mutable Java metadata APIs and all-module compatibility remain unsupported. Signed input edits are refused; `NOT_VERIFIED` is not cryptographic verification.

Only the recorded Linux/SDK environment was exercised. Existing library visual failures remain failures at original tolerances; these same-renderer metadata-only controls do not establish full visual compatibility or Windows/macOS/GUI acceptance.
