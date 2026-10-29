# Bounded vector tiling samples

Self-generated two-page Chinese OFD with real vector PDF, PNG image, templates/nested vector groups and Pattern ink. `edited` has three pages (duplicate, quarter-turn, contained crop); `merged` has four pages with independently rebound resource/cell IDs. The second source page has a nonzero PhysicalBox origin, transparent gaps over a colored background and a clipped hatch. This is a bounded drawing subset, not complete OFD parity.

From the repository root with .NET10 SDK:

```sh
mkdir -p artifacts/pattern-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- create-pattern-sample artifacts/pattern-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- inspect-paints artifacts/pattern-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/pattern-example/source.ofd artifacts/pattern-example/source.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/patterns/edit.json artifacts/pattern-example/edited.ofd artifacts/pattern-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/pattern-example/edited.ofd artifacts/pattern-example/edited.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/pattern-example/merged.ofd artifacts/pattern-example/source.ofd artifacts/pattern-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/pattern-example/merged.ofd artifacts/pattern-example/merged.pdf --flatten-annotations --embed-attachments
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/pattern-example/source.ofd 1 200 160 artifacts/pattern-example/source-1-native.png
```

Existing output targets are protected; use a new directory when replaying. The optional font path must identify a font you may embed. This repository's fixture has audited SIL OFL provenance; omitting the argument produces vector/image content without text, rather than using an unlicensed system font.

Supports Object/Normal/identity Pattern CTM and one opaque directRGB8 simple polygon cell. Inner IDs are owned per placement; negative floor phase and transparent gaps are real, not white tiles. Page/reflecting/general CellContent/groupAlpha and unsupported actions explicitly refuse. Existing resource/work budgets remain, including conservative aggregate PDF-cell work.

Actual Debian13linux-x64 verification:514 standalone cases/23 clean-publish checks pass;50 new CLI calls reach expected exit; independent pypdf confirms actual Type1 vector patterns, Unicode order, images, page edits/merge and mixed attachments/navigation. Twelve integer ink/gap checks pass across native/Cairo/Splash. Whole-buffer strict visual gates remain false: native shear max8 and rotated native max8, PDF-vs-explicit finite-cell Cairo max59/50 and Splash72/110, with original native0/PDF1 tolerances. Duplicate/crop and second native page exact; source/edited samples include these known edge differences. All previous failures are retained. Windows/macOS/actualOFD GUI/PDFUA are unverified. See docs/INCREMENT-42.md and independent receipts; do not infer full visual acceptance from generated files.

![Source native page](source-1-native.png)
