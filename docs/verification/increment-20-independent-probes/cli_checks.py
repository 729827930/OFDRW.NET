from pathlib import Path
import subprocess,json,os,sys
from PIL import Image
D=Path(__file__).resolve().parent;I=D/'final';W=D/'cli-supported';W.mkdir();empty=W/'empty-path';empty.mkdir();cli=Path(sys.argv[1]).resolve();env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(empty));commands=[]
def run(args,expected=0,native=True):
 c=[str(cli),*map(str,args)]if native else list(map(str,args));p=subprocess.run(c,env=env if native else os.environ,cwd=W,capture_output=True,text=True,timeout=60);commands.append(dict(command=c,exit=p.returncode,expected=expected,stderr=p.stderr));assert p.returncode==expected,(c,p.returncode,p.stderr)
try:
 cases=[('overlay-front',(32.5,44),(84,36,100),400,320),('overlay-behind',(32.5,44),(136,72,120),400,320),('empty-viewport',(30,30),(128,128,128),400,320),('rotate90',(66,45),(160,96,96),320,400),('rotate180',(85,76),(160,96,96),400,320),('rotate270',(34,95),(160,96,96),320,400)]
 pixels=[]
 for name,(wx,wy),rgb,width,height in cases:
  source=I/(name+'.ofd');run(['convert-pdf',source,W/(name+'.pdf'),'--flatten-annotations']);run(['render',source,1,width,height,W/(name+'-native.png')]);x=round((wx-10)*4);y=round((wy-20)*4)
  for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',1,'-singlefile','-png','-scale-to-x',width,'-scale-to-y',height,W/(name+'.pdf'),W/(name+'-'+tool)],native=False)
  for tool in ['native','pdftocairo','pdftoppm']:
   im=Image.open(W/(name+'-'+tool+'.png')).convert('RGB');error=max(abs(c-e)for dx in range(-5,5)for dy in range(-5,5)for c,e in zip(im.getpixel((x+dx,y+dy)),rgb));assert error<=1,(name,tool,rgb,error);pixels.append(dict(case=name,tool=tool,pixels=100,expectedRGB=rgb,maxChannelError=error))
 plan=W/'without-consent.json';plan.write_text(json.dumps({'operations':[{'action':'overlay','page':1,'source':1,'sourcePage':1,'document':2}]}));run(['edit-ofd',plan,W/'without-consent.ofd',I/'source.ofd'],1);assert not (W/'without-consent.ofd').exists()
 plan=W/'with-consent.json';p=json.loads((W/'without-consent.json').read_text());p['operations'][0]['annotationLayers']=True;plan.write_text(json.dumps(p));run(['edit-ofd',plan,W/'with-consent.ofd',I/'source.ofd']);run(['inspect-annots',W/'with-consent.ofd']);run(['convert-pdf',I/'overlay-front.ofd',W/'no-consent.pdf'],1);assert not (W/'no-consent.pdf').exists()
 out={'passed':True,'analyticPixels':pixels,'commands':commands,'explicitLayerConsentRequired':True,'explicitStaticFlattenRequired':True,'independentRGBOracle':'Source-over rounded byte alpha64, two-tier body/annotation order; selected constant-color interiors only, not general glyph/edge equivalence.'}
except BaseException as e:out={'passed':False,'failure':repr(e),'commands':commands};raise
finally:(D/'cli-checks.json').write_text(json.dumps(out,indent=2)+'\n')
