#!/usr/bin/env python3
"""Original MIT rectangle-glyph test fonts. No third-party outlines or font data."""
from pathlib import Path
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import newTable
from fontTools.ttLib.tables._k_e_r_n import KernTable_format_0
from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
OUT=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LegacyKern'
def build(name,subtables,gpos=False):
 chars=' AVToficet';order=['.notdef','space']+list(chars[1:])+['ffi'];fb=FontBuilder(1000,isTTF=True);fb.setupGlyphOrder(order);fb.setupCharacterMap({ord(c):('space'if c==' 'else c)for c in chars});glyphs={}
 for i,n in enumerate(order):
  pen=TTGlyphPen(None)
  if n!='space':
   pen.moveTo((30,0));pen.lineTo((380+i*11,0));pen.lineTo((380+i*11,600+i*7));pen.lineTo((30,600+i*7));pen.closePath()
  glyphs[n]=pen.glyph()
 fb.setupGlyf(glyphs);fb.setupHorizontalMetrics({n:(250 if n=='space'else 1000 if n=='ffi'else 600,0)for n in order});fb.setupHorizontalHeader(ascent=800,descent=-200);fb.setupNameTable(dict(familyName='OFDRW Owned Legacy Kern',styleName='Regular',uniqueFontIdentifier='OFDRW-owned-kern-'+name,fullName='OFDRW Owned Legacy Kern '+name,psName='OfdrwOwnedKern-'+name));fb.setupOS2(sTypoAscender=800,sTypoDescender=-200,usWinAscent=800,usWinDescent=200,fsType=0);fb.setupPost();fb.setupMaxp();font=fb.font
 addOpenTypeFeaturesFromString(font,'languagesystem DFLT dflt; feature liga {sub f f i by ffi;} liga;'+('feature kern {pos A V -200;} kern;'if gpos else''))
 if subtables:
  kern=newTable('kern');kern.version=0;kern.kernTables=[]
  for coverage,pairs in subtables:
   sub=KernTable_format_0();sub.version=0;sub.coverage=coverage;sub.kernTable=pairs;kern.kernTables.append(sub)
  font['kern']=kern
 font['head'].created=font['head'].modified=2082844800;font.recalcTimestamp=False;font.save(OUT/(name+'.ttf'))
def main():
 OUT.mkdir(exist_ok=True);pairs={('A','V'):-120,('V','A'):-80,('T','o'):-60,('ffi','c'):-40}
 build('basic',[(1,pairs)]);build('additive',[(1,pairs),(1,{('A','V'):-30,('T','o'):20})]);build('override',[(1,pairs),(9,{('A','V'):-25,('V','A'):0})]);build('gpos',[(1,pairs)],True);build('none',[]);print('5 owned TrueType fonts')
if __name__=='__main__':main()
