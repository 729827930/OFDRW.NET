# Overlay while keeping document navigation

Self-generated Chinese form (`host.ofd`) has two pages with nonzero physical origin (10,20)mm, five bookmarks (XYZ/Fit/FitH/FitV/FitR) and a closed outline tree. `donor.ofd` supplies navigation-free slanted text. `overlay.ofd` adds that drawing at dx10/dy20 while preserving all host navigation. `transformed.ofd` additionally rotates, duplicates and reorders pages; it has three pages, with targets bound to the first surviving host occurrence. `merged.ofd` combines the overlay document and the plain donor, also three pages.

`data.ofd`/`data.pdf` demonstrate explicit annotation-layer consent, a retained text attachment and an untouched-page link targeting the rotated host page. PDF export uses both annotation flattening and attachment-embedding consent. The independent probe checks actual attachment bytes and PDF link/destination coordinates. It does not test a GUI click or enforce DRM.

Run from the repository root with fresh output names:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet run --project samples/Ofdrw.Cli -c Release -- edit-ofd samples/documents/overlay-host-navigation/overlay-plan.json /tmp/nav-overlay.ofd samples/documents/overlay-host-navigation/host.ofd samples/documents/overlay-host-navigation/donor.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf /tmp/nav-overlay.ofd /tmp/nav-overlay.pdf
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf samples/documents/overlay-host-navigation/data.ofd /tmp/nav-data.pdf --flatten-annotations --embed-attachments
```

Product/source is MIT. Embedded explicit CJK fonts retain [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt); no system-font scan or font download is used. `native.png` is a Native preview. Retained-navigation and explicitly cleared-navigation controls match within Native and Cairo at tolerance0; this is not full cross-backend equivalence.

Only the navigation-free donor combination is added. A donor with document navigation, mixed-page object links, deleted/cropped targets and unsupported source semantics still refuse. Existing annotation-editor limitations and export consent remain. Prior visual failures, frozen historical observations, `NOT_VERIFIED`, platform/GUI/PDF-UA and broad interoperability gaps remain. No push or deployment is part of this sample. [Detailed boundary](../../../docs/OVERLAY-HOST-NAVIGATION.md).
