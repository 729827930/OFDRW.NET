# Internal CLICK links on real mixed Chinese/English pages

Self-generated MIT data over the prior licensed MIT/OFL navigation sample; no personal information/new font/dependency. `source.ofd` has six pages/four object links. `edited.ofd`/`edited.pdf` have seven pages/six links after reorder, duplication and quarter turns, plus two named bookmarks/outlines, mixed Path/PNG/text annotations and five attachments. The preview is actual edited page2. Binary and plan hashes are in manifest.json; font rights remain in FONT-LICENSE.txt.

From the repository root with .NET10, choose new output files:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli edit-links samples/documents/links/link-plan.json artifacts/links-source.ofd samples/documents/navigation/source.ofd
artifacts/cli/Ofdrw.Cli inspect-links artifacts/links-source.ofd
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/links/page-plan.json artifacts/links-edited.ofd artifacts/links-source.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/links-edited.ofd artifacts/links.pdf --flatten-annotations --embed-attachments
artifacts/cli/Ofdrw.Cli edit-links samples/documents/links/remove-plan.json artifacts/links-removed.ofd artifacts/links-source.ofd
```

Plan Page/DestinationPage are one-based; Object is the actual original host Text/Path/Image ID, obtainable with inspect-objects, never its ordinal or a font/template ID. One Set requires either DestinationPage (Fit or explicit XYZ Left/Top world millimetres, optional Zoom) or an exact case-sensitive declared Bookmark. Remove:true requires no target fields and refuses if no link exists. Unknown/duplicate properties, automatic events and external action fields fail. Set/update/remove preserve OFD.xml, Document.xml identity/dates, resources, annotation/attachment data and all unchanged part bytes. Rewriting page-part aliases or attachment payload aliases is refused. Page-edit/merge operations continue their documented new-identity policy.

Source links: page1 text98→End bookmark(page6), image99→page2 XYZ(50,40,retain zoom); page2 path111→page1 XYZ(40,60,1.25); page3 image127→page2 Fit. Edited PDF has links on pages2,3,4,5; duplicated source links both use the first surviving destination page. Page2 is source1 rotated90°, and page4 is source2 rotated270°. The direct point from source2 to source1 becomes (70,50)mm on edited page2; source1's image target becomes (40,50)mm on edited page4. PDF /Rect subtracts the source PhysicalBox origin, converts mm→pt and flipsY; target XYZ does the corresponding target-page conversion. Existing Body CTM affects internal ink, not the default external Boundary hit rectangle. Source-order PDF Link annotations have zero border and internal /Dest, never URI/Launch/JavaScript or automatic execution.

Only omitted Region/default Bounding Rectangle on direct host objects is supported. Upstream Page.Actions is a page-open event, not a page CLICK hotspot API. Explicit complex Region, page PO/DO, multiple/external actions, template links, hidden/clipped link objects, partial hitbox clipping, arbitrary-angle/shear object transforms and linked overlays are Unsupported. Rectilinear transforms/quarter turns are supported. Delete/not-select a surviving link's target fails before output; remove that link first. Deleting the source link object/page naturally removes its link. Crop and remove are not redaction. ClearNavigation in page editing resolves retained named links to direct targets; dedicated navigation replacement/clear refuses to strand unresolved names.

Limits:256links/page,4096physical retained definitions and4096resolved reader instances,4096merged/PDF instances,128MiB cumulative page-model input (including failed reads),1024link-editor operations/128MiB work/64MiB output. Canonical document+page aliases share validation/failure results. All actions are parsed only: product code has no action executor/network opener.

Independent readers validate PDF page references/rectangles/destination coordinates, Unicode and extracted attachment bytes. Same-backend native/Cairo/Splash body pixels before/after link metadata are exact. GUI click/overlap-priority/viewer interaction, Windows/macOS, PDFUA and full format/API parity are unverified. Old visual failures remain false; see docs/INCREMENT-27.md. Opening a private GitHub URL requires repository access.
