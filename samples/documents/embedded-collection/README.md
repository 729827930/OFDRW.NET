# Embedded TTC/OTC font selection sample

`source.ofd` is a generated four-page Chinese form. Its two font resources point to one embedded unsigned CFF1 OTC file, selecting face1 and face0 by exact PostScript name. `source.pdf` and `preview.png` are actual outputs. The two licensed CJK faces share outlines; separate owned synthetic controls prove genuinely different metrics and outlines survive cache, text edit, annotation and PDF paths.

Build/publish from the repository README with .NET10. In the selected execution environment every SDK caller must first source `/tmp/ofdrw-env42.sh`, explicitly keep `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`; do not use a new CLI Home or modify certificates. Publish is local output, not package publication/deployment.

From an empty working directory, set `CLI` to the absolute published `Ofdrw.Cli` apphost and `SAMPLE` to this absolute sample directory. The .NET10 runtime must be available (`DOTNET_ROOT` where needed):

```sh
"$CLI" inspect-fonts "$SAMPLE/source.ofd" > fonts.json
"$CLI" render "$SAMPLE/source.ofd" 1 240 260 preview.png
"$CLI" convert-pdf "$SAMPLE/source.ofd" source.pdf
"$CLI" edit-ofd "$SAMPLE/edit.json" edited.ofd "$SAMPLE/source.ofd"
"$CLI" convert-pdf edited.ofd edited.pdf
"$CLI" edit-ofd "$SAMPLE/replace.json" replaced.ofd "$SAMPLE/source.ofd"
"$CLI" convert-pdf replaced.ofd replaced.pdf
"$CLI" merge-ofd merged.ofd "$SAMPLE/source.ofd" "$SAMPLE/source.ofd"
"$CLI" convert-pdf merged.ofd merged.pdf
```

`commands.json` encodes these nine calls and `expected-outputs.json` freezes nine output hashes. `fonts.json` must identify faces1/0 at the same `shared-cjk.otc` path. Editing produces five pages; merging the source twice produces eight. Object replacement changes fixed text without table reflow; deleting/cropping is not redaction.

Only a unique exact match of the preferred Unicode PostScript/family names is supported, using ordinal case-insensitive comparison, FontName then FamilyName. Unknown or ambiguous names fail; no substring/default0/system replacement or guessed collection index. Every candidate face must be supported and fit aggregate budgets. Signed collections, variable/CFF2/color/SVG/bitmap and complex shaping remain unsupported. Standalone-font aliases retain their existing meaning.

FontTools, pypdf and independent Cairo/Splash image-interior checks validate the workflow; full-page visual acceptance remains false because historical gates are still failing. Linux Debian13 x64/.NET10.0.14 was tested; Windows/macOS/GUI/PDFUA were not. Read OFL.txt, FONT-COPYRIGHT.txt and LICENSES.txt before reusing font data. Root MIT and the separate ASF Apache-2.0 source notice remain in the project.
