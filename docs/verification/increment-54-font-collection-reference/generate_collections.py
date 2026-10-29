from pathlib import Path
import copy, json, hashlib, struct, shutil
from fontTools.ttLib import TTFont, TTCollection
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
r=Path('/workspace/OFDRW.NET'); d=r/'artifacts/local-increment-54/research/assets'; d.mkdir(parents=True,exist_ok=True)
def names(f,family):
 for id,value in [(1,family),(2,'Regular'),(3,family+'-Regular'),(4,family+' Regular'),(6,family.replace(' ','')+'-Regular'),(16,family),(17,'Regular')]:
  for platform,encoding,lang in [(3,1,0x409),(1,0,0)]:f['name'].setName(value,id,platform,encoding,lang)
 if 'CFF ' in f:
  c=f['CFF '].cff;c.fontNames=[family.replace(' ','')+'-Regular'];c.topDictIndex[0].FullName=family+' Regular';c.topDictIndex[0].FamilyName=family
 f['head'].created=f['head'].modified=2082844800
 f.recalcTimestamp=False
base=TTFont(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf',recalcTimestamp=False)
a=copy.deepcopy(base);b=copy.deepcopy(base);names(a,'Ofdrw Collection CJK One');names(b,'Ofdrw Collection CJK Two')
# Same real CJK outlines intentionally: distinct naming isolates collection selection from outline mutation.
for label,fonts in [('cjk-cff-v1.otc',[a,b])]:
 c=TTCollection();c.fonts=fonts;c.save(d/label,shareTables=True)
for i,width in enumerate([600,900]):
 fb=FontBuilder(1000,isTTF=True);fb.setupGlyphOrder(['.notdef','A','uni4E2D']);glyphs={}
 for name in ['.notdef','A','uni4E2D']:
  p=TTGlyphPen(None)
  if name!='.notdef':p.moveTo((50,0));p.lineTo((width-50,0));p.lineTo((width-50,700 if i==0 else 450));p.lineTo((50,700 if i==0 else 450));p.closePath()
  glyphs[name]=p.glyph()
 fb.setupCharacterMap({65:'A',0x4e2d:'uni4E2D'});fb.setupGlyf(glyphs);fb.setupHorizontalMetrics({n:(width,50) for n in glyphs});fb.setupHorizontalHeader(ascent=800,descent=-200);fb.setupNameTable({'familyName':f'Ofdrw Synthetic {i}','styleName':'Regular','uniqueFontIdentifier':f'OfdrwSynthetic{i}','fullName':f'Ofdrw Synthetic {i} Regular','psName':f'OfdrwSynthetic{i}-Regular','version':'Version 1.0'});fb.setupOS2(sTypoAscender=800,sTypoDescender=-200,usWinAscent=800,usWinDescent=200);fb.setupPost();fb.setupMaxp();fb.font['head'].created=fb.font['head'].modified=2082844800;fb.font.recalcTimestamp=False;fb.save(d/f'synthetic-{i}.ttf')
syn=[TTFont(d/f'synthetic-{i}.ttf',recalcTimestamp=False) for i in range(2)]
for name,fonts in [('synthetic-v1.ttc',syn),('mixed-v1.otc',[a,syn[1]])]:
 c=TTCollection();c.fonts=fonts;c.save(d/name,shareTables=True)
# TTC v2 uses a 12-byte unsigned DSIG trailer after offsets; shift every absolute font/table offset.
x=bytearray((d/'synthetic-v1.ttc').read_bytes());n=struct.unpack_from('>I',x,8)[0];end=12+4*n; offsets=list(struct.unpack_from('>'+str(n)+'I',x,12));x[end:end]=b'\0'*12;struct.pack_into('>I',x,4,0x20000)
for i,off in enumerate(offsets):
 new=off+12;struct.pack_into('>I',x,12+4*i,new);nt=struct.unpack_from('>H',x,new+4)[0]
 for j in range(nt):p=new+12+16*j+8;struct.pack_into('>I',x,p,struct.unpack_from('>I',x,p)[0]+12)
(d/'synthetic-v2-zero-dsig.ttc').write_bytes(x)
for name in ['OFL.txt','COPYRIGHT.txt']:shutil.copyfile(r/'tests/Ofdrw.Tests/Fixtures/LayoutFont'/name,d/name)
report={'fontToolsVersion':__import__('fontTools').__version__,'source':'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf','syntheticLicense':'Original test geometry and generator: repository MIT license.','cffNote':'Two renamed OFL CJK derivatives; same outlines, distinct names. Synthetic faces differ in advances and rectangle outlines.','collections':[]}
for path in sorted(d.glob('*')):
 if path.suffix not in ['.ttc','.otc']:continue
 c=TTCollection(path);faces=[]
 for f in c.fonts:
  cmap=f.getBestCmap();g=cmap[0x4e2d]; faces.append({'postScriptName':f['name'].getDebugName(6),'glyphCount':len(f.getGlyphOrder()),'cmapU4E2D':g,'advanceU4E2D':f['hmtx'][g][0],'tables':{tag:{'offset':entry.offset,'length':entry.length,'sha256':hashlib.sha256(f.reader[tag]).hexdigest()} for tag,entry in f.reader.tables.items()}})
 shared=[tag for tag in faces[0]['tables'] if all(tag in f['tables'] and f['tables'][tag]['offset']==faces[0]['tables'][tag]['offset'] for f in faces[1:])]
 report['collections'].append({'file':path.name,'length':path.stat().st_size,'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'faces':faces,'sharedTables':shared})
(d.parent/'fonttools-collections.json').write_text(json.dumps(report,indent=2)+'\n');print([(x['file'],x['length'],len(x['sharedTables'])) for x in report['collections']])
