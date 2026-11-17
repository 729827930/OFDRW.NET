# Keyword Bounding-Box Extraction (`KeywordsExtractor`)

Increment 309 adds upstream-mirrored keyword bounding-box location extraction across one or more pages (`KeywordsExtractor.GetKeyWordPositionList`, `OfdReader.ExtractKeywordPositions`, and CLI `find-keyword-positions`).

## Implemented Scope

- **API (`src/Ofdrw.Reader/KeywordPositions.cs`)**:
  - `KeywordPosition(PageNumber, DocumentIndex, Keyword, Box, SourcePath, SourceInstance, ObjectId, CodeIndex, Utf16Start, Utf16Length)`
  - `KeywordsExtractor.GetKeyWordPositionList(reader, keyword|keywords, pageNumbers?, documentIndex?, includeTemplatesAndComposites?, limits?)`
  - Computes axis-aligned world-space `Box` rectangles in millimeter units from `TextObject/@Boundary`, `CTM`, `Size`, `HScale`, `CharDirection`, `TextCode` deltas (`DeltaX`/`DeltaY` including `g` repeats), and embedded SFNT `SfntFont` glyph advances when available.
  - Bounded by `KeywordPositionLimits` (`MaxPages=32`, `MaxKeywords=16`, `MaxTotalKeywordUtf16=1024`, `MaxMatches=1024`, `MaxWork=1_000_000`, `MaxOutputReservationBytes=2MiB`).
- **CLI (`samples/Ofdrw.Cli/KeywordPositionCommands.cs`)**:
  - `find-keyword-positions <input.ofd> <keyword> [--keyword=<k>]... [--pages=1,2,...] [--document=N] [--include-templates]`
