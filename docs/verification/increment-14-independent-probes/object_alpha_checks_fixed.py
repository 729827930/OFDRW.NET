# Original independent matrix/ROI/scoped-resource oracle; repository MIT license.
from pathlib import Path
import json,zipfile,xml.etree.ElementTree as E,posixpath,subprocess,os,hashlib,io,re,math
import numpy as np
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import DecomposingRecordingPen
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=repo/'artifacts/local-increment-14/packaged-reviewed/published/Ofdrw.Cli';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');q='{http://www.ofdspec.org/2016}';I=(1,0,0,1,0,0);checks=[]
def run(cmd,expected=0):
 r=subprocess.run(list(map(str,cmd)),env=env,cwd=w,capture_output=True,text=True,timeout=90);checks.append({'command':list(map(str,cmd)),'exit':r.returncode,'expected':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stderr);return r

def then(m,n):
 a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def inv(m):a,b,c,d,e,f=m;t=a*d-b*c;return(d/t,-b/t,-c/t,a/t,(c*f-d*e)/t,(b*e-a*f)/t)
def matrix(e):return tuple(map(float,e.attrib.get('CTM','1 0 0 1 0 0').split()))
def boundary(e):return tuple(map(float,e.attrib['Boundary'].split()))
def world(e,p):x,y=point(matrix(e),p);b=boundary(e);return(x+b[0],y+b[1])
def resolve(base,value):return posixpath.normpath(value.lstrip('/')if value.startswith('/')else posixpath.join(base,value)).lstrip('/')
def read(path):
 with zipfile.ZipFile(path)as z:
  data={n:z.read(n)for n in z.namelist()};doc=E.fromstring(data['Doc_0/Document.xml']);pg=E.fromstring(data[resolve('Doc_0',doc.find(q+'Pages/'+q+'Page').attrib['BaseLoc'])]);resources={};binaries={}
  for loc in doc.findall(q+'CommonData/'+q+'PublicRes')+doc.findall(q+'CommonData/'+q+'DocumentRes'):
   name=resolve('Doc_0',loc.text);r=E.fromstring(data[name]);base=resolve(posixpath.dirname(name),r.attrib.get('BaseLoc',''))
   for group in r:
    for e in group:
     resources[int(e.attrib['ID'])]=e
     # Element truthiness is false for scalar leaves; resolve explicitly.
     file=e.find(q+'FontFile')if e.find(q+'FontFile')is not None else e.find(q+'MediaFile')
     if file is not None:binaries[int(e.attrib['ID'])]=data[resolve(base,file.text)]
  return doc,pg,resources,binaries,data

def text_value(e):return ''.join(c.text or''for c in e.findall(q+'TextCode'))
def object_of(pg,kind,value=None):return next(e for e in pg.iter(q+kind)if value is None or text_value(e)==value)
def decode_pdf(path,physical):
 pdf=PdfReader(path,strict=True);page=pdf.pages[0];maps={};out=[];cm=I;stack=[];font=None;mode=0;tm=None;fresh=True;origins=[];logical=False
 for name,f in page['/Resources'].get('/Font',{}).items():
  d={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',f.get_object()['/ToUnicode'].get_object().get_data(),re.S):
   for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):d[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
  maps[str(name)]=d
 for v,op in page.get_contents().operations:
  if op==b'q':stack.append(cm)
  elif op==b'Q':cm=stack.pop()
  elif op==b'cm':cm=then(tuple(map(float,v)),cm)
  elif op==b'BT':fresh=True
  elif op==b'Tm':tm=tuple(map(float,v))
  elif op==b'Tf':font=str(v[0])
  elif op==b'Tr':mode=int(v[0])
  elif op==b'TJ':
   assert mode==3;logical=True;out.append(''.join(maps[font][c]for token in v[0]if not isinstance(token,(int,float))for c in(bytes(token)if isinstance(token,bytes)else token.original_bytes)))
   if fresh:
    p=point(cm,(tm[4],tm[5]));origins.append((physical[0]+p[0]*25.4/72,physical[1]+physical[3]-p[1]*25.4/72));fresh=False
  elif op==b'Do':assert not logical
 for name,f in page['/Resources'].get('/XObject',{}).items():
  a=f.get_object()
  if a.get('/Subtype')=='/Form':assert not any(op in[b'BT',b'TJ',b'Tj']for _,op in ContentStream(a,pdf).operations)
 return ''.join(out),origins

imageW=(-1,.2,.3,1,150,-4);pathW=(-.9,-.1,.4,1.1,90,6);textW=(1.1,.1,-.2,.95,2,1);pageW=(0,1,-1,0,110,10);translation=(1,0,0,1,-2,3);results=[]
try:
 for mode in['alpha-reflection']:
  source=w/('object-'+mode+'-source.ofd');originalSHA=hashlib.sha256(source.read_bytes()).hexdigest();doc,pg,res,binary,data=read(source);inspection=json.loads(run([cli,'inspect-objects',source,1]).stdout);assert[o['Kind']for o in inspection['Objects']]==['ImageObject','TextObject','PathObject']
  for sequence in[False]:
   label='object-'+mode+('-sequence'if sequence else'-basic')+'-fixed';plan=w/('object-'+mode+('-sequence.json'if sequence else'-plan.json'));output=w/(label+'.ofd');run([cli,'edit-ofd',plan,output,source]);run([cli,'convert-pdf',output,w/(label+'.pdf')]);d,target,resources,bins,parts=read(output);physical=tuple(map(float,target.find(q+'Area/'+q+'PhysicalBox').text.split()));iw=then(then(imageW,pageW),translation)if sequence else imageW;pw=then(pathW,pageW)if sequence else pathW;tw=then(textW,pageW)if sequence else textW;templateW=pageW if sequence else I
   objects={k:object_of(pg,k,'中文测试'if k=='TextObject'else None)for k in['TextObject','PathObject','ImageObject']};targets={k:object_of(target,k,'中文测试'if k=='TextObject'else None)for k in objects};worlds={'TextObject':tw,'PathObject':pw,'ImageObject':iw};maximum=0;quad_checks=0
   for kind in objects:
    old=objects[kind];new=targets[kind];W=worlds[kind];bx,by,bw,bh=boundary(old);corners=[point(W,p)for p in[(bx,by),(bx+bw,by),(bx+bw,by+bh),(bx,by+bh)]];bb=boundary(new);wanted=(min(p[0]for p in corners),min(p[1]for p in corners),max(p[0]for p in corners)-min(p[0]for p in corners),max(p[1]for p in corners)-min(p[1]for p in corners));assert np.max(np.abs(np.array(bb)-wanted))<1e-10
    for p in[(0,0),(1,1),(10,7),(-4,3)]:maximum=max(maximum,*[abs(a-b)for a,b in zip(world(new,p),point(W,world(old,p)))])
    assert new.find(q+'Clips').attrib['TransFlag']=='false';quad=new.findall(q+'Clips/'+q+'Clip')[-1].find(q+'Area/'+q+'Path/'+q+'AbbreviatedData').text.split();points=[(float(quad[i])+bb[0],float(quad[i+1])+bb[1])for i in[1,4,7,10]];assert np.max(np.abs(np.array(points)-np.array(corners)))<1e-10;quad_checks+=4
   # Independent font decoded control-point mapping, preserving source font and raw TextCode.
   old=objects['TextObject'];new=targets['TextObject'];f=binary[int(old.attrib['Font'])];assert bins[int(new.attrib['Font'])]==f;assert E.tostring(old.find(q+'TextCode'))==E.tostring(new.find(q+'TextCode'));tt=TTFont(io.BytesIO(f));gs=tt.getGlyphSet();cmap=tt.getBestCmap();code=old.find(q+'TextCode');x=float(code.attrib.get('X',0));y=float(code.attrib.get('Y',0));dx=list(map(float,code.attrib['DeltaX'].split()));scale=float(old.attrib['Size'])/tt['head'].unitsPerEm;glyphpoints=0
   for i,ch in enumerate(code.text):
    pen=DecomposingRecordingPen(gs);gs[cmap[ord(ch)]].draw(pen)
    for op,values in pen.value:
     for p in values:
      if p is None:continue
      v=(x+p[0]*scale,y-p[1]*scale);maximum=max(maximum,*[abs(a-b)for a,b in zip(world(new,v),point(tw,world(old,v)))]);glyphpoints+=1
    if i<len(dx):x+=dx[i]
   assert maximum<1e-10
   assert bins[int(targets['ImageObject'].attrib['ResourceID'])]==binary[int(objects['ImageObject'].attrib['ResourceID'])]
   assert all(l.attrib['Type']=='Body'for l in target.findall(q+'Content/'+q+'Layer'));ids=[int(e.attrib['ID'])for n,b in parts.items()if n.endswith('.xml')and n.startswith(('Doc_0/Pages/','Doc_0/Resources/'))for e in E.fromstring(b).iter()if'ID'in e.attrib]+[int(e.attrib['ID'])for e in d.findall(q+'Pages/'+q+'Page')];assert len(ids)==len(set(ids))and max(ids)==int(d.find(q+'CommonData/'+q+'MaxUnitID').text)
   text,origins=decode_pdf(w/(label+'.pdf'),physical);assert text=='OFDRW.NET中文测试';wanted=[point(templateW,(14,30)),point(tw,(20,35))];originerror=float(np.max(np.abs(np.array(origins)-np.array(wanted))));assert originerror<1e-10
   # Independent safe-interior inverse mapping detects quad envelope leaks and fixed viewport clipping.
   width,height=map(lambda v:round(v*8),physical[2:]);run([cli,'render',output,1,width,height,w/(label+'-native.png')]);images={'native':np.array(Image.open(w/(label+'-native.png')).convert('RGB'))}
   for tool in['pdftocairo','pdftoppm']:
    run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',width,'-scale-to-y',height,w/(label+'.pdf'),w/(label+'-'+tool)]);images[tool]=np.array(Image.open(w/(label+'-'+tool+'.png')).convert('RGB'))
   roi_results={}
   app=tuple(map(float,target.find(q+'Area/'+q+'ApplicationBox').text.split()))
   for kind,W in[('PathObject',pw),('ImageObject',iw)]:
    bb=boundary(targets[kind]);xx0=max(0,math.floor((bb[0]-2-physical[0])*8));xx1=min(width,math.ceil((bb[0]+bb[2]+2-physical[0])*8));yy0=max(0,math.floor((bb[1]-2-physical[1])*8));yy1=min(height,math.ceil((bb[1]+bb[3]+2-physical[1])*8));inverse=inv(W);checked=0;errors={k:0 for k in images}
    for yy in range(yy0,yy1):
     for xx in range(xx0,xx1):
      wx=physical[0]+(xx+.5)/8;wy=physical[1]+(yy+.5)/8;ox,oy=point(inverse,(wx,wy));insideapp=app[0]<wx<app[0]+app[2]and app[1]<wy<app[1]+app[3];edges=[abs(wx-app[0]),abs(wx-app[0]-app[2]),abs(wy-app[1]),abs(wy-app[1]-app[3])]
      if kind=='PathObject':
       edges +=[abs(ox-20),abs(ox-45),abs(oy-40),abs(oy-60)];inside=20<ox<45 and 40<oy<60
       if mode in['clip-false','clip-true']:
        local=(ox-20,oy-40)
        if mode=='clip-true':local=point(inv((1,.1,.2,1,0,0)),local)
        u,v=local[0]-2,local[1];edges +=[abs(u),abs(u-18),abs(v),abs(v-16)];inside &=0<u<18 and 0<v<16
       alpha=int(objects['PathObject'].attrib.get('Alpha',255));fill=tuple((v*alpha+255*(255-alpha)+127)//255 for v in[10,80,200]);color=fill if inside and insideapp else(255,255,255)
      else:
       edges +=[abs(ox-65),abs(ox-85),abs(oy-70),abs(oy-80),abs(ox-75)];inside=65<ox<85 and 70<oy<80;alpha=int(objects['ImageObject'].attrib.get('Alpha',255));rgb=(255,0,0)if ox<75 else(0,255,0);fill=tuple((v*alpha+255*(255-alpha)+127)//255 for v in rgb);color=fill if inside and insideapp else(255,255,255)
      if min(edges)<.35:continue
      for name,image in images.items():errors[name]=max(errors[name],int(np.max(np.abs(image[yy,xx].astype(int)-color))))
      checked+=1
    assert checked>1000 and errors['native']==0 and errors['pdftocairo']<=1 and errors['pdftoppm']<=1,(label,kind,checked,errors);roi_results[kind]={'checkedPixels':checked,'safeInteriorMaxChannelError':errors}
   results.append({'case':label,'rawVisualLayerOrderDifferent':True,'exactQuadCorners':quad_checks,'glyphControlPoints':glyphpoints,'maxWorldGeometryErrorMm':maximum,'exactUnicodeIncludingTemplate':text,'pdfOriginErrorMm':originerror,'fontImageBinariesUnchanged':True,'freshUniqueIDsMaxUnitID':True,'inheritedLayerDrawParamColorAndResourcesPreserved':True,'roi':roi_results})
  assert hashlib.sha256(source.read_bytes()).hexdigest()==originalSHA
 report={'passed':True,'results':results,'commands':checks,'scope':'Own shuffled rawlayerorder/nestedPageBlock/sourceLayerDP source, all3host object kinds, fullnonsingular affine and cumulative pageRotate/reedit, oldclip2flags/quadBoundary/fixedviewport, originalfont/image bytes, independently parsedPDF text origins/ToUnicode and inverse-mapped safe ROI.'}
except Exception as e:report={'passed':False,'failure':repr(e),'results':results,'commands':checks};raise
finally:(w/'object-alpha-checks-fixed.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'cases':len(results),'commands':len(checks)}))
