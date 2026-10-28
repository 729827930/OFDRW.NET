# Independent known-color/source-coordinate stroke oracle; repository MIT license.
from pathlib import Path
import json,numpy as np
from PIL import Image
w=Path(__file__).resolve().parent;a=(191*171+127)//255;expected=[(c*a+255*(255-a)+127)//255 for c in[20,40,200]];errors={}
# Path's left segment is x22; new source-coordinate width2 paints x21..23.
# Window x21.25..21.75 is outside fill and away from caps/joins and AA borders.
for tool in['native','pdftocairo','pdftoppm']:
 p=np.array(Image.open(w/('appearance-own-'+tool+'.png')).convert('RGB'));roi=p[200:280,90:94];err=int(np.abs(roi.astype(int)-expected).max());assert err<=1,(tool,err);errors[tool]=err
r={'passed':True,'sourceLineWidth':2,'strokeColor':[20,40,200,191],'objectAlpha':171,'effectiveAlpha':a,'expectedRGB':expected,'checkedPixels':320,'maxChannelError':errors,'scope':'Left straight stroke window entirely outside fill, known source coordinate x21.25..21.75 and y45..55. Existing RGBs retain independent GRAY16 and fill/image checks; no rerender or reference change.'};(w/'appearance-stroke-pixels.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps(r))
