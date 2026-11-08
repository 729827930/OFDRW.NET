from fontTools.fontBuilder import FontBuilder
from fontTools.pens.t2CharStringPen import T2CharStringPen
from pathlib import Path
import struct

def draw(name, kind):
    pen = T2CharStringPen(700, None)
    if kind == 0:
        pen.moveTo((0,0)); pen.lineTo((0,700)); pen.lineTo((700,700)); pen.lineTo((700,0)); pen.closePath()
    elif kind == 1:
        pen.moveTo((0,0)); pen.lineTo((350,700)); pen.lineTo((700,0)); pen.closePath()
    cs = pen.getCharString(None, None)
    return cs

glyphs = {".notdef": draw(".notdef",0), "A": draw("A",0), "B": draw("B",1), "C": draw("C",1)}
order = [".notdef","A","B","C"]
fb = FontBuilder(1000, isTTF=False)
fb.setupGlyphOrder(order)
fb.setupCharacterMap({0x41:"A", 0x42:"B", 0x43:"C"})
fb.setupCFF("OfdrwCffTest-Regular", {"FullName":"Ofdrw CFF test","FamilyName":"Ofdrw CFF test","Weight":"Regular"}, glyphs, {})
fb.setupHorizontalMetrics({name:(700,0) for name in order})
fb.setupHorizontalHeader(ascent=800, descent=-200)
fb.setupNameTable({"familyName":"Ofdrw CFF test","styleName":"Regular"})
fb.font["name"].setName("OfdrwCffTest-Regular", 6, 3, 1, 0x409)
fb.setupOS2(sTypoAscender=800, sTypoDescender=-200, usWinAscent=800, usWinDescent=200)
fb.setupPost()
out=Path("tests/Ofdrw.Tests/Fixtures/CffComposite/cff.otf");out.parent.mkdir(parents=True,exist_ok=True);fb.save(str(out))
print(out,out.stat().st_size)
