# Owned SyntheticFont derivatives for quota controls; repository MIT. No external font source.
from pathlib import Path
import argparse,hashlib,json
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser();p.add_argument('--synthetic-font',required=True);p.add_argument('--output',required=True);a=p.parse_args();out=Path(a.output);out.mkdir(parents=True,exist_ok=True)
for i in range(9):
 f=TTFont(a.synthetic_font,recalcTimestamp=False);f['head'].modified=3900000000+i;f.save(out/f'owned-{i}.ttf')
f=TTFont(a.synthetic_font,recalcTimestamp=False);f['head'].modified=3876054708;f['OS/2'].fsType=0x100;f.save(out/'owned-no-subset.ttf')
assert len({hashlib.sha256((out/f'owned-{i}.ttf').read_bytes()).hexdigest()for i in range(9)})==9
