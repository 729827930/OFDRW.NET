# Original minimal binary-exact straight-edge sample-boundary control; repository MIT.
from pathlib import Path
import zipfile,subprocess,os,json,numpy as np
from PIL import Image
w=Path(__file__).resolve().parent;cli=Path('/workspace/OFDRW.NET/artifacts/local-increment-20/packaged-verified/published/Ofdrw.Cli');env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');uri='http://www.ofdspec.org/2016';records=[]
def run(cmd):
 r=subprocess.run(list(map(str,cmd)),env=env,capture_output=True,text=True);assert r.returncode==0,(cmd,r.stderr)
for label,epsilon in[('exact-sample-center',0),('off-center-control',1/1024)]:
 x=.0625+epsilon;y=.0625+epsilon;xml=f'<ofd:Page xmlns:ofd="{uri}"><ofd:Area><ofd:PhysicalBox>0 0 4 4</ofd:PhysicalBox></ofd:Area><ofd:Content><ofd:Layer ID="2"><ofd:PathObject ID="3" Boundary="0 0 4 4" Stroke="false" Fill="true"><ofd:FillColor Value="0 0 0"/><ofd:AbbreviatedData>M {x} {y} L {x+1} {y} L {x+1} {y+2} L {x} {y+2} C</ofd:AbbreviatedData></ofd:PathObject></ofd:Layer></ofd:Content></ofd:Page>'
 parts={'OFD.xml':f'<ofd:OFD xmlns:ofd="{uri}" Version="1.2" DocType="OFD"><ofd:DocBody><ofd:DocInfo><ofd:DocID>0123456789abcdef0123456789abcdef</ofd:DocID></ofd:DocInfo><ofd:DocRoot>Doc_0/Document.xml</ofd:DocRoot></ofd:DocBody></ofd:OFD>','Doc_0/Document.xml':f'<ofd:Document xmlns:ofd="{uri}"><ofd:CommonData><ofd:MaxUnitID>3</ofd:MaxUnitID></ofd:CommonData><ofd:Pages><ofd:Page ID="1" BaseLoc="Pages/Page_0/Content.xml"/></ofd:Pages></ofd:Document>','Doc_0/Pages/Page_0/Content.xml':xml};source=w/('tie-'+label+'.ofd')
 with zipfile.ZipFile(source,'w')as z:
  for n,b in parts.items():z.writestr(n,b)
 plan=w/('tie-'+label+'.json');plan.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':90}]}));rot=w/('tie-'+label+'-rotated.ofd');run([cli,'edit-ofd',plan,rot,source]);imgs=[]
 for name,path in[('source',source),('rotated',rot)]:
  out=w/('tie-'+label+'-'+name+'.png');run([cli,'render',path,1,4,4,out]);imgs.append(np.array(Image.open(out).convert('RGB')))
 expected=np.rot90(imgs[0],-1);delta=np.abs(imgs[1].astype(int)-expected.astype(int));records.append({'case':label,'epsilon':epsilon,'allCoordinatesBinaryExact':True,'sourceGray':imgs[0][:,:,0].tolist(),'rotatedGray':imgs[1][:,:,0].tolist(),'independentRotatedSourceGray':expected[:,:,0].tolist(),'byteExact':bool(np.array_equal(imgs[1],expected)),'unequalPixels':int(np.count_nonzero(delta.max(2))),'maxChannel':int(delta.max())})
assert not records[0]['byteExact']and records[1]['byteExact'];report={'scope':'4x4output,8xcenter samples, one black filled rectangle only. Exact binary fraction coordinates; no font, curve, opacity, image or floating irrational scale. Quarter-turn source geometry exact.','records':records,'sourceCodeExplanation':'Scan uses Ceil(min-.5) inclusive first and exclusive last for rows/intersections. At sample-center edges, clockwise quarter-turn swaps which geometric side is inclusive, so finite point-sampled raster need not equal rotated bitmap. Off-boundary control is byteexact. This demonstrates a native boundary classification contributor; does not prove every3TTFpixel exclusively this effect.','originalExtraTTFExactControlStillFailed':True,'productSourceChanged':False};(w/'native-boundary-tie.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
