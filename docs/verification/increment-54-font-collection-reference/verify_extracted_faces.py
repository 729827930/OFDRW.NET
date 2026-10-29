from pathlib import Path
import json,hashlib,struct,sys,io
from fontTools.ttLib import TTFont,TTCollection
from fontTools.pens.boundsPen import BoundsPen
r=Path('/workspace/OFDRW.NET');assets=r/'artifacts/local-increment-54/research/assets'
def checksum(data):
 data+=b'\0'*((-len(data))%4);return sum(struct.unpack('>'+str(len(data)//4)+'I',data))&0xffffffff
def inspect(font):
 cmap=font.getBestCmap();g=cmap[0x4e2d];gs=font.getGlyphSet();p=BoundsPen(gs);gs[g].draw(p)
 return {'postScriptName':font['name'].getDebugName(6),'glyphIdU4E2D':font.getGlyphID(g),'advanceU4E2D':font['hmtx'][g][0],'outlineBoundsU4E2D':p.bounds}
records=[]
for spec in sys.argv[1:]:
 # inputCollection:index:outputStandalone; controlled local fixture paths contain no colons.
 src,idx,out=spec.rsplit(':',2);idx=int(idx);f=TTCollection(src).fonts[idx];data=Path(out).read_bytes();actual=TTFont(io.BytesIO(data),checkChecksums=2);expected=inspect(f);observed=inspect(actual);assert expected==observed,(out,expected,observed)
 assert set(f.reader.tables)==set(actual.reader.tables)
 for tag in f.reader.tables:
  a=f.reader[tag];b=actual.reader[tag]
  if tag=='head':a=a[:8]+b'\0'*4+a[12:];b=b[:8]+b'\0'*4+b[12:]
  assert a==b,(out,tag)
 assert checksum(data)==0xb1b0afba,(out,hex(checksum(data)))
 for tag,e in actual.reader.tables.items():
  raw=actual.reader[tag]
  if tag=='head':raw=raw[:8]+b'\0'*4+raw[12:]
  assert checksum(raw)==e.checkSum,(out,tag)
 records.append({'source':src,'index':idx,'output':out,'sha256':hashlib.sha256(data).hexdigest(),'length':len(data),'wholeFontChecksum':hex(checksum(data)),'allTableChecksumsCorrect':True,'tablePayloadsEqualExceptHeadAdjustment':True,**observed})
print(json.dumps({'passed':True,'faces':records},indent=2))
