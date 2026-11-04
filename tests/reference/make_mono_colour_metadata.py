#!/usr/bin/env python3
"""Owned OFL CJK derivative with one COLR0 glyph; no font download."""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.colorLib.builder import buildCOLR,buildCPAL
import hashlib,json
root=Path(__file__).resolve().parents[2];source=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';dest=root/'tests/Ofdrw.Tests/Fixtures/MonoColourMetadata'
dest.mkdir(parents=True,exist_ok=True)
font=TTFont(source,recalcTimestamp=False);cmap=font.getBestCmap();family='OfdrwMonoMetadata';ps=family+'-Regular'
for record in font['name'].names:
 if record.nameID in[1,2,3,4,6]:
  value={1:family,2:'Regular',3:family+'-0.1',4:family+' Regular',6:ps}[record.nameID]
  record.string=value.encode(record.getEncoding())
if'CFF 'in font:
 cff=font['CFF '].cff;cff.fontNames=[ps];top=cff.topDictIndex[0];top.FullName=family+' Regular';top.FamilyName=family
font['COLR']=buildCOLR({cmap[ord('中')]:[(cmap[ord('文')],0),(cmap[ord('A')],1)]},version=0,glyphMap=font.getReverseGlyphMap());font['CPAL']=buildCPAL([[(1,0,0,1),(0,.5,1,.6)]])
assert font['COLR'].version==font['CPAL'].version==0
font.save(dest/'OfdrwMonoMetadata-Regular.otf');del font['COLR'];del font['CPAL'];font.save(dest/'OfdrwMonoMetadata-Control.otf');font.close()
paths=[source,dest/'OfdrwMonoMetadata-Regular.otf',dest/'OfdrwMonoMetadata-Control.otf'];r={'source':'../LayoutFont/OfdrwLayoutCJK-Regular.otf','sourceLicense':'../LayoutFont/OFL.txt','sourceCopyright':'../LayoutFont/COPYRIGHT.txt','renamedFamily':family,'colorBaseCharacter':'中','layerCharacters':['文','A'],'purpose':'Ordinary glyph preservation with color-base rejection, not color rendering.','hashes':{str(p.relative_to(root)):hashlib.sha256(p.read_bytes()).hexdigest()for p in paths}}
(dest/'provenance.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(r,ensure_ascii=False,indent=2))
for name in['OFL.txt','COPYRIGHT.txt']:(dest/name).write_bytes((source.parent/name).read_bytes())
