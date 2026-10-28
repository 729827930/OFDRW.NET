#!/usr/bin/env python3
"""Reproduce rendering limits without changing any original reference, coordinate or gate.
Exit1 while original visual failures persist. diagnosticChecksPassed is a separate result.
"""
import argparse,hashlib,importlib.metadata,json,os,pathlib,platform,shutil,subprocess,sys,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageChops
from pypdf import PdfReader
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent/'reference'))
from render_alpha_pdf import write_controls
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','retained-dir','work-dir']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'PATH':str(empty),'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'LANG':'C.UTF-8'};report={'checks':[],'platform':platform.platform(),'runtimeScope':'BCL product; Python/Poppler independent tests only','windowsTested':False,'macosTested':False,'guiTested':False,'referenceOrPaintCoordinatesChanged':False,'visualTolerance':1};q='{http://www.ofdspec.org/2016}'
sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
def run(args,native=True,expected=0):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
load=lambda f:Image.open(f).convert('RGB')
def difference(a,b):
 assert a.size==b.size;d=ImageChops.difference(a,b);data=d.get_flattened_data();return {'maxChannelError':max(v[1]for v in d.getextrema()),'pixelsOver1':sum(any(c>1 for c in rgb)for rgb in data),'byteExact':a.tobytes()==b.tobytes()}
def overlay_body(im):
 result=Image.new('RGB',im.size);result.putdata([tuple((c*160+b*95+127)//255 for c,b in zip([240,100,20],rgb))for rgb in im.get_flattened_data()]);return result
try:
 report['testTools']={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']};report['toolVersionQueries']={}
 for tool in ['pdftocairo','pdftoppm']:
  version=subprocess.run(['/usr/bin/'+tool,'-v'],capture_output=True,text=True,timeout=10);assert version.returncode==0;report['toolVersionQueries'][tool]=(version.stdout+version.stderr).strip().splitlines()[0]
 # Actual published apphost; existing output protection and no-font OFD/PDF are real files.
 assets=pathlib.Path(a.test_assets).resolve();product={}
 for mode in ['body','plain','clip']:
  shutil.copyfile(assets/f'render-alpha-{mode}.ofd',work/(mode+'.ofd'));run(['convert-pdf',mode+'.ofd',mode+'.pdf']);assert(work/(mode+'.pdf')).read_bytes()==(assets/f'render-alpha-{mode}.pdf').read_bytes();run(['render',mode+'.ofd',1,320,320,mode+'-native.png']);product[mode]={}
  for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',800,mode+'.pdf',mode+'-'+tool],False)
 assert load(work/'plain-native.png').tobytes()==load(work/'clip-native.png').tobytes()
 for mode in ['plain','clip']:
  for tool in ['pdftocairo','pdftoppm']:product[mode][tool]=difference(load(work/(mode+'-'+tool+'.png')),overlay_body(load(work/('body-'+tool+'.png'))))
 report['productMinimalNoFont']=product;assert product['plain']['pdftocairo']['maxChannelError']==2 and product['plain']['pdftocairo']['pixelsOver1']>0;assert product['clip']['pdftocairo']['maxChannelError']==2;assert all(product[m]['pdftoppm']['maxChannelError']<=1 for m in ['plain','clip'])
 # Independent PDF constructor has no call to the product, no OFD parsing, no font/image/CTM/clip requirement.
 independent=work/'independent-pdf';independent.mkdir();write_controls(independent)
 for mode in ['body','plain','soft','hard','outside-group','inside-group']:
  for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',800,independent/(mode+'.pdf'),independent/(mode+'-'+tool)],False)
 independentMetrics={}
 for mode in ['plain','soft','hard','outside-group','inside-group']:
  for tool in ['pdftocairo','pdftoppm']:independentMetrics[mode+'-'+tool]=difference(load(independent/(mode+'-'+tool+'.png')),overlay_body(load(independent/('body-'+tool+'.png'))))
 assert independentMetrics['plain-pdftocairo']['maxChannelError']==2 and independentMetrics['plain-pdftocairo']['pixelsOver1']>0;assert independentMetrics['soft-pdftocairo']==independentMetrics['plain-pdftocairo']==independentMetrics['hard-pdftocairo'];assert independentMetrics['outside-group-pdftocairo']['maxChannelError']<=1;assert all(independentMetrics[m+'-pdftoppm']['maxChannelError']<=1 for m in ['plain','soft','hard','outside-group','inside-group']);report['independentlyAuthoredPdf']=independentMetrics
 # Same frozen increment20 body control, same source note geometry/color/alpha, same <=1 gate.
 retained=pathlib.Path(a.retained_dir).resolve();source=root/'samples/documents/annotation-composition/edited.ofd';oldpdf=root/'samples/documents/annotation-composition/edited.pdf';frozen=[retained/'composed-body-1-pdftocairo.png',retained/'composed-body-1-pdftoppm.png',source,oldpdf];before={str(f):sha(f)for f in frozen};run(['convert-pdf',source,'user.pdf','--flatten-annotations']);assert(work/'user.pdf').read_bytes()==oldpdf.read_bytes();assert len(PdfReader(work/'user.pdf',strict=True).pages)==2
 with zipfile.ZipFile(source)as z:notes=ET.fromstring(z.read('Doc_0/Annots/Page_0/Annotations.xml'))
 report['frozenUserSample']={}
 for tool in ['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-png','-scale-to-x',640,'-scale-to-y',800,'user.pdf','user-'+tool],False);oracle=load(retained/f'composed-body-1-{tool}.png');px=oracle.load()
  for n in notes:
   app=n.find(q+'Appearance');path=app.find(q+'PathObject');bx,by,bw,bh=map(float,app.get('Boundary').split());fill=path.find(q+'FillColor');color=list(map(int,fill.get('Value').split()));alpha=(int(path.get('Alpha','255'))*int(fill.get('Alpha','255'))+127)//255;values=[float(v)for v in path.find(q+'Clips/'+q+'Clip/'+q+'Area/'+q+'Path/'+q+'AbbreviatedData').text.split()if v not in ['M','S','L','C']];left=max(bx,bx+values[0],0);top=max(by,by+values[1],0);right=min(bx+bw,bx+values[2],80);bottom=min(by+bh,by+values[5],100)
   for y in range(round(top*8),round(bottom*8)):
    for x in range(round(left*8),round(right*8)):px[x,y]=tuple((c*alpha+b*(255-alpha)+127)//255 for c,b in zip(color,px[x,y]))
  oracle.save(work/('frozen-original-oracle-'+tool+'.png'));report['frozenUserSample'][tool]=difference(load(work/('user-'+tool+'.png')),oracle)
 assert report['frozenUserSample']['pdftocairo']['maxChannelError']==2 and report['frozenUserSample']['pdftocairo']['pixelsOver1']==7;assert report['frozenUserSample']['pdftoppm']['maxChannelError']<=1;assert all(sha(pathlib.Path(f))==h for f,h in before.items());report['frozenInputHashes']=before
 run(['convert-pdf','plain.ofd','plain.pdf'],expected=1);(work/'invalid.ofd').write_bytes(b'owned nonzip sentinel');run(['convert-pdf','invalid.ofd','invalid.pdf'],expected=1);assert not(work/'invalid.pdf').exists();report['diagnosticChecksPassed']=True;report['acceptedProductFix']=False;report['visualAcceptancePassed']=False;report['passed']=False
except Exception as e:report['diagnosticChecksPassed']=False;report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report.get(k)for k in ['diagnosticChecksPassed','visualAcceptancePassed','passed','failure']}))
raise SystemExit(1)
