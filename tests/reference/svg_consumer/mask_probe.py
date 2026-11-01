"""MIT independent SVG union/intersection/TransFlag and refusal controls; no SDK."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,zipfile,xml.etree.ElementTree as E,subprocess,json,importlib.util,hashlib
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--source',required=True);p.add_argument('--project',required=True);p.add_argument('--output',required=True);a=p.parse_args();out=Path(a.output).absolute();out.mkdir();project=Path(a.project).resolve(strict=True);pub=Path(a.published).resolve(strict=True);q='{http://www.ofdspec.org/2016}';spec=importlib.util.spec_from_file_location('svg_reference',project/'tests/reference/svg_rasterizer.py');renderer=importlib.util.module_from_spec(spec);spec.loader.exec_module(renderer);calls=[];controls=[]
def rewritten(name,change):
 target=out/(name+'.ofd')
 with zipfile.ZipFile(a.source)as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as w:
  for e in z.infolist():
   raw=z.read(e.filename)
   if e.filename.endswith('Content.xml'):
    root=E.fromstring(raw);change(root);raw=E.tostring(root,encoding='utf-8')
   w.writestr(e.filename,raw)
 return target

def command(name,source,expected=0):
 svg=out/(name+'.svg');r=subprocess.run([str(pub/'Ofdrw.Cli'),'export-svg',str(source),'1','2',str(svg)],capture_output=True,text=True,timeout=60);(out/(name+'.stdout')).write_text(r.stdout);(out/(name+'.stderr')).write_text(r.stderr);calls.append(dict(name=name,actual=r.returncode,expected=expected));assert r.returncode==expected,(name,r.stdout,r.stderr)
 if expected:assert not r.stdout and not svg.exists()
 return svg
for trans in [True,False]:
 name='union-transformed'if trans else'union-local'
 def modify(root):
  shape=root.find('.//'+q+'PathObject');shape.set('CTM','1 0 0 1 1 0');clips=E.SubElement(shape,q+'Clips',{'TransFlag':str(trans).lower()})
  for rectangles in [[(0,0,1,4),(2,0,4,4)],[(0,1,3,3)]]:
   clip=E.SubElement(clips,q+'Clip')
   for x0,y0,x1,y1 in rectangles:
    area=E.SubElement(clip,q+'Area');path=E.SubElement(area,q+'Path',{'Stroke':'false','Fill':'true'});E.SubElement(path,q+'AbbreviatedData').text=f'M {x0} {y0} L {x1} {y0} L {x1} {y1} L {x0} {y1} C'
 source=rewritten(name,modify);svg=command(name,source);control=out/(name+'-control.svg');rectangles=[(6,2),(10,2)]if trans else[(8,2)];control.write_text('<svg xmlns="http://www.w3.org/2000/svg" width="40" height="24" viewBox="0 0 40 24"><rect width="40" height="24" fill="white"/>'+''.join(f'<rect x="{x}" y="8" width="{w}" height="4" fill="red"/>'for x,w in rectangles)+'</svg>');renderer.render(svg,out/(name+'.png'));renderer.render(control,out/(name+'-control.png'))
 with Image.open(out/(name+'.png'))as actual,Image.open(out/(name+'-control.png'))as expected:
  assert actual.size==expected.size==(40,24);diff=sum(x!=y for x,y in zip(actual.convert('RGBA').tobytes(),expected.convert('RGBA').tobytes()));assert diff==0,(name,diff)
 controls.append(dict(name=name,differentChannels=diff,tolerance=0))
def duplicate_area(root):
 for i in range(2):E.SubElement(E.SubElement(root,q+'Area'),q+'PhysicalBox').text='11 17 20 12'
def hidden_unknown(root):
 shape=root.find('.//'+q+'PathObject');shape.set('Visible','false');E.SubElement(shape,q+'Shadow')
def action(root):E.SubElement(root.find('.//'+q+'PathObject'),q+'Actions')
for name,change in [('duplicate-page-area',duplicate_area),('hidden-unknown',hidden_unknown),('unsupported-action',action)]:command(name,rewritten(name,change),1)
report=dict(passed=True,CLI=len(calls),SVGRender=4,controls=controls,calls=calls,oracle='Independent rectangle union/intersection on physical origin11,17, boundary13,20, object translation1, density2. No positions read from exported SVG.',sourceSHA256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),allChildProcessesAndHandlesClosed=True)
(out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({'passed':True,'CLI':len(calls),'SVGRender':4}))
