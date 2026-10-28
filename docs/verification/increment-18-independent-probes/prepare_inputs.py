# Reviewer-owned annotation/resource-scope fixture, repository MIT and existing OFL.
from pathlib import Path
import zipfile,xml.etree.ElementTree as E,json
w=Path(__file__).resolve().parent;repo=w.parents[2];q='{http://www.ofdspec.org/2016}'
with zipfile.ZipFile(w/'source.ofd')as z:data={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(data['Doc_0/Document.xml']);c=doc.find(q+'CommonData');c.find(q+'MaxUnitID').text='1';area=c.find(q+'PageArea');area.clear()
for name,value in[('PhysicalBox','10 20 100 80'),('ApplicationBox','15 25 90 70'),('ContentBox','16 26 88 68'),('BleedBox','11 21 98 78')]:E.SubElement(area,q+name).text=value
E.SubElement(c,q+'DefaultCS').text='6001';data['Doc_0/Document.xml']=E.tostring(doc)
r=E.fromstring(data['Doc_0/DocumentRes.xml']);spaces=E.SubElement(r,q+'ColorSpaces')
for id,type,bits in[('6001','GRAY','16'),('6002','RGB','8'),('6003','RGB','8')]:E.SubElement(spaces,q+'ColorSpace',{'ID':id,'Type':type,'BitsPerComponent':bits})
media=r.find(q+'MultiMedias/'+q+'MultiMedia/'+q+'MediaFile');old='Doc_0/Res/'+media.text;media.text='image-owned.xml';data['Doc_0/Res/image-owned.xml']=data.pop(old);data['Doc_0/DocumentRes.xml']=E.tostring(r)
for name,b in list(data.items()):
 if name.startswith(('Doc_0/Pages/','Doc_0/Templates/'))and name.endswith('.xml'):
  root=E.fromstring(b)
  for e in list(root.iter(q+'FillColor'))+list(root.iter(q+'StrokeColor')):e.attrib['ColorSpace']='6003'
  if name=='Doc_0/Pages/Page_0/Content.xml':root.insert(list(root).index(root.find(q+'Content')),E.Element(q+'PageRes'));root.find(q+'PageRes').text='PageRes.xml'
  data[name]=E.tostring(root)
pres=E.Element(q+'Res');cs=E.SubElement(pres,q+'ColorSpaces')
for id,type,bits in[('6001','RGB','8'),('6002','GRAY','16'),('9000','RGB','8')]:E.SubElement(cs,q+'ColorSpace',{'ID':id,'Type':type,'BitsPerComponent':bits})
data['Doc_0/Pages/Page_0/PageRes.xml']=E.tostring(pres)
data['Doc_0/Annots/OfdrwNet-Annotations.xml']=b'owned reserved index sentinel'
data['Doc_0/Annots/OfdrwNet-RGB.xml']=b'owned reserved resource sentinel'
with zipfile.ZipFile(w/'rich-source.ofd','w',zipfile.ZIP_DEFLATED)as z:
 for name,b in data.items():z.writestr(name,b)
(w/'source-controls.json').write_text(json.dumps({'pagePhysical':[10,20,100,80],'application':[15,25,90,70],'declaredMaxUnitID':1,'observedMaxResource':9000,'docDefaultCS':'GRAY16 id6001','explicitDocRGB8':6002,'pageResource6002Shadow':'GRAY16','bodyRGB8':6003,'binaryImageNamedXml':True},indent=2)+'\n');print('Richscopefixture ready')
