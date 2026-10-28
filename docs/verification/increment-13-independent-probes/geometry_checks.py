# Original independent FontTools/source XML geometry check, repository MIT.
from pathlib import Path
from PIL import Image,ImageFilter
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import DecomposingRecordingPen
import io,zipfile,posixpath,xml.etree.ElementTree as E,json,numpy as np,hashlib
w=Path(__file__).resolve().parent;q='{http://www.ofdspec.org/2016}';I=(1,0,0,1,0,0)
def m(e):return tuple(map(float,e.attrib.get('CTM','1 0 0 1 0 0').split()))
def p(a,v):x,y=v;return(a[0]*x+a[2]*y+a[4],a[1]*x+a[3]*y+a[5])
def b(e):return tuple(map(float,e.attrib['Boundary'].split()))
def world(e,v):x,y=p(m(e),v);bx,by,_,_=b(e);return(x+bx,y+by)
def read(path):
 with zipfile.ZipFile(path)as z:
  doc=E.fromstring(z.read('Doc_0/Document.xml'));pg=E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml'));fonts={}
  for loc in doc.findall(q+'CommonData/'+q+'PublicRes'):
   path=loc.text.lstrip('/')if loc.text.startswith('/')else posixpath.normpath('Doc_0/'+loc.text);r=E.fromstring(z.read(path));base=posixpath.normpath(posixpath.join(posixpath.dirname(path),r.attrib.get('BaseLoc','')))
   for f in r.findall(q+'Fonts/'+q+'Font'):
    file=f.find(q+'FontFile').text;loc=file.lstrip('/')if file.startswith('/')else posixpath.normpath(posixpath.join(base,file));fonts[f.attrib['ID']]=z.read(loc.lstrip('/'))
 return pg,fonts
source,sourcefonts=read(w/'above.ofd');objects=[e for e in source.findall('.//'+q+'Layer/*')if 'Boundary'in e.attrib];records=[]
for angle,k in[(90,-1),(180,2),(270,1)]:
 target,targetfonts=read(w/f'own-rotate-{angle}.ofd');after=[e for e in target.findall('.//'+q+'Layer/*')if 'Boundary'in e.attrib];assert len(objects)==len(after)
 def W(x,y):return{90:(110-y,x+10),180:(120-x,120-y),270:(y-10,130-x)}[angle]
 maxglyph=0;glyphpoints=0;maxclip=0;clippoints=0
 for old,new in zip(objects,after):
  if old.tag==q+'TextObject':
   data=sourcefonts[old.attrib['Font']];assert data==targetfonts[new.attrib['Font']];font=TTFont(io.BytesIO(data));gs=font.getGlyphSet();cmap=font.getBestCmap();scale=float(old.attrib['Size'])/font['head'].unitsPerEm;code=old.find(q+'TextCode');assert E.tostring(code)==E.tostring(new.find(q+'TextCode'));x=float(code.attrib.get('X',0));y=float(code.attrib.get('Y',0));dx=list(map(float,code.attrib.get('DeltaX','').split()))
   for i,ch in enumerate(code.text or''):
    pen=DecomposingRecordingPen(gs);gs[cmap[ord(ch)]].draw(pen)
    for op,values in pen.value:
     for pt in values:
      if pt is None:continue
      local=(x+pt[0]*scale,y-pt[1]*scale);expected=W(*world(old,local));actual=world(new,local);maxglyph=max(maxglyph,*[abs(a-c)for a,c in zip(actual,expected)]);glyphpoints+=1
    if i<len(dx):x+=dx[i]
  oldclip=old.find(q+'Clips');newclip=new.find(q+'Clips')
  if oldclip is not None:
   assert oldclip.attrib.get('TransFlag','false')=='false'and newclip.attrib.get('TransFlag','false')=='false'
   for oldgroup,newgroup in zip(oldclip.findall(q+'Clip'),newclip.findall(q+'Clip')):
    for oa,na in zip(oldgroup.findall(q+'Area'),newgroup.findall(q+'Area')):
     shape=oa.find(q+'Path');newshape=na.find(q+'Path');assert E.tostring(shape)==E.tostring(newshape);tokens=shape.find(q+'AbbreviatedData').text.split();i=0
     while i<len(tokens):
      op=tokens[i];i+=1
      if op=='C':continue
      assert op in['M','S','L'];v=(float(tokens[i]),float(tokens[i+1]));i+=2;ov=p(m(oa),p(m(shape),v));nv=p(m(na),p(m(newshape),v));ob=b(old);nb=b(new);expected=W(ov[0]+ob[0],ov[1]+ob[1]);actual=(nv[0]+nb[0],nv[1]+nb[1]);maxclip=max(maxclip,*[abs(a-c)for a,c in zip(actual,expected)]);clippoints+=1
 assert maxglyph<1e-10 and maxclip<1e-10
 actual=np.array(Image.open(w/f'own-rotate-{angle}.png').convert('L'))<128;expected=np.rot90(np.array(Image.open(w/'above-native.png').convert('L'))<128,k);union=np.count_nonzero(actual|expected);inter=np.count_nonzero(actual&expected);da=np.array(Image.fromarray((actual*255).astype('uint8')).filter(ImageFilter.MaxFilter(3)))>0;db=np.array(Image.fromarray((expected*255).astype('uint8')).filter(ImageFilter.MaxFilter(3)))>0;outside=(np.count_nonzero(actual&~db)+np.count_nonzero(expected&~da))/union;records.append({'angle':angle,'fontBinaryAndTextCodeExact':True,'glyphControlPointsChecked':glyphpoints,'maxWorldGlyphControlErrorMm':maxglyph,'clipControlPointsChecked':clippoints,'maxWorldClipControlErrorMm':maxclip,'originalGray128Metric':{'iou':inter/union,'outside1px':outside,'passed':bool(inter/union>=.95 and outside<.005)},'maskInterpretation':'Color-filled background dominates globalgray128mask; this does not replace the explicit nativebyteidentity failure or prove glyphquality.'})
(w/'geometry-checks.json').write_text(json.dumps({'passed':True,'scope':'Independent FontTools decoded glyph control points and actual old/newOFD clip controls; bothfonts and sourceTextCode unchanged. Correct world geometry does not imply rotation-invariant finite raster edge ties. ExtraTTF90/180exactfalse retained.','records':records},indent=2)+'\n');print(json.dumps(records))
