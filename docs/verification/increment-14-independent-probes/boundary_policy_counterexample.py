# Hypothetical policy model only, not product implementation; repository MIT license.
from pathlib import Path
from PIL import Image
import numpy as np,json
w=Path(__file__).resolve().parent;old=w.parent.parent/'local-increment-13/independent';yy,xx=np.indices((32,32));x=xx+.5;y=yy+.5

def bitmap(left,top,right,bottom,closed):
 mask=(x>=left)&(y>=top)&((x<=right)if closed else(x<right))&((y<=bottom)if closed else(y<bottom));n=mask.reshape(4,8,4,8).sum(axis=(1,3));return((255*(64-n)+32)//64).astype(np.uint8)
legacy_source=bitmap(.5,.5,8.5,16.5,False);legacy_rotated=bitmap(15.5,.5,31.5,8.5,False);closed_source=bitmap(.5,.5,8.5,16.5,True);closed_rotated=bitmap(15.5,.5,31.5,8.5,True)
assert np.array_equal(legacy_source,np.array(Image.open(old/'tie-exact-sample-center-source.png').convert('L')));assert np.array_equal(legacy_rotated,np.array(Image.open(old/'tie-exact-sample-center-rotated.png').convert('L')));assert np.array_equal(closed_rotated,np.rot90(closed_source,-1))
Image.fromarray(closed_source).save(w/'hypothetical-closed-source.png');Image.fromarray(closed_rotated).save(w/'hypothetical-closed-rotated.png');r={'scope':'Independent model of one binary-exact rectangle; symmetric closed-boundary point rule is hypothetical, no production code/API exists or was edited.','legacyModelMatchesArchivedSourceAndRotation':True,'closedModelIsQuarterInvariantForThisRectangle':True,'closedModelChangedArchivedSourcePixels':int(np.count_nonzero(closed_source!=legacy_source)),'closedSourceGray':closed_source.tolist(),'closedRotatedGray':closed_rotated.tolist(),'assessment':'A symmetric boundary ownership policy can remove this point-set asymmetry but necessarily changes archived legacy pixels. It must not silently replace legacy8x default or old goldens. Any future explicit opt-in/vector coverage policy needs new independent solid/alpha/shared-edge/hole/clip/transform tests, retained old unchanged references, real charged work and existing hard caps. This one rectangle is not a proposed complete renderer or a guarantee for images/curves/general clipping.'};(w/'boundary-policy-counterexample.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps(r,indent=2))
