"""Observe public Pillow integer-to-RGBA conversion; do not replace strict expectations."""
from pathlib import Path
import json,hashlib
from PIL import Image
root=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/Gray16Tiff';rows=[]
for case in json.loads((root/'manifest.json').read_text())['cases']:
 try:
  with Image.open(root/(case['name']+'.tif'))as im:
   im.load();values=list(im.getdata());actual=im.convert('RGBA').tobytes();mode=im.mode
  clamped=bytes(c for v in values for c in[min(max(v,0),255)]*3+[255]);expected=bytes.fromhex(case['rgba']);rows.append(dict(name=case['name'],mode=mode,integerClampModelExact=clamped==actual,originalDisplayComparisonEqual=actual==expected,actualSha256=hashlib.sha256(actual).hexdigest(),expectedSha256=hashlib.sha256(expected).hexdigest()))
 except OSError as e:rows.append(dict(name=case['name'],error=str(e)))
print(json.dumps(dict(Pillow=Image.__version__,rows=rows,scope='Observed public conversion behavior of these36 decoded integer images:clamp to0..255, not full16-bit linear-to-sRGB transfer;8 original decode errors and36 strict display mismatches remain. Not Pillow source-code proof or all-version guarantee.'),indent=2))
