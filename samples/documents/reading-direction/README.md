# Explicit reading direction

The owned Chinese source has2pages, all16 ReadDirection x CharDirection combinations, actual embedded licensed CJK font, a template and a reusable composite. Positions are explicit scalar DX/DY gaps; this is not automatic vertical layout, vertical OpenType substitution, ruby, BiDi or canvas alignment. The16 body fields contain tight "中文中文". `edited` duplicates page1 and rotates the copy90degrees:3pages. `merged` appends the original:5pages.

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-reading-published
python3 -B scripts/replay_reading_sample.py --published /tmp/ofdrw-reading-published --dotnet-root /workspace/.toolchains/dotnet --work-dir /tmp/ofdrw-reading-replay
```

From repository root, the script executes eight real CLI commands and checks eight raw output hashes in replay.json, using the licensed fixture font. In another environment use the recorded SDK10.0.403/runtime10 settings; do not create an unconfigured CLI Home. The product does not require Java, Python, MuPDF or Poppler; those are independent test tools.

ReadDirection metadata never rotates/negates existing X/Y or DX/DY. New AddPositionedText requires embedded font, valid plain Latin/Han scalars and two explicit finite bounded gap arrays. No implicit advance or system-font fallback. CharDirection rotates glyph ink independently. PDF uses a reading text frame only for source baselines genuinely aligned and progressing with the declared direction, inverse-transforming invisible font glyphs/bounds to preserve ink geometry and each original baseline. Irregular/diagonal or contradictory metadata retains the prior explicit-placement path; whole-word extraction for such arbitrary geometry is not promised. Ordinary tight word searches were actually checked in16source/24edited/40merged field clips. Returned search rectangles are not occurrence counts.

Nonzero ReadDirection automatic text replacement explicitly refuses; rebuild explicit positioned codes instead. Signed editing refuses. Page deletion/cropping and reference removal are not redaction. GUI selection/clicks, Windows/macOS and PDF/UA are untested; full migration/visual acceptance remains incomplete and historical failures retain their thresholds. See docs/INCREMENT-66.md and LICENSES.md.
