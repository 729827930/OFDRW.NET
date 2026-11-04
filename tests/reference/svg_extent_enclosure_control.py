"""Equivalent-enclosure diagnostic on an owned168 output, not a new reference."""
from pathlib import Path
import argparse,json,xml.etree.ElementTree as E
from PIL import Image
from svg_rasterizer import render
p=argparse.ArgumentParser();p.add_argument('--probe',required=True,type=Path);p.add_argument('--out',required=True,type=Path);a=p.parse_args();a.out.mkdir(exist_ok=False);s='{http://www.w3.org/2000/svg}';E.register_namespace('',s[1:-1]);tree=E.parse(a.probe/'page-1.svg');root=tree.getroot();ids={n.attrib['id']:n for n in root.iter()if'id'in n.attrib};changed=0
for path in root.iter(s+'path'):
 if 'clip-path'not in path.attrib or not path.attrib.get('fill','').startswith('url(#'):continue
 g=ids[path.attrib['fill'][5:-1]]
 if g.tag!=s+'linearGradient':continue
 clip=ids[path.attrib['clip-path'][5:-1]];nodes=list(clip)
 if not nodes:continue
 tokens=nodes[0].attrib['d'].split();assert tokens[0]=='M'and tokens[-1]=='Z'and len(tokens)==13
 points=[tokens[i+1:i+3]for i in [0,3,6,9]]
 # Original fixture coordinates are within0..20, so both enclosures contain
 # all possible fill ink. Preserve each declared axis-plane coordinate.
 if g.attrib['y1']==g.attrib['y2']:
  points[0][1]=points[1][1]='-1000';points[2][1]=points[3][1]='1000'
 else:
  assert g.attrib['x1']==g.attrib['x2'];points[0][0]=points[3][0]='-1000';points[1][0]=points[2][0]='1000'
 nodes[0].set('d','M '+' L '.join(' '.join(v)for v in points)+' Z');changed+=1
assert changed>0;tree.write(a.out/'equivalent.svg',encoding='utf-8',xml_declaration=True);render(a.out/'equivalent.svg',a.out/'equivalent.png');report=dict(changedClips=changed,originalPrimaryGateUnchanged=True,scope='Only perpendicular enclosure changes; original fixture hull is0..20. No claim about unique renderer internals.')
with Image.open(a.out/'equivalent.png')as im:
 actual=im.convert('RGBA').tobytes()
 for name in ['actual','control']:
  with Image.open(a.probe/('source-1-'+name+'.png'))as other:d=[abs(x-y)for x,y in zip(actual,other.convert('RGBA').tobytes())]
  report['vs_'+name]=dict(differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0)
(a.out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
