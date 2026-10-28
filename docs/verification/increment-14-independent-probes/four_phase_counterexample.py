# Original exact prototype-policy counterexample; no product change, repository MIT.
from pathlib import Path
from fractions import Fraction as F
from PIL import Image
import numpy as np,json,zipfile,xml.etree.ElementTree as E,subprocess,os
w=Path(__file__).resolve().parent;repo=w.parents[2];old=repo/'artifacts/local-increment-13/independent';eps=F(1,2**22);phase_records=[]
for sx,sy in[(-1,-1),(-1,1),(1,-1),(1,1)]:
 x=F(1,2)+sx*eps;y=F(1,2)+sy*eps;rx=F(63,2)+sx*eps;ry=F(1,2)+sy*eps;phase_records.append({'signs':[sx,sy],'sourceInsideRightExcluded':bool(x+y<1),'rotatedInsideLeftIncluded':bool(rx>=31+ry)})
old_count=sum(x['sourceInsideRightExcluded']for x in phase_records);new_count=sum(x['rotatedInsideLeftIncluded']for x in phase_records);assert(old_count,new_count)==(1,3)
yy,xx=np.indices((32,32));black_source=np.zeros((32,32),dtype=int);black_rotated=np.zeros((32,32),dtype=int)
for sx,sy in[(-1,-1),(-1,1),(1,-1),(1,1)]:
 x=xx+.5+sx*float(eps);y=yy+.5+sy*float(eps);black_source+=((x>=0)&(y>=0)&(y<1)&(x<1-y));black_rotated+=((y>=0)&(y<1)&(x>=31+y)&(x<32))
source_n=black_source.reshape(4,8,4,8).sum((1,3));rotated_n=black_rotated.reshape(4,8,4,8).sum((1,3));source_gray=((255*(256-source_n)+128)//256).astype('uint8');rotated_gray=((255*(256-rotated_n)+128)//256).astype('uint8');Image.fromarray(source_gray).save(w/'hypothetical-fourphase-triangle-source.png');Image.fromarray(rotated_gray).save(w/'hypothetical-fourphase-triangle-rotated.png')
# Verify legacy endpoints against the actual frozen native renderer before extrapolating its Scan rule.
with zipfile.ZipFile(old/'tie-exact-sample-center.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
q='{http://www.ofdspec.org/2016}';part='Doc_0/Pages/Page_0/Content.xml';r=E.fromstring(parts[part]);r.find('.//'+q+'AbbreviatedData').text='M 0 0 L 0.125 0 L 0 0.125 C';parts[part]=E.tostring(r);source=w/'triangle-phase-legacy.ofd'
with zipfile.ZipFile(source,'w')as z:
 for n,b in parts.items():z.writestr(n,b)
cli=repo/'artifacts/local-increment-13/packaged-final/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');plan=w/'triangle-phase-legacy.json';plan.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':90}]}));rot=w/'triangle-phase-legacy-rotated.ofd';subprocess.run([str(cli),'edit-ofd',str(plan),str(rot),str(source)],env=env,check=True,capture_output=True)
observed=[]
for label,path,pixel in[('source',source,(0,0)),('rotated',rot,(3,0))]:
 out=w/('triangle-phase-legacy-'+label+'.png');subprocess.run([str(cli),'render',str(path),'1','4','4',str(out)],env=env,check=True,capture_output=True);observed.append(Image.open(out).convert('L').getpixel(pixel))
assert observed==[255,251];report={'scope':'Exact four constant binary epsilon joint opaque passes on a single tiny45degree triangle, no font/curve/alpha/world precision issue. Hypothetical prototype model, no product mode/API implemented. Current frozen Scan endpoint model verified by actual legacy source/rotatedrender.','epsilonDeviceSampleUnits':str(eps),'allCoordinatesBinaryExact':True,'phaseRecords':phase_records,'sourceBlackPhaseCountAtOnlySample':old_count,'rotatedBlackPhaseCountAtOnlySample':new_count,'hypotheticalSourcePixelGray':int(source_gray[0,0]),'hypotheticalRotatedPixelGray':int(rotated_gray[0,3]),'exactAreaPixelGray':253,'legacyObservedEndpointPixels':observed,'fourPhaseQuarterByteExact':False,'counterexample':'Two of four phase points remain exactly on the45degree edge. Inherited lowerinclusive/upperexclusive Scan gives1/4 source versus3/4 rotatedmembership. Finite symmetric offsets do not eliminate every boundary tie, they move it. Averaging completejointRGBApasses cannot remove this opaque primitive failure.','recommendation':'Do not claim a general symmetry/analyticaccuracy policy from four legacy passes. Defer, or explicitly define robust rotationinvariant point-on-edge/coverage semantics first; keep olddefault/goldens/caps and falsecontrols unchanged.'};(w/'four-phase-counterexample.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
