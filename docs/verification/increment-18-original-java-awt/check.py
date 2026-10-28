from pathlib import Path
import subprocess,json,os
from PIL import Image,ImageDraw,ImageChops
w=Path(__file__).resolve().parent;cp=(w/'classpath.txt').read_text().strip();checks=[];cmd=['java','-Duser.home='+str(w/'home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',cp,'-d',str(w/'classes'),str(w/'OriginalAwt.java')];r=subprocess.run(cmd,capture_output=True,text=True,timeout=60);(w/'adapter-verified-build.log').write_text(r.stdout+r.stderr);assert r.returncode==0,r.stderr
env=dict(os.environ,XDG_CACHE_HOME=str(w/'cache'));(w/'cache').mkdir(exist_ok=True)
for name in ['source','edited']:
 cmd=['java','-Duser.home='+str(w/'home'),'-Djava.awt.headless=true','-Djava.io.tmpdir='+str(w/'tmp'),'-cp',cp,'OriginalAwt',str(w.parent/'final-annotations'/f'{name}.ofd'),str(w/(name+'-verified'))];r=subprocess.run(cmd,env=env,capture_output=True,text=True,timeout=120);(w/(name+'-verified-render.log')).write_text(r.stdout+r.stderr);checks.append({'command':cmd,'exitCode':r.returncode,'stdout':r.stdout,'stderr':r.stderr});assert r.returncode==0 and'FONT\tembedded=true\tsimilar=false\tsimulated=false\tCJK4=true'in r.stdout,(r.stdout,r.stderr)
ops=json.loads((w.parent/'final-annotations/edited.json').read_text())['Operations'];pixels={}
for page in[1,2]:
 origin=(0,0)if page==1 else(20,30);source=Image.open(w/f'source-verified-{page}.png').convert('RGBA');expected=source.copy();mask=Image.new('1',source.size,0)
 for op in[x for x in ops if x['Page']==page]:
  x,y,ww,hh=op['Boundary'];left,top,width,height=map(lambda v:round(v*8),[x-origin[0],y-origin[1],ww,hh]);layer=Image.new('RGBA',source.size,(0,0,0,0));ImageDraw.Draw(layer).rectangle([left,top,left+width-1,top+height-1],fill=tuple(op['Color']));expected=Image.alpha_composite(expected,layer);ImageDraw.Draw(mask).rectangle([left-1,top-1,left+width,top+height],fill=1)
 actual=Image.open(w/f'edited-verified-{page}.png').convert('RGB');expected=expected.convert('RGB');expected.save(w/f'oracle-{page}.png');maximum=0
 for op in[x for x in ops if x['Page']==page]:
  x,y,ww,hh=op['Boundary'];roi=(round((x-origin[0])*8)+1,round((y-origin[1])*8)+1,round((x-origin[0]+ww)*8)-1,round((y-origin[1]+hh)*8)-1);diff=ImageChops.difference(actual.crop(roi),expected.crop(roi));maximum=max(maximum,max(v[1]for v in diff.getextrema()))
 actualChange=ImageChops.difference(actual,source.convert('RGB')).convert('L').point(lambda x:255 if x else 0);outside=ImageChops.multiply(actualChange,mask.convert('L').point(lambda x:0 if x else 255));outsideCount=sum(x>0 for x in outside.get_flattened_data());pixels[str(page)]={'interiorMaximumChannelError':maximum,'maximumAllowed':1,'changedPixelsOutsideExpectedRectangleNeighborhood':outsideCount,'scope':'independent Pillow source-over on actual originalJava source control, world-to-page origin and annotation drawing order; one boundary pixel excluded'}
 assert maximum<=1 and outsideCount==0,pixels
report={'passed':True,'pinnedCommit':'cfff87a210109080fbdf2bdf4025da5c3a70d3a3','actualUnmodifiedCanvasImageMakerAndAWTMaker':True,'renderedSourceAndAnnotatedTwoPages':True,'embeddedOriginalOflCjkNoFallback':True,'bodyOutsideAnnotationNeighborhoodByteExact':True,'checks':checks,'annotationPixels':pixels,'windowsTested':False,'fullJavaBodyVisualParityClaimed':False,'productUsesJava':False,'newRuntimeDependencies':False,'gnuFullLicenseTextFetch':'proxy403; no retry; exact published POM/source headers read, no binaries redistributed'};(w/'acceptance.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({'passed':True,'pixels':pixels}))
