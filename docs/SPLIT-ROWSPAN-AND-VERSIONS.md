# Split-Mode Body RowSpan & MinimumHeight + OFD DocBody Versions

Increment 308 closes remaining P0 items `C3` (split-mode body `RowSpan > 1` & nonzero `MinimumHeight`) and `C8` (`OFD.xml/DocBody/Versions` bounded metadata read/preserve).

## Implemented Scope

- **Layout Split-Mode Body `RowSpan` & `MinimumHeight` (`src/Ofdrw.Layout/`)**:
  - `FlowDocument.AddTableCore` retains strict header-only `RowSpan == 1` refusal in `SplitOversizedText`/`SplitOversizedContent` and keeps `Image`/`Content` refusals in `SplitOversizedText`, while lifting the blanket refusal for body `RowSpan > 1` and cell `MinimumHeight > 0`.
  - `SplitTextTables.DrawSplitTextTable` evaluates cell `MinimumHeight` floors (expanding whole rows and padding final split fragments when needed) and detects connected body `RowSpan > 1` row groups, migrating each connected spanning group cleanly onto the target page (`整组迁移`) via shared `FlowTableSpans.PaintSpanningGroup`. `TableRowFlow.Whole` output remains byte-for-byte unchanged.
- **OFD `DocBody/Versions` Bounded Read & Preserve (`src/Ofdrw.Core/DocumentModels.cs`)**:
  - Added `OfdDocumentVersion(Id, Index, BaseLocation, Current)` and optional `IReadOnlyList<OfdDocumentVersion>? Versions = null` on `DocumentBody`.
  - `OfdRoot.Parse` enforces element/attribute whitelists, unique non-empty `ID`, non-negative unique `Index`, traversal-safe `BaseLoc`, valid optional `Current`, and max `256` versions per document.
  - `OfdRoot.ToXml()` preserves `<ofd:Versions>` (omitted when null so untouched documents stay byte-identical), including across `OfdDocumentSigning.Sign` rewrites.
