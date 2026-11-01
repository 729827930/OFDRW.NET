# Physical page declaration diagnostics (increment104)

Self-generated four-page Chinese table/layout sample, grouped three PageBlocks
inside a physical Layer. Existing embedded font and font usage/license provenance
are inherited unchanged from ../archive-preflight/source.ofd; no new font or
third-party library is introduced. See repository NOTICE and that sample README.
OFD and searchable vector PDF have independent text and before/after Cairo/native
checks. These checks do not replace older cross-renderer failures.

From a clean published directory (set DOTNET_ROOT as needed):

```sh
./Ofdrw.Cli inspect-archive /path/to/grouped-source.ofd --rules TEXT_SIZE,TEXT_HSCALE,IMAGE_INTERPOLATE,PAGEBLOCK_DEPTH
./Ofdrw.Cli convert-pdf /path/to/grouped-source.ofd /new/output.pdf
```

Selected four rules pass. Full default scope may still report the ordinary OFD
DocType declaration: this document is not an OFD-A certificate. No effective
font size/transform, templates/Composite expansion, signature verification or
repair is implied. Source data are synthetic and contain no personal records.
Reproduce the complete oracle with tests/reference/archive_page_probe.py.
