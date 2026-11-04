#!/usr/bin/env python3
"""Rebuild the small owned OFL collection fixture; no download or system fonts."""
from pathlib import Path
import argparse,copy,hashlib,importlib.metadata,json,shutil
from fontTools.ttLib import TTFont,TTCollection
ROOT=Path(__file__).resolve().parents[1]
def main():
 assert importlib.metadata.version('fonttools')=='4.61.1'
 logical=ROOT/'tests/Ofdrw.Tests/Fixtures/CollectionMonoMetadata';parser=argparse.ArgumentParser();parser.add_argument('--output',type=Path,default=logical,help='New empty directory; an existing fixture is never overwritten');args=parser.parse_args()
 source=ROOT/'tests/Ofdrw.Tests/Fixtures/MonoColourMetadata/OfdrwMonoMetadata-Regular.otf';out=args.output.resolve();out.mkdir(exist_ok=False);fonts=[];controls=[]
 for i in [0,1]:
  font=TTFont(source,recalcTimestamp=False);family=f'OfdrwCollectionMono{i}';ps=family+'-Regular';font['name'].names=[]
  for name,value in [(1,family),(2,'Regular'),(4,ps),(6,ps)]:font['name'].setName(value,name,3,1,0x409)
  font['name'].setName('集合普通'+str(i),1,3,1,0x804);cff=font['CFF '];cff.cff.fontNames=[ps];top=cff.cff.topDictIndex[0];top.FontName=ps;top.FullName=ps;top.FamilyName=family
  if i==1:
   glyph=font.getBestCmap()[ord('A')];advance,lsb=font['hmtx'][glyph];font['hmtx'][glyph]=(advance+40,lsb)
  fonts.append(font);control=copy.deepcopy(font);del control['COLR'];del control['CPAL'];control.save(out/f'OfdrwCollectionMono{i}-Control.otf');control.close();controls.append(str(out/f'OfdrwCollectionMono{i}-Control.otf'))
 collection=TTCollection();collection.fonts=fonts;collection.save(out/'OfdrwCollectionMono.otc',shareTables=True)
 for f in fonts:f.close()
 for name in ['OFL.txt','COPYRIGHT.txt']:shutil.copyfile(source.parent/name,out/name)
 files=[source,*sorted(out.glob('*.ot*'))];report=dict(source=str(source.relative_to(ROOT)),sourceLicense='../MonoColourMetadata/OFL.txt',families=['OfdrwCollectionMono0','OfdrwCollectionMono1'],localizedFamilies=['集合普通0','集合普通1'],colorBase='中',ordinaryLayerCharacters=['文','A'],secondFaceAAdvanceIncrease=40,sourceLicenseUnchanged=True,creatorTool='fonttools4.61.1',purpose='Paired COLR0/CPAL0 metadata face selection with ordinary outline preservation; real color glyph requests must refuse.',hashes={str((source if p==source else logical/p.name).relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest()for p in files})
 (out/'provenance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False,indent=2))
if __name__=='__main__':main()
