# Shared-template internal CLICK links

Owned MIT sample data, with the existing audited OFL CJK font inside OFD/PDF. No personal data, new font or package. `base.ofd` has four pages, one reusable template with Path/Text/PNG, mixed rectangle/image/text annotations, two named targets/outlines and three attachments (Chinese text, empty bytes and an owned PDF). `source.ofd`/`source.pdf` add 15 template instances and one host link. `edited.ofd`/`edited.pdf` have five pages and 19 links after reorder, duplicate, quarter turns and contained crop. `preview.png` is the actual source page1 native preview. Hashes are in manifest.json; FONT-LICENSE.txt accompanies the font.

From the repository root (.NET10), using new output paths:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli inspect-templates samples/documents/template-links/base.ofd
artifacts/cli/Ofdrw.Cli edit-links samples/documents/template-links/link-plan.json artifacts/template-source.ofd samples/documents/template-links/base.ofd
artifacts/cli/Ofdrw.Cli inspect-links artifacts/template-source.ofd
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/template-links/page-plan.json artifacts/template-edited.ofd artifacts/template-source.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/template-edited.ofd artifacts/template-edited.pdf --flatten-annotations --embed-attachments
artifacts/cli/Ofdrw.Cli edit-links samples/documents/template-links/remove-plan.json artifacts/template-removed.ofd artifacts/template-source.ofd
```

Each link operation chooses exactly one `Template` (physical definition ID) or one-based `Page`; `Object` is an actual physical Text/Path/Image object ID. `inspect-templates` supplies template IDs and object IDs. Updating/removing a template link affects every active reference to that physical definition. Each resolved instance exposes SourcePath, TemplateId and original zero-based TemplateInstance; repeated references are distinct even with identical object IDs. Host IDs/paths stay separate. Other original parts/identity/dates are byte-preserved by leaf link edits; page operations use their documented fresh-identity policy.

A template reference carries ID/ZOrder, no placement transform. Its graphic Boundary is already in the same world millimetres as the host. Template Area is a host fallback viewport, never an offset/scale. Reference ZOrder defaults to Body even when the definition says Foreground; Area selection uses definition order instead. Host Area overrides template/CommonData. The red marker at world35,35 and Chinese baseline31,53 demonstrate this distinction. Every repeated instance counts against 256links/host and4096 aggregate quotas.

This supports omitted Region/default-Boundary internal CLICK/Goto Fit/completeXYZ or existing exact bookmark names. Explicit Region, auto/external/multiple actions, arbitrary link skew, partial hitbox crop, hidden/clipped link objects, linked overlays, changed part aliases, selected nested templates and signatures refuse. Merging keeps shared definitions and rebinds document-scoped target pages; whole-page composition flattens each template instance to fresh host objects and maps source/target coordinates independently. Deleted target pages refuse. No action is executed or external resource opened. Crop/remove/flatten are not redaction.

Independent pypdf/Poppler checks verify page references/rectangles/XYZ/zoom/Unicode baselines and every embedded attachment byte. Native/Cairo/Splash body pixels before/after metadata match within each renderer. GUI click/overlap priority, Windows/macOS, PDFUA/full schema/full upstream parity remain unverified; old visual failures stay false. See docs/INCREMENT-28.md.
