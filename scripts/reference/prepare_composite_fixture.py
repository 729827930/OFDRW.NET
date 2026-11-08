"""Generate the synthetic composite-glyph TrueType fixture used by subset tests.
Owned synthetic font (not a third-party asset); deterministic output with FontTools 4.61.1.
Glyph order: .notdef, unused1, base, unused3, composite(component=base). cmap A->base(2), B->composite(4)."""
from pathlib import Path
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

def square():
    pen = TTGlyphPen(None)
    pen.moveTo((0, 0)); pen.lineTo((0, 700)); pen.lineTo((700, 700)); pen.lineTo((700, 0)); pen.closePath()
    return pen.glyph()

glyphs = {".notdef": TTGlyphPen(None).glyph(), "unused1": square(), "base": square(), "unused3": square()}
pen = TTGlyphPen(glyphs)
pen.addComponent("base", (1, 0, 0, 1, 0, 0))
glyphs["composite"] = pen.glyph()
order = [".notdef", "unused1", "base", "unused3", "composite"]
fb = FontBuilder(1000, isTTF=True)
fb.setupGlyphOrder(order)
fb.setupCharacterMap({0x41: "base", 0x42: "composite"})
fb.setupGlyf(glyphs)
fb.setupHorizontalMetrics({name: (700, 0) for name in order})
fb.setupHorizontalHeader(ascent=800, descent=-200)
fb.setupNameTable({"familyName": "Ofdrw composite test", "styleName": "Regular"})
fb.setupOS2(sTypoAscender=800, sTypoDescender=-200, usWinAscent=800, usWinDescent=200)
fb.setupPost()
out = Path("tests/Ofdrw.Tests/Fixtures/TrueTypeComposite/composite.ttf")
out.parent.mkdir(parents=True, exist_ok=True)
fb.save(str(out))
print(out, out.stat().st_size)
