# Reviewer-authored anchor controls; repository MIT license, same audited OFL font.
from pathlib import Path
import json,zipfile,xml.etree.ElementTree as E,io
from fontTools.ttLib import TTFont
w=Path(__file__).resolve().parent;repo=w.parents[2];q='{http://www.ofdspec.org/2016}'
with zipfile.ZipFile(repo/'artifacts/local-increment-17/packaged/assets/multicode-source.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(parts['Doc_0/Document.xml']);ps=doc.find(q+'Pages');ps.remove(list(ps)[1]);parts['Doc_0/Document.xml']=E.tostring(doc);name='Doc_0/Pages/Page_0/Content.xml';page=E.fromstring(parts[name]);text=next(e for e in page.iter(q+'TextObject')if e.attrib['ID']=='8');text.attrib.update(HScale='1.2',CTM='.95 .05 .08 .95 1 0')
for old in list(text):text.remove(old)
positions=[(2,9),(None,None),(35,None),(None,21),(6,33),(None,None),(45,None)];replacement=['W.','NET','','A A','','中文','RW'];tt=TTFont(io.BytesIO(parts['Doc_0/Res/font-1.otf']));cmap=tt.getBestCmap();metrics=[]
for i,((x,y),value)in enumerate(zip(positions,replacement)):
 attrs={}
 if x is not None:attrs['X']=str(x)
 if y is not None:attrs['Y']=str(y)
 attrs['DeltaX']='999';E.SubElement(text,q+'TextCode',attrs).text='中文';text.append(E.Comment('owned-anchor-marker-'+str(i)))
 if i==1:E.SubElement(text,q+'FillColor',{'Value':'0 0 0','Alpha':'255'})
 metrics.append([tt['hmtx'][cmap[ord(ch)]][0]*6/tt['head'].unitsPerEm*1.2 for ch in value])
parts[name]=E.tostring(page)
def write(path,ps):
 with zipfile.ZipFile(w/path,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in ps.items():z.writestr(n,b)
write('anchors-source.ofd',parts);ref=dict(parts);p=E.fromstring(ref[name]);t=next(e for e in p.iter(q+'TextObject')if e.attrib['ID']=='8')
for c,value,adv in zip(t.findall(q+'TextCode'),replacement,metrics):
 c.text=value;c.attrib.pop('DeltaX',None)
 if len(adv)>1:c.attrib['DeltaX']=' '.join(format(v,'.17g')for v in adv[:-1])
ref[name]=E.tostring(p);write('anchors-reference.ofd',ref)
(w/'anchor-expectations.json').write_text(json.dumps({'positions':positions,'replacement':replacement,'advances':metrics,'sourceCTM':[.95,.05,.08,.95,1,0],'horizontalScale':1.2,'size':6,'targetID':8,'fontUPM':tt['head'].unitsPerEm},ensure_ascii=False,indent=2)+'\n');print('Own7code anchor fixture ready')
