"""MIT original rectangle glyph diagnostic fonts; no downloaded typeface."""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
root=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures';out=root/'Composition';out.mkdir(exist_ok=True)
programs={'single':'feature ccmp {sub A by V;sub V by A;} ccmp;',
'order':'feature ccmp {sub A by V;} ccmp; feature liga {sub V V by ffi;} liga;',
'ligature':'feature ccmp {sub f i by ffi;} ccmp;',
'extension':'lookup Compose useExtension {sub A by V;} Compose;feature ccmp {lookup Compose;} ccmp;',
'multiple':'feature ccmp {sub A by V V;} ccmp;',
'recompose':'feature ccmp {sub A by f i;} ccmp;feature liga {sub f i by ffi;} liga;',
'overlap':'feature ccmp {sub A by f i;} ccmp;feature liga {sub i V by ffi;} liga;',
'overlap-wide':'feature ccmp {sub A by f i i i;} ccmp;feature liga {sub i V by ffi;} liga;',
'self':'feature ccmp {sub A by A A;} ccmp;',
'supplementary':'feature ccmp {sub A by V V;} ccmp;',
'non-nominal':'feature ccmp {sub A by V V;} ccmp;feature kern {pos V V -80;} kern;'}
for name,program in programs.items():
 f=TTFont(root/'LegacyKern/none.ttf',recalcTimestamp=False)
 for tag in ['GSUB','GPOS','kern']:
  if tag in f:del f[tag]
 addOpenTypeFeaturesFromString(f,'languagesystem DFLT dflt;'+program)
 for n in [1,3,4,6]:f['name'].setName('OfdrwOwnedComposition-'+name,n,3,1,0x409)
 if name=='overlap-wide':
  for table in f['cmap'].tables:
   if table.isUnicode():table.cmap[0xfb03]='ffi'
 if name in ['supplementary','overlap-wide']:
  from fontTools.ttLib.tables._c_m_a_p import CmapSubtable
  t=CmapSubtable.newSubtable(12);t.platformID=3;t.platEncID=10;t.language=0;t.cmap=dict(f.getBestCmap());t.cmap[0x20000]='A';f['cmap'].tables.append(t)
 f['head'].created=f['head'].modified=2082844800;f.save(out/(name+'.ttf'))
 print(name,[(l.LookupType,[getattr(s,'Format',None)for s in l.SubTable])for l in f['GSUB'].table.LookupList.Lookup])
