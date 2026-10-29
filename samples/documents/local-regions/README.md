# Nonzero owner-local Region sample (increment30)

These small generated files contain owned Latin/Chinese text, Path drawings, repeated template instances, three bounded annotation appearances, navigation and two owned attachment payloads (one empty). They contain no personal/business data. Code/plans/data: project MIT. Embedded subset font: OFL1.1; complete notice in FONT-LICENSE.txt. No new font download.

`source.ofd` has3pages and7explicit rectangular internal CLICK links. This bounded adaptation applies the general object-local path rule from GB/T33190 §8.1.4: `Region:[x,y,width,height]` is **owner-local**, `inspect-links` Boundary/HitTest are **page-world**. Owner(20,25,40,20)+localRegion(3,4,10,5) means worldHit(23,29,10,5), independent of template Area origin(100,200). Every graphic CTM must remain identity. The action-specific CTM frame and real OFD viewer click behavior remain unverified; this is not full Region parity.

`edited.ofd` has4pages/12links. The page2 host owner moves(-10,+7) from(70,55,40,20) to(60,62,40,20), while raw Region remains(2,3,10,6), so worldHit becomes(62,65,10,6). Reorder/duplicate keep exact regions, and the separate target page rotates90°: XYZ(50,70) becomes(55,55). Source Region-bearing rotation/scale/shear and linked overlays remain Unsupported. Translation/crop requiring new drawing Clips or partial hit clipping refuse rather than enlarge/drop the activation area. Crop/delete/flatten/remove are not redaction.

With a built .NET10 published CLI, from a fresh output directory (`$PROJECT` is the absolute checkout path; set `$CLI` to its published Ofdrw.Cli), these exact commands reproduce the tracked bytes:

```sh
"$CLI" edit-links "$PROJECT/samples/documents/local-regions/link-plan.json" source.ofd "$PROJECT/samples/documents/local-regions/base.ofd"
"$CLI" inspect-links source.ofd
"$CLI" convert-pdf source.ofd source.pdf --flatten-annotations --embed-attachments
"$CLI" edit-ofd "$PROJECT/samples/documents/local-regions/page-plan.json" edited.ofd source.ofd
"$CLI" convert-pdf edited.ofd edited.pdf --flatten-annotations --embed-attachments
"$CLI" render source.ofd 1 240 200 preview.png
"$CLI" edit-links "$PROJECT/samples/documents/local-regions/remove-plan.json" removed.ofd source.ofd
```

Existing-file protection is enabled; use empty destinations. `update-plan` changes only the target and retains local Region. `default-plan` explicitly removes Region and uses the entire owner Boundary. `crop-plan` keeps every hit wholly inside a nonzero-origin viewport; PDF Rects shift only by the PDF page-origin mapping. No external action/URI is executed.

Independent pypdf reads check page refs/destination/Rect plus actual extracted Unicode positions; PDFBox and isolated original Java checks are separate evidence. Native/Cairo/Splash metadata-control pixels agree within each renderer. Existing cross-renderer Splash/TTF/Cairo and originalJavaAWT differences remain failed; no Windows/macOS/OFD GUI/PDFUA/fullschema acceptance claim. See [increment30](../../../docs/INCREMENT-30.md) and the project validation report. `manifest.json` hashes every deliverable except itself.
