#!/usr/bin/env python3
"""Original MIT diagnostic fonts derived only from our rectangle-glyph LegacyKern/none fixture."""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables import otTables
from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
ROOT=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures';OUT=ROOT/'SinglePosition'
def main():
 OUT.mkdir(exist_ok=True)
 programs={
 'single1':'feature kern {pos [A V] <20 -30 40 0>;} kern;',
 'single2':'feature kern {pos A <20 30 40 0>;pos V <-10 -20 -50 0>;pos ffi <5 15 25 0>;} kern;',
 'extension':'lookup Singles useExtension {pos A <20 30 40 0>;pos V <-10 -20 -50 0>;pos ffi <5 15 25 0>;} Singles; feature kern {lookup Singles;} kern;',
 'mixed':'lookup Singles {pos A <20 30 40 0>;pos V <-10 -20 -50 0>;pos ffi <5 15 25 0>;} Singles; lookup Pairs {pos A V -80;pos V A -60;pos ffi c -40;} Pairs; feature kern {lookup Singles;lookup Pairs;} kern;'}
 for name,program in programs.items():
  f=TTFont(ROOT/'LegacyKern/none.ttf',recalcTimestamp=False)
  del f['GSUB']
  addOpenTypeFeaturesFromString(f,'languagesystem DFLT dflt; feature liga {sub f f i by ffi;} liga;'+program)
  for n in [1,3,4,6]:f['name'].setName('OfdrwOwnedSingle-'+name,n,3,1,0x409)
  f['head'].created=f['head'].modified=2082844800;f.save(OUT/(name+'.ttf'))
  lookups=f['GPOS'].table.LookupList.Lookup
  print(name,[(l.LookupType,[(s.ExtSubTable.Format if l.LookupType==9 else s.Format)for s in l.SubTable])for l in lookups])
 f=TTFont(OUT/'single2.ttf',recalcTimestamp=False);lookup=f['GPOS'].table.LookupList.Lookup[0]
 zero=otTables.SinglePos();zero.Format=1;zero.Coverage=otTables.Coverage();zero.Coverage.glyphs=['A'];zero.ValueFormat=0;zero.Value=None
 lookup.SubTable.insert(0,zero);lookup.SubTableCount=len(lookup.SubTable);f.save(OUT/'subtables.ttf')
 print('subtables: matching zero-format first subtable must stop this lookup')
if __name__=='__main__':main()
