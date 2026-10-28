from pathlib import Path
import zipfile,xml.etree.ElementTree as E,hashlib,json
R=Path('/workspace/OFDRW.NET');D=Path(__file__).resolve().parent;N='http://www.ofdspec.org/2016';Q='{'+N+'}';E.register_namespace('ofd',N)
with zipfile.ZipFile(R/'artifacts/local-increment-19/independent/scope-multidoc.ofd')as z:p={n:z.read(n)for n in z.namelist()}
def serialize(x):return E.tostring(x,encoding='utf-8',xml_declaration=True)
def clip(path,local):
 for c in path.findall(Q+'Clips'):path.remove(c)
 x,y,w,h=local;c=E.SubElement(path,Q+'Clips',TransFlag='false');g=E.SubElement(c,Q+'Clip');a=E.SubElement(g,Q+'Area');cp=E.SubElement(a,Q+'Path',Stroke='false',Fill='true');E.SubElement(cp,Q+'AbbreviatedData').text=f'M {x} {y} L {x+w} {y} L {x+w} {y+h} L {x} {y+h} C'
for name in ['A','B']:
 for k in [name+'/Annots/P1.xml',name+'/Annots/P3.xml']:
  root=E.fromstring(p[k])
  for a in root:
   a.set('LastModDate','2020-2-3')
   a.find(Q+'Remark').text=name+'-'+a.find(Q+'Remark').text
   path=a.find(Q+'Appearance').find(Q+'PathObject');path.find(Q+'FillColor').set('Alpha','128')
   if k.endswith('P1.xml')and a.get('ID')=='200':clip(path,(5,5,10,8))
  p[k]=serialize(root)
# B source application clips its own annotation and body before overlay.
r=E.fromstring(p['B/Document.xml']);r.find(Q+'CommonData').find(Q+'PageArea').find(Q+'ApplicationBox').text='15 25 20 25';p['B/Document.xml']=serialize(r)
for j in [1,2,3]:
 r=E.fromstring(p[f'B/P{j}.xml']);r.find('.//'+Q+'FillColor').set('Value','16384');p[f'B/P{j}.xml']=serialize(r)
def save(name,parts):
 with zipfile.ZipFile(D/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in sorted(parts.items()):z.writestr(n,b)
save('source.ofd',p)
empty=dict(p);r=E.fromstring(empty['B/Document.xml']);r.find(Q+'CommonData').find(Q+'PageArea').find(Q+'ApplicationBox').text='200 200 10 10';empty['B/Document.xml']=serialize(r);r=E.fromstring(empty['B/Annots/P1.xml']);a=r[0];a.find(Q+'Appearance').set('Boundary','205 205 30 20');path=a.find(Q+'Appearance').find(Q+'PathObject');path.remove(path.find(Q+'Clips'));empty['B/Annots/P1.xml']=serialize(r);save('empty-source.ofd',empty)
none=dict(p)
for name in ['A','B']:
 r=E.fromstring(none[name+'/Document.xml']);r.remove(r.find(Q+'Annotations'));none[name+'/Document.xml']=serialize(r)
save('unannotated.ofd',none)
(D/'inputs.json').write_text(json.dumps({'owned':True,'newFontsDependenciesOrExternalData':False,'derivedFromOwned19Source':True,'sourcePartsSHA256':{n:hashlib.sha256(b).hexdigest()for n,b in p.items()}},indent=2)+'\n')
