"""Additional no-stroke control; never replaces the original168 zero gates."""
from pathlib import Path
import argparse,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from ofd_svg_gradient_control import independent
from svg_rasterizer import render
p=argparse.ArgumentParser()
for n in ['source','published','dotnet-root','work']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work.resolve();w.mkdir(exist_ok=False);q='{http://www.ofdspec.org/2016}';changed=0
with zipfile.ZipFile(a.source)as z,zipfile.ZipFile(w/'no-stroke.ofd','x',zipfile.ZIP_DEFLATED)as out:
 for n in z.namelist():
  raw=z.read(n)
  if n.endswith('.xml'):
   x=E.fromstring(raw);edits=0
   for ob in x.iter(q+'PathObject'):
    if ob.find(q+'FillColor/'+q+'AxialShd')is not None:ob.set('Stroke','false');edits+=1
   if edits:raw=E.tostring(x,encoding='utf-8');changed+=edits
  out.writestr(n,raw)
assert changed>0
cmd=[str(a.published.resolve()/'Ofdrw.Cli'),'export-svg',str(w/'no-stroke.ofd'),'1','2',str(w/'actual.svg')];v=subprocess.run(cmd,env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve())),capture_output=True,text=True);assert v.returncode==0,(v.stdout,v.stderr);independent(w/'no-stroke.ofd',1,w/'control.svg');render(w/'actual.svg',w/'actual.png');render(w/'control.svg',w/'control.png')
with Image.open(w/'actual.png')as x,Image.open(w/'control.png')as y:
 assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())]
r=dict(command=cmd,exit=v.returncode,sourcePathsWithStrokeDisabled=changed,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0,scope='Additional no-stroke source/control only; original1/1/2channel gates remain unchanged')
(w/'report.json').write_text(json.dumps(r,indent=2)+'\n');print(json.dumps(r,indent=2))
