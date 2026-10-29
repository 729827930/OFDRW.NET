# Localized Unicode collection families

`source.ofd` is a generated four-page Chinese form. Two resources select faces1/0 in the same embedded unsigned CFF1 OTC through Chinese family name1 aliases: `迁移验证简体1` and `语言标签简体0`. Format1 tags, simplified/traditional Chinese and supplementary-plane family aliases have independent controls. PostScript name6 remains the original permitted ASCII; copyright and OFL metadata remain inside the fonts and PDF notices.

Use the repository build/publish instructions with .NET10. In the selected execution environment every SDK caller must source `/tmp/ofdrw-env42.sh`, explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`; do not create a new CLI Home, escalate or inspect/change certificates. `CLI` below is the absolute published apphost and `SAMPLE` this absolute directory. Run from an empty directory with the .NET10 runtime available:

```sh
"$CLI" inspect-fonts "$SAMPLE/source.ofd" > fonts.json
"$CLI" inspect-font-aliases "$SAMPLE/source.ofd" > aliases.json
"$CLI" render "$SAMPLE/source.ofd" 1 240 260 preview.png
"$CLI" convert-pdf "$SAMPLE/source.ofd" source.pdf
"$CLI" edit-ofd "$SAMPLE/edit.json" edited.ofd "$SAMPLE/source.ofd"
"$CLI" convert-pdf edited.ofd edited.pdf
"$CLI" edit-ofd "$SAMPLE/replace.json" replaced.ofd "$SAMPLE/source.ofd"
"$CLI" convert-pdf replaced.ofd replaced.pdf
"$CLI" merge-ofd merged.ofd "$SAMPLE/source.ofd" "$SAMPLE/source.ofd"
"$CLI" convert-pdf merged.ofd merged.pdf
```

`commands.json` encodes these ten calls; `expected-outputs.json` freezes ten outputs. Edit produces five pages and merging the source twice produces eight. `aliases.json` exposes supported effective collection records and the separate name records/characters/work usage; original `inspect-fonts` retains its existing font-work category. Neither is a total CPU measurement.

Only unique exact Unicode name1/name6 matches are supported, FontName then FamilyName with ordinal case-insensitive equality. Same-face language duplicates are allowed; cross-face ambiguity, substring guesses, width/normalization guesses, malformed supported Unicode and invalid PS names reject. Legacy codepages, full/typographic names4/16, system scanning/substitution and full font validation are not implemented. Raw records include language metadata; matching does not depend on the machine's UI locale. All candidate faces must be supported and fit budgets.

The CJK faces retain original glyph data and share geometry; distinct synthetic controls prove separate cached glyph widths and outlines. This is not OCR, text reflow or redaction. Linux Debian13 x64/.NET10.0.14 was tested; Windows/macOS/GUI/PDFUA were not. Historical visual failures remain at their original thresholds, so full visual acceptance is false. See OFL.txt, FONT-COPYRIGHT.txt and LICENSES.txt; root MIT and the separate ASF source notices remain in the repository.
