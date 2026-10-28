# SPDX-License-Identifier: MIT. Independent XML -> PDF page/point/tree reference; no GUI/conformance claim.
from pathlib import Path
from fractions import Fraction
import json,zipfile,xml.etree.ElementTree as E,posixpath,subprocess,os
from pypdf import PdfReader
from pypdf.generic import NullObject
from PIL import Image
r=Path('/workspace/OFDRW.NET');ind=r/'artifacts/local-increment-26/independent';inputs=ind/'runtime-final';out=ind/'pdf-oracle';out.mkdir(exist_ok=False);ns={'o':'http://www.ofdspec.org/2016'};checks=[];calls=[];errors=[];k=Fraction(360,127)
def check(name,ok,**details):
 checks.append({'name':name,'passed':bool(ok),**details});assert ok,name
def run(cmd):
 a=subprocess.run(list(map(str,cmd)),cwd=out,capture_output=True,text=True);calls.append({'command':list(map(str,cmd)),'exitCode':a.returncode,'stdout':a.stdout,'stderr':a.stderr});check('exit '+str(cmd[0]),a.returncode==0);return a

def xml_ref(file):
 with zipfile.ZipFile(file)as z:
  dpath=E.fromstring(z.read('OFD.xml')).find('o:DocBody/o:DocRoot',ns).text.lstrip('/');doc=E.fromstring(z.read(dpath));default=doc.find('o:CommonData/o:PageArea',ns);pages={}
  for idx,page in enumerate(doc.find('o:Pages',ns)):
   loc=page.attrib['BaseLoc'];path=posixpath.normpath(loc[1:]if loc.startswith('/')else posixpath.dirname(dpath)+'/'+loc);x=E.fromstring(z.read(path));area=x.find('o:Area',ns);area=area if area is not None else default
   box=next(area.find('o:'+key,ns)for key in ['PhysicalBox','ApplicationBox','ContentBox']if area.find('o:'+key,ns)is not None);pages[page.attrib['ID']]=(idx,[Fraction(v)for v in box.text.split()])
  bs=doc.find('o:Bookmarks',ns);books={b.attrib['Name']:b.find('o:Dest',ns)for b in bs}if bs is not None else{};os=doc.find('o:Outlines',ns);return pages,books,list(os)if os is not None else[]

def visible(nodes):return sum(1+(visible(n.findall('o:OutlineElem',ns))if n.attrib.get('Expanded','true')=='true'else 0)for n in nodes)
try:
 for label in ['source','repeated','rotate-90','rotate-180','rotate-270','duplicate-first','duplicate-moved','crop']:
  pages,books,roots=xml_ref(inputs/(label+'.ofd'));pdf=PdfReader(inputs/(label+'.pdf'),strict=True);catalog=pdf.trailer['/Root'];refs={p.indirect_reference.idnum:i for i,p in enumerate(pdf.pages)};check(label+' single combined names contains both features',set(catalog['/Names'])=={'/Dests','/EmbeddedFiles'});check(label+' no automatic/external actions',all(n not in catalog for n in ['/OpenAction','/AA','/AF']));check(label+' attachments still two logical bytes',len(pdf.attachments)==2)
  def destination(dest,want,tag):
   index,box=pages[want.attrib['PageID']];check(tag+' target actual page reference',dest[0].idnum in refs and refs[dest[0].idnum]==index);kind=want.attrib['Type'];check(tag+' kind',str(dest[1])=='/'+kind)
   if kind=='Fit':check(tag+' Fit arity',len(dest)==2);return
   check(tag+' XYZ arity',len(dest)==5);left=Fraction(want.find('o:Left',ns).text);top=Fraction(want.find('o:Top',ns).text);ex=(left-box[0])*k;ey=(box[1]+box[3]-top)*k;error=max(abs(float(dest[2])-float(ex)),abs(float(dest[3])-float(ey)))/float(k);errors.append(error);check(tag+' rational world point mm',error<1e-11,errorMM=error);z=want.find('o:Zoom',ns)
   if z is None or Fraction(z.text)==0:check(tag+' retain zoom null',isinstance(dest[4],NullObject))
   else:check(tag+' dimensionless zoom',float(dest[4])==float(z.text))
  names=catalog['/Names']['/Dests']['/Names'];actual=[str(names[i])for i in range(0,len(names),2)];encoded=[names[i].get_original_bytes()for i in range(0,len(names),2)];check(label+' encoded name keys sorted',encoded==sorted(encoded));check(label+' Unicode names exact',actual==sorted(books,key=lambda s:b'\xfe\xff'+s.encode('utf-16-be')))
  for i in range(0,len(names),2):destination(names[i+1].get_object()['/D'],books[str(names[i])],label+' named '+str(names[i]))
  root=catalog.raw_get('/Outlines');rootobj=root.get_object();check(label+' root Type and visible count',rootobj['/Type']=='/Outlines' and rootobj['/Count']==visible(roots));seen=set()
  def siblings(first,last,parent,wants,tag):
   current=first;previous=None
   for index,w in enumerate(wants):
    check(tag+' node no cycle'+str(index),current.idnum not in seen);seen.add(current.idnum);n=current.get_object();check(tag+' title'+str(index),str(n['/Title'])==w.attrib['Title']);check(tag+' parent link'+str(index),n.raw_get('/Parent').idnum==parent.idnum)
    if previous is None:check(tag+' first has no Prev'+str(index),'/Prev'not in n)
    else:check(tag+' Prev'+str(index),n.raw_get('/Prev').idnum==previous.idnum)
    go=w.find('o:Actions/o:Action/o:Goto',ns)
    if go is None:check(tag+' targetless container'+str(index),'/Dest'not in n and'/A'not in n)
    else:
     want=go.find('o:Dest',ns)
     if want is None:want=books[go.find('o:Bookmark',ns).attrib['Name']]
     destination(n['/Dest'],want,tag+' outline'+str(index));check(tag+' no action dictionary'+str(index),'/A'not in n)
    children=w.findall('o:OutlineElem',ns)
    if children:
     expected=visible(children)*(1 if w.attrib.get('Expanded','true')=='true'else-1);check(tag+' actual signed visible Count'+str(index),n['/Count']==expected);siblings(n.raw_get('/First'),n.raw_get('/Last'),current,children,tag+'.'+str(index))
    else:check(tag+' leaf has no child/count fields'+str(index),all(key not in n for key in ['/First','/Last','/Count']))
    previous=current
    if index+1==len(wants):check(tag+' last sibling link'+str(index),current.idnum==last.idnum and'/Next'not in n)
    else:check(tag+' next sibling present'+str(index),'/Next'in n);current=n.raw_get('/Next')
  siblings(rootobj.raw_get('/First'),rootobj.raw_get('/Last'),root,roots,label);check(label+' seven tree nodes no advisory Count inflation',len(seen)==7 and rootobj['/Count']==4)
 # Read-only navigation edits leave decoded page content and backend pixels exact (all three origin cases).
 bare=PdfReader(inputs/'bare.pdf',strict=True);source=PdfReader(inputs/'source.pdf',strict=True);check('body operators byteexact before/after navigation',all(a.get_contents().get_data()==b.get_contents().get_data() and a.mediabox==b.mediabox for a,b in zip(bare.pages,source.pages)))
 for renderer in ['pdftocairo','pdftoppm']:
  for label in ['bare','source']:run(['/usr/bin/'+renderer,'-png','-r','101.6',inputs/(label+'.pdf'),out/(label+'-'+renderer)])
  for page in [1,2,3]:
   a=Image.open(out/f'bare-{renderer}-{page}.png').convert('RGB');b=Image.open(out/f'source-{renderer}-{page}.png').convert('RGB');check(renderer+' same body allpixels page'+str(page),a.size==b.size and a.tobytes()==b.tobytes())
 detach=out/'detached';detach.mkdir();run(['/usr/bin/pdfdetach','-saveall','-o',detach,inputs/'source.pdf']);check('navigation coexists with actual exact attachment extraction',len(list(detach.iterdir()))==2 and all((detach/name).read_bytes()==values[0]for name,values in source.attachments.items()))
 result={'passed':True,'checks':checks,'commands':calls,'PDFs':8,'rationalXYZCoordinatesChecked':len(errors),'maxWorldMillimetreError':max(errors),'source':'independent own three-page XML incl nonzeroorigin/ApplicationBox + explicit hand quarterturn API oracle; raw PDF links/names/counts/dest arrays','noGUIFormalConformanceOrFullVisualClaim':True}
except Exception as e:result={'passed':False,'error':repr(e),'checks':checks,'commands':calls};raise
finally:(ind/'pdf-checks.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
print({'passed':True,'checks':len(checks),'PDFs':8,'maxMMError':max(errors)})
