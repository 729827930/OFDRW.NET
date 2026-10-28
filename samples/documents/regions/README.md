# Explicit Region: one exact rectangular internal link

Owned MIT sample data with the already-audited embedded OFL CJK font. `base.ofd` has five pages: four template-using pages (page4 repeats its template), and a separate target page5. The zero-origin drawing/text objects have identity CTM and retain their real world positions. Source contains rectangle/PNG/text annotations, two named targets/outlines, Chinese/empty/ownedPDF attachment payloads. No personal information/new font/package.

`source.ofd`/`source.pdf` have16links,11with explicit Region. Template Path hitbox(32,32,10,5) is smaller than its full120×100drawing Boundary; Text hitbox(31,46,22,10) contains the real Chinese baseline(31,53). Template image keeps its default Boundary. Host page2 Path hitbox(70,37,5,4) is separate. `edited.ofd`/`edited.pdf` have six pages/19links/13Regions after reorder, duplication, target-only quarter turn and contained crop. The source Region hitboxes do not move; XYZ target(40,60) becomes(40,40) on rotated target page6. Preview is actual source page1 native output. Hashes and font license accompany these small files.

From repository root with .NET10, choose new output files:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli edit-links samples/documents/regions/link-plan.json artifacts/region-source.ofd samples/documents/regions/base.ofd
artifacts/cli/Ofdrw.Cli inspect-links artifacts/region-source.ofd
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/regions/page-plan.json artifacts/region-edited.ofd artifacts/region-source.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/region-edited.ofd artifacts/region-edited.pdf --flatten-annotations --embed-attachments
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/regions/object-plan.json artifacts/region-object-edited.ofd artifacts/region-source.ofd
artifacts/cli/Ofdrw.Cli edit-links samples/documents/regions/update-plan.json artifacts/region-updated.ofd artifacts/region-source.ofd
artifacts/cli/Ofdrw.Cli edit-links samples/documents/regions/remove-plan.json artifacts/region-removed.ofd artifacts/region-source.ofd
```

Link plans use actual Object IDs and exactly one Template or one-based Page. Region:[x,y,width,height] explicitly sets a rectangle; omitted/null Region on a target update retains the original area. `DefaultBoundary:true` explicitly replaces an existing Region with the entire default Boundary (see default-plan.json); it is mutually exclusive with Region and refuses if the enlarged result crosses any host viewport. Remove:true removes the whole link and forbids target/Region fields. No automatic URI/file/program action is executed.

Managed API: OfdLinkRegion, OfdLinkEditor.SetRegion/SetTemplateRegion, SetDefaultBoundary/SetTemplateDefaultBoundary, existing target-only Set/SetTemplate, Remove/RemoveTemplate; Reader.GetPageLinks returns actual hit Boundary, HasExplicitRegion, source/template instance identity and an inclusive world-point HitTest. Shared-template edits affect all active references and validate all host viewports first. Leaf edits retain original OFD.xml/Document.xml identity/dates and all unrelated part bytes. Merge and page edits follow the documented fresh-identity policy.

This is a conservative coordinate floor: one Area, Start+three Line edges+Close (optional redundant final return Line), exact axis-aligned corners, owner Boundary origin(0,0), identity graphic CTM, no nonempty/duplicate/foreign drawing Clips or unknown transformed containers. Region Area has no drawing-Clip CTM/DrawParam semantics. Nonzero owner origin, source translation/rotation/skew, curves, holes/multiple Areas and partial hitbox clipping explicitly refuse. Default-Boundary links retain their broader existing transformation subset. An independent target page without Region can rotate, while the source rectangle stays fixed. Whole-page identity composition is supported only when it needs no extra drawing Clips; reader/PDF/basic merge/crop may accept a wide owner with a contained hit, while an operation that requires those Clips refuses before output. Build refusal does not undo already successful logical plan changes; correcting/removing the unsupported source permits a later Build. Crop/remove/flatten are not redaction.

Output uses normative Region-before-Goto ordering. The pinned Java getAction() incorrectly treats the first Region child as an action and fails; that known reference defect is preserved. Separate original getRegion/Area/Line getters and explicit Goto reads validate raw wire, not viewer hit behavior. Existing Java-style Dest scalar-child syntax remains a separate full-schema limitation. GUI click/overlap priority, Windows/macOS, PDFUA/fullschema/fullupstream parity are unverified. Old visual failures remain false; no reference or tolerance was changed. See docs/INCREMENT-29.md.
