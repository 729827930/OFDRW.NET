# Owned font-free cache/clip/CTM/hull fixture; repository MIT.
from pathlib import Path
import zipfile,json
D=Path(__file__).resolve().parent;N='http://www.ofdspec.org/2016';path='M -10 0 L 10 0 L 10 20 L -10 20 C'
objects=[];oracle=[]
def add(i,name,box,rgb,alpha=255,fillalpha=255,ctm='1 0 0 1 10 0',clip=None,fill=True,stroke=False,data=path,probe=None):
 attrs=f'ID="{i}" Boundary="{box}" CTM="{ctm}" Fill="{str(fill).lower()}" Stroke="{str(stroke).lower()}" Alpha="{alpha}" LineWidth="1"';c=''
 if clip:
  x,y,w,h=clip;c=f'<ofd:Clips TransFlag="false"><ofd:Clip><ofd:Area><ofd:Path Fill="true" Stroke="false"><ofd:AbbreviatedData>M {x} {y} L {x+w} {y} L {x+w} {y+h} L {x} {y+h} C</ofd:AbbreviatedData></ofd:Path></ofd:Area></ofd:Clip></ofd:Clips>'
 objects.append(f'<ofd:PathObject {attrs}><ofd:FillColor Value="{" ".join(map(str,rgb))}" Alpha="{fillalpha}"/><ofd:StrokeColor Value="0 0 0"/><ofd:AbbreviatedData>{data}</ofd:AbbreviatedData>{c}</ofd:PathObject>')
 if probe:oracle.append(dict(name=name,point=probe,color=rgb,effectiveAlpha=(alpha*fillalpha+127)//255))
add(3,'red','10 10 20 20',(240,20,60),128,probe=(20,20));add(4,'blue','40 10 20 20',(20,100,220),191,probe=(50,20));add(5,'green-rotated-left-clip','10 40 20 20',(20,180,40),96,ctm='0 1 -1 0 20 10',clip=(0,0,10,20),probe=(15,50));add(6,'dual-alpha-right-clip','40 40 20 20',(200,50,10),128,128,clip=(10,0,10,20),probe=(55,50));add(7,'opaque-excluded','70 40 20 20',(10,20,30),probe=(80,50));add(8,'transparent-excluded','70 70 20 20',(200,0,0),0,probe=(80,80));add(9,'stroke-excluded','10 70 20 20',(100,0,0),128,fill=False,stroke=True);add(10,'mixed-excluded','40 70 20 20',(0,0,100),128,stroke=True,probe=(50,80));add(11,'quadratic-control-hull','70 10 20 20',(0,160,160),80,ctm='1 0 0 1 20 0',data='M -10 0 Q -20 10 -10 20 L 10 20 Q 20 10 10 0 C',probe=(85,20))
parts={'OFD.xml':f'<ofd:OFD xmlns:ofd="{N}" Version="1.2" DocType="OFD"><ofd:DocBody><ofd:DocInfo><ofd:DocID>0123456789abcdef0123456789abcdef</ofd:DocID><ofd:Title>Owned path group state and control hull</ofd:Title></ofd:DocInfo><ofd:DocRoot>Doc_0/Document.xml</ofd:DocRoot></ofd:DocBody></ofd:OFD>','Doc_0/Document.xml':f'<ofd:Document xmlns:ofd="{N}"><ofd:CommonData><ofd:MaxUnitID>11</ofd:MaxUnitID><ofd:PageArea><ofd:PhysicalBox>0 0 100 100</ofd:PhysicalBox></ofd:PageArea></ofd:CommonData><ofd:Pages><ofd:Page ID="1" BaseLoc="Page.xml"/></ofd:Pages></ofd:Document>','Doc_0/Page.xml':f'<ofd:Page xmlns:ofd="{N}"><ofd:Content><ofd:Layer ID="2">'+''.join(objects)+'</ofd:Layer></ofd:Content></ofd:Page>'}
with zipfile.ZipFile(D/'group-controls.ofd','w',zipfile.ZIP_DEFLATED)as z:
 for n,v in parts.items():z.writestr(n,v)
(D/'group-oracle.json').write_text(json.dumps({'background':[255,255,255],'objects':oracle,'clipWhitePoints':[(25,50),(45,50)],'expectedRectFormBBox':[-10,0,10,20],'expectedCubicControlHullBBox':[-16.666666666666668,0,16.666666666666668,20],'note':'Q controls convert to cubic hull; no object Boundary clipping inside Form. Expected cache2geometryForms, rect shared4uses plus curve1; opaque/zero/stroke/mixed excluded.'},indent=2)+'\n')
