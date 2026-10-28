# Original independent PDF-source rotation control; repository MIT license.
from pathlib import Path
from PIL import Image,ImageChops,ImageFilter,ImageStat
import subprocess,json,numpy as np
work=Path(__file__).resolve().parent/'flags-balanced';records=[]
for name,page in [('native-stroke-clips',2),('native-text-clips',1)]:
 for flag in['false','true']:
  label=name+'-flag-'+flag;case={'case':label,'sourcePage':page,'renderers':{}}
  for tool in['pdftocairo','pdftoppm']:
   imgs=[]
   for variant,w,h in[('source',400,300),('rotated',300,400)]:
    prefix=work/(label+'-'+variant+'-'+tool);subprocess.run(['/usr/bin/'+tool,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x',str(w),'-scale-to-y',str(h),str(work/(label+'-'+variant+'.pdf')),str(prefix)],check=True,capture_output=True);imgs.append(Image.open(str(prefix)+'.png').convert('RGB'))
   expected=imgs[0].transpose(Image.Transpose.ROTATE_270);a=np.array(imgs[1].convert('L'))<245;b=np.array(expected.convert('L'))<245;union=np.count_nonzero(a|b);inter=np.count_nonzero(a&b);da=np.array(imgs[1].convert('L').point(lambda v:255 if v<245 else 0).filter(ImageFilter.MaxFilter(3)))>0;db=np.array(expected.convert('L').point(lambda v:255 if v<245 else 0).filter(ImageFilter.MaxFilter(3)))>0;outside=(np.count_nonzero(a&~db)+np.count_nonzero(b&~da))/union;delta=ImageChops.difference(imgs[1],expected);mae=sum(ImageStat.Stat(delta).mean)/3;maxerr=int(np.array(delta).max());r={'threshold':245,'iou':inter/union,'outside1px':outside,'rgbMAE':mae,'maxChannel':maxerr,'byteExact':maxerr==0,'passed':bool(inter/union>=.95 and outside<.005 and mae<=.5)};assert r['passed'],(label,tool,r);case['renderers'][tool]=r
  records.append(case)
(work.parent/'clip-pdf-rotation.json').write_text(json.dumps({'passed':True,'scope':'Current product PDF source page vs independent pixel90degree rotation; no geometric/input/reference compensation. Both clipflags with nonuniform external shear; image true clip sourceArea normalizes original image scaling to remain under existing200ksegment cap. Original unbalanced true case rejection retained separately.','records':records},indent=2)+'\n');print(json.dumps(records))
