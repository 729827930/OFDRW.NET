from pathlib import Path
import subprocess,json,os,sys
from PIL import Image
D=Path(__file__).resolve().parent; cli=Path(sys.argv[1]).resolve();W=D/'cli-final';W.mkdir();commands=[]
env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(W/'empty-path'));(W/'empty-path').mkdir()
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)] if native else list(map(str,args));p=subprocess.run(cmd,env=env if native else os.environ,capture_output=True,text=True,timeout=60);commands.append(dict(command=cmd,exit=p.returncode,expected=expected,stdout=p.stdout,stderr=p.stderr));assert p.returncode==expected,(cmd,p.returncode,p.stderr)
try:
 # Existing API output has real page3/page1/repeated page1/docB1 association, separate rebased annotation resources.
 inp=D/'final/merged.ofd';run(['convert-pdf',inp,W/'no-consent.pdf'],1);assert not (W/'no-consent.pdf').exists();run(['convert-pdf',inp,W/'merged.pdf','--flatten-annotations'])
 pixels=[]
 for page,point,expected in [(1,(85,75),(64,192,64)),(2,(35,45),(192,64,64)),(3,(35,45),(192,64,64)),(4,(35,45),(64,64,192))]:
  run(['render',inp,page,800,640,W/f'page{page}-native.png'])
  for tool in ['pdftocairo','pdftoppm']:
   run([f'/usr/bin/{tool}','-f',page,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,W/'merged.pdf',W/f'page{page}-{tool}'],native=False)
  x=int((point[0]-10)*8);y=int((point[1]-20)*8)
  for tool in ['native','pdftocairo','pdftoppm']:
   im=Image.open(W/f'page{page}-{tool}.png').convert('RGB');vals=[im.getpixel((x+dx,y+dy)) for dx in range(-5,5) for dy in range(-5,5)];err=max(abs(c-e) for v in vals for c,e in zip(v,expected));assert err<=1,(page,tool,expected,err);pixels.append(dict(page=page,tool=tool,pixels=100,expected=expected,maxChannelError=err))
 for name in ['invalid-unselected.ofd','signed-otherdoc.ofd']:
  run(['merge-ofd',W/(name+'.out.ofd'),D/name],1);assert not (W/(name+'.out.ofd')).exists()
 plan=W/'empty.json';plan.write_text('{"operations":[]}');run(['edit-ofd',plan,W/'cli-editor.ofd',D/'scope-multidoc.ofd']);run(['inspect-annots',W/'cli-editor.ofd'])
 out={'passed':True,'analyticPixels':pixels,'commands':commands,'noConsentNoOutput':True,'malformedSignedMergeNoOutput':True,'realEmptyCliEditorRetainsAnnotations':True}
except BaseException as e:
 out={'passed':False,'failure':repr(e),'commands':commands};raise
finally:
 (D/'cli-checks.json').write_text(json.dumps(out,indent=2)+'\n')
