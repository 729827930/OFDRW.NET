#!/usr/bin/env python3
"""Original MIT rectangle outlines and authored UVS maps; FontTools is test-only."""
from pathlib import Path
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib.tables._c_m_a_p import CmapSubtable
out=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/VariationCmap'
out.mkdir(exist_ok=True)
order=['.notdef','A','one','two','supplementary','one.variant','two.variant','supplementary.variant']
fb=FontBuilder(1000,isTTF=True);fb.setupGlyphOrder(order)
fb.setupCharacterMap({0x41:'A',0x4e00:'one',0x4e8c:'two',0x20000:'supplementary'})
glyphs={}
for i,name in enumerate(order):
 p=TTGlyphPen(None);p.moveTo((30,0));p.lineTo((250+30*i,0));p.lineTo((250+30*i,400+40*i));p.lineTo((30,400+40*i));p.closePath();glyphs[name]=p.glyph()
fb.setupGlyf(glyphs);fb.setupHorizontalMetrics({name:(500+40*i,0)for i,name in enumerate(order)})
fb.setupHorizontalHeader(ascent=900,descent=-100)
fb.setupNameTable(dict(familyName='OFDRW Owned Variation',styleName='Regular',uniqueFontIdentifier='OFDRW-owned-variation',fullName='OFDRW Owned Variation',psName='OfdrwOwnedVariation'))
fb.setupOS2(sTypoAscender=900,sTypoDescender=-100,usWinAscent=900,usWinDescent=100,fsType=0);fb.setupPost();fb.setupMaxp()
sub=CmapSubtable.newSubtable(14);sub.platformID=0;sub.platEncID=5;sub.language=0;sub.cmap={}
sub.uvsDict={0xfe00:[(0x41,None)],0xe0100:[(0x4e00,None),(0x4e8c,'two.variant')],0xe0101:[(0x4e00,'one.variant'),(0x20000,'supplementary.variant')],0xe01ef:[(0x20000,None)]}
fb.font['cmap'].tables.append(sub);fb.font['head'].created=fb.font['head'].modified=2082844800;fb.font.recalcTimestamp=False;fb.font.save(out/'variation.ttf')
print('1 owned UVS font')
