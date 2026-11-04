#!/usr/bin/env python3
"""Published navigable overlays; independent raw destinations, PDF and same-backend paint."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
host=a.assets/'overlay-navigation-host.ofd';donor=a.assets/'overlay-navigation-donor.ofd'
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def plan(name,operations):
 f=w/(name+'.json');f.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=operations),ensure_ascii=False,indent=2)+'\n');return f
def document(path):
 with zipfile.ZipFile(path)as z:return E.fromstring(z.read('Doc_0/Document.xml'))
def raw_nav(path,rotated=False,host_page=0,end_page=1):
 d=document(path);pages=d.find(q+'Pages');ids=[v.attrib['ID']for v in pages];bs=d.find(q+'Bookmarks');assert[el.attrib['Name']for el in bs]==['开始','横向','纵向','范围','结束'];values={}
 for el in bs:
  dest=el.find(q+'Dest');values[el.attrib['Name']]=(dest.attrib['Type'],dest.attrib['PageID'],{c.tag.split('}')[-1]:F(c.text)for c in dest})
 expected={'开始':('XYZ',ids[host_page],dict(Left=F(70 if rotated else 30),Top=F(40),Zoom=F(5,4))),'横向':('FitV'if rotated else'FitH',ids[host_page],{'Left'if rotated else'Top':F(60 if rotated else 50)}),'纵向':('FitH'if rotated else'FitV',ids[host_page],{'Top'if rotated else'Left':F(50 if rotated else 40)}),'范围':('FitR',ids[host_page],dict(zip(['Left','Top','Right','Bottom'],map(F,[50,30,80,60]if rotated else[20,30,50,60])))),'结束':('Fit',ids[end_page],{})}
 assert values==expected,(path,values,expected);outline=d.find(q+'Outlines/'+q+'OutlineElem');assert outline.attrib['Title']=='目录'and outline.attrib['Expanded']=='false';children=outline.findall(q+'OutlineElem');assert children[0].find('.//'+q+'Bookmark').attrib['Name']=='开始';rect=children[1].find('.//'+q+'Dest');assert rect.attrib['PageID']==ids[host_page]and{v.tag.split('}')[-1]:F(v.text)for v in rect}==expected['范围'][2];return ids
def near(x,y):assert abs(float(x)-float(y))<1e-10,(x,y)
def pdf_nav(path,rotated=False,count=2,host_page=0,end_page=1):
 d=PdfReader(path,strict=True);assert len(d.pages)==count;ns=d.named_destinations;assert set(ns)=={'开始','横向','纵向','范围','结束'};factor=F(360,127)
 expected={'开始':('/XYZ',host_page,dict(Left=60 if rotated else 20,Top=80 if rotated else 60,Zoom=F(5,4))),'横向':('/FitV'if rotated else'/FitH',host_page,{'Left'if rotated else'Top':50}),'纵向':('/FitH'if rotated else'/FitV',host_page,{'Top'if rotated else'Left':70 if rotated else 30}),'范围':('/FitR',host_page,dict(zip(['Left','Bottom','Right','Top'],[40,60,70,90]if rotated else[10,40,40,70]))),'结束':('/Fit',end_page,{})}
 for name,(kind,page,fields)in expected.items():
  item=ns[name];assert item['/Type']==kind and d.get_destination_page_number(item)==page,(name,item)
  for key,value in fields.items():near(item['/'+key],value if key=='Zoom'else value*factor)
 outline=d.trailer['/Root']['/Outlines']['/First'];assert outline['/Title']=='目录'and outline['/Count']==-2;assert len(d.outline[1])==2;return d
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;ds=[abs(x-y)for x,y in zip(aa.convert('RGB').tobytes(),bb.convert('RGB').tobytes())];v=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);r['pairs'].append(v);assert not any(ds),v
try:
 overlay=dict(action='overlay',page=1,source=2,sourcePage=1,dx=10,dy=20)
 for name,behind in [('front',False),('behind',True)]:
  op=dict(overlay,behind=behind);run(['edit-ofd',plan(name,[op]),w/(name+'.ofd'),host,donor]);raw_nav(w/(name+'.ofd'));run(['edit-ofd',plan(name+'-clear',[dict(action='clear-navigation'),op]),w/(name+'-clear.ofd'),host,donor]);assert document(w/(name+'-clear.ofd')).find(q+'Bookmarks')is None
  for suffix in ['', '-clear']:
   run(['convert-pdf',w/(name+suffix+'.ofd'),w/(name+suffix+'.pdf')]);run(['render',w/(name+suffix+'.ofd'),1,200,160,w/(name+suffix+'.png')]);cmd=['pdftocairo','-png','-singlefile','-f','1','-l','1','-scale-to-x','200','-scale-to-y','160',str(w/(name+suffix+'.pdf')),str(w/(name+suffix+'-cairo'))];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
  pdf_nav(w/(name+'.pdf'));pair(w/(name+'.png'),w/(name+'-clear.png'),name+' Native navigation/body control');pair(w/(name+'-cairo.png'),w/(name+'-clear-cairo.png'),name+' Cairo navigation/body control')
  texts=[''.join((p.extract_text()or'').split())for p in PdfReader(w/(name+'.pdf')).pages];assert texts==(['中文测试中文表单','中文测试']if behind else['中文表单中文测试','中文测试']);r[name+'Unicode']=texts
 transformed=[dict(overlay,behind=True),dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=1),dict(action='reorder',pages=[2,3,1])];run(['edit-ofd',plan('transformed',transformed),w/'transformed.ofd',host,donor]);raw_nav(w/'transformed.ofd',True);run(['convert-pdf',w/'transformed.ofd',w/'transformed.pdf']);pdf_nav(w/'transformed.pdf',True,3)
 run(['merge-ofd',w/'merged.ofd',w/'front.ofd',donor]);raw_nav(w/'merged.ofd');run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf_nav(w/'merged.pdf',count=3)
 data=a.assets/'overlay-navigation-data.ofd';raw_nav(data,True);run(['convert-pdf',data,w/'data.pdf','--flatten-annotations','--embed-attachments']);d=pdf_nav(w/'data.pdf',True);payloads=[v for values in d.attachments.values()for v in values];assert payloads==[b'owned payload'];links=d.pages[1].get('/Annots');assert len(links)==1;annotation=links[0].get_object();dest=annotation['/Dest']if'/Dest'in annotation else annotation['/A']['/D'];assert dest[1]=='/XYZ';near(dest[2],60*F(360,127));near(dest[3],80*F(360,127));r['attachmentAndUntouchedPageLinkIndependentPDF']=True
 # Different body alias of the same navigation source must still be rejected.
 alias=w/'alias.ofd'
 with zipfile.ZipFile(host)as z,zipfile.ZipFile(alias,'x',zipfile.ZIP_DEFLATED)as out:
  for n in z.namelist():
   raw=z.read(n)
   if n=='OFD.xml':
    x=E.fromstring(raw);first=x.find(q+'DocBody');second=copy.deepcopy(first);second.find(q+'DocInfo/'+q+'DocID').text='alias-nav';x.append(second);raw=E.tostring(x,encoding='utf-8')
   out.writestr(n,raw)
 for name,ops,inputs,needle in [('donor-nav',[overlay],[host,host],'Overlay source document navigation'),('alias-nav',[dict(overlay,document=2)],[host,alias],'Overlay source document navigation'),('missing-target',[overlay,dict(action='remove',pages=[2])],[host,donor],'target page'),('outside-target',[overlay,dict(action='crop',page=1,box=[40,50,30,30])],[host,donor],'outside')]:
  f=plan('bad-'+name,ops);target=w/('refused-'+name+'.ofd');v=run(['edit-ofd',f,target,*inputs],1);assert needle.lower()in v.stderr.lower()and not target.exists();target.write_bytes(b'preserved-target');run(['edit-ofd',f,target,*inputs],1);assert target.read_bytes()==b'preserved-target'
 assert not list((w/'clean').iterdir());r.update(functionalPassed=True,independentRawDestinationAndPDFCoordinates=True,sourcePages=2,transformedPages=3,mergedPages=3,scope='Host document bookmarks/outlines with navigation-free donors only; donor document navigation and mixed-page links still refuse. Geometry/PDF destinations verified, not GUI click or universal overlay compatibility.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=r['functionalPassed'],calls=len(r['calls']),pixelPairs=len(r['pairs']))))
