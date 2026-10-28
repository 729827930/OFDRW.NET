# Rendering reliability counterexamples

This small owned group reproduces a current visual limitation. **Nothing is marked visually fixed.** Three100mm square no-font/no-image OFDs contain a constant-alpha150 colored backdrop, an opaque black triangle and (except body) an alpha160 orange foreground. `clip` additionally uses a full rectangular viewport. All geometry/pixels are authored here under MIT. The two frozen body PNGs are unchanged increment20 reference images from the owned CJK/OFL workflow; no font software or new dependency is included.

From the repository root after creating artifacts:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/reliability-published
dotnet artifacts/reliability-published/Ofdrw.Cli.dll convert-pdf samples/documents/render-reliability/render-alpha-plain.ofd artifacts/reliability.pdf
python3 scripts/acceptance_render_reliability.py --published artifacts/reliability-published --dotnet-root /path/to/dotnet-directory --test-assets samples/documents/render-reliability --retained-dir samples/documents/render-reliability/frozen-increment20 --work-dir artifacts/reliability-check
```

The first conversion reproduces [render-alpha-plain.pdf](render-alpha-plain.pdf) exactly. Python/Pillow12.3/pypdf6.10 and Poppler25.03 are **test tools**, not product runtime requirements; previously audited tools were used, with no new dependency installed. The diagnostic requires an apphost compatible with the host OS. It executes the published product from a clean directory and empty executable PATH, generates a separate independently authored PDF with no OFDRW dependency, and retains real outputs and JSON.

**Expected diagnostic exit is1**, with `diagnosticChecksPassed:true`, `visualAcceptancePassed:false`, `passed:false`. Cairo reaches channel2 over unchanged tolerance1 at20pixels in the minimal product case and22pixels in the independent PDF. Soft/hard/no-clip controls preserve the contributor; Splash stays within1. The original two-page [annotation composition sample](../annotation-composition/README.md) remains byte-identical and still has7Cairo pixels over1. Its original frozen body PNGs and source positions/colors/alpha are used unchanged; no reference is regenerated or moved.

The native regression separately integrates the exact triangle inequality at64sample centers, using rational integers and source-over byte arithmetic before downsampling. Its plain/full-viewport buffers match exactly. A previous test assumption that rounded the body before blending was corrected; it was not a product fix or a loosened visual gate.

Equivalent isolated-group experiments can improve Cairo but produce a Splash edge fringe on the real sample; they were rejected. Original wide-rich Splash, exact nativeTTF3pixel rotation and original Java AWT origin/Path-CTM limitations remain, with no compensation added to .NET coordinates. This group does not prove full renderer equality or Windows/macOS/GUI/PDFUA acceptance. See [increment21](../../../docs/INCREMENT-21.md) for classification, sample impact and retained candidate evidence. Existing targets are protected; crop/hide/delete are never redaction.
