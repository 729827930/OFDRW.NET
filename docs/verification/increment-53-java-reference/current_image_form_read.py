import pathlib,json,subprocess,hashlib,zipfile,xml.etree.ElementTree as E,base64,posixpath,io
from PIL import Image
r=pathlib.Path('/workspace/OFDRW.NET');d=r/'artifacts/local-increment-53/research';root=r/'artifacts/local-increment-53/workflow-attempt04';old=json.load(open(r/'artifacts/local-increment-48/research/original-image-cell-controls-final.json'));cp=old['command'][old['command'].index('--class-path')+1];paths=[root/n for n in ['source.ofd','narrow.ofd','edited.ofd','merged.ofd']];cmd=['java','-Djava.awt.headless=true','--class-path',cp,str(d/'CurrentImageFormRead.java')]+list(map(str,paths));p=subprocess.run(cmd,text=True,capture_output=True);out={'command':cmd,'exitCode':p.returncode,'stdout':p.stdout,'stderr':p.stderr,'adapterSha256':hashlib.sha256((d/'CurrentImageFormRead.java').read_bytes()).hexdigest(),'scope':'Actual original OFDReader package/model/resource decode only; no raster/PDF/ink parity claim','files':[]};(d/'current-image-form-read-attempt01.json').write_text(json.dumps(out,indent=2)+'\n')
if p.returncode:print(p.stderr);raise SystemExit(1)
current=None
for line in p.stdout.splitlines():
 f=line.split('\t')
 if f[0]=='FILE':
  n=f[1];path=root/n;entries=[];resources={};fonts={}
  with zipfile.ZipFile(path) as z:
   ofd=E.fromstring(z.read('OFD.xml'));docpath=next(x.text for x in ofd.iter() if x.tag.endswith('}DocRoot')).lstrip('/');doc=E.fromstring(z.read(docpath));docbase=posixpath.dirname(docpath)
   for pe in doc.iter():
    if pe.tag.endswith('}Page') and 'BaseLoc' in pe.attrib:
     name=posixpath.normpath(posixpath.join(docbase,pe.attrib['BaseLoc'])).lstrip('/')
     for e in E.fromstring(z.read(name)).iter():
      if e.tag.split('}')[-1] in ('TextObject','PathObject','ImageObject'):entries.append(e)
   for name in z.namelist():
    if name.endswith('.xml') and E.fromstring(z.read(name)).tag.endswith('}Res'):
     xml=E.fromstring(z.read(name));base=posixpath.join(posixpath.dirname(name),xml.attrib.get('BaseLoc',''))
     for e in xml.iter():
      if e.tag.endswith('}MultiMedia') and e.attrib.get('Type')=='Image':
       loc=next(x.text for x in e if x.tag.endswith('}MediaFile'));data=z.read(posixpath.normpath(posixpath.join(base,loc)).lstrip("/"));im=Image.open(io.BytesIO(data));resources[e.attrib['ID']]={'format':e.attrib.get('Format'),'length':len(data),'sha256':hashlib.sha256(data).hexdigest(),'width':im.width,'height':im.height}
     for e in xml.iter():
      if e.tag.endswith('}Font'):
       loc=next(x.text for x in e if x.tag.endswith('}FontFile'));data=z.read(posixpath.normpath(posixpath.join(base,loc)).lstrip('/'));fonts[e.attrib['ID']]={'name':e.attrib.get('FontName'),'length':len(data),'sha256':hashlib.sha256(data).hexdigest()}
  current={'name':n,'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'pages':int(f[2]),'fonts':int(f[3]),'sourceXmlObjects':entries,'expectedResources':resources,'expectedFonts':fonts,'fontResources':[],'javaObjects':0,'javaTextObjects':0,'javaImageObjects':0,'javaPathObjects':0,'resources':[],'text':[]};out['files'].append(current)
 elif f[0]=='FONT':
  id,name,length,sha=f[1:];a={'name':base64.b64decode(name).decode(),'length':int(length),'sha256':sha};assert a==current['expectedFonts'][id];current['fontResources'].append({'id':id,**a})
 elif f[0]=='RESOURCE':
  id,fmt,length,sha,w,h=f[1:];a={'format':fmt,'length':int(length),'sha256':sha,'width':int(w),'height':int(h)};assert a==current['expectedResources'][id],(current['name'],id,a);current['resources'].append({'id':id,**a})
 elif f[0]=='OBJECT':
  page,kind,id=f[1:4];actual=E.fromstring(base64.b64decode(f[4]));expected=current['sourceXmlObjects'][current['javaObjects']]
  def norm(e):return(e.tag,e.attrib,(e.text or '').strip(),[norm(x) for x in e])
  assert expected.attrib['ID']==id and norm(actual)==norm(expected),(current['name'],kind,id,E.tostring(expected),E.tostring(actual))
  current['javaObjects']+=1;current[{'TextObject':'javaTextObjects','PathObject':'javaPathObjects','ImageObject':'javaImageObjects'}[kind]]+=1
  if kind=='TextObject':current['text'].append(''.join(e.text or '' for e in expected if e.tag.endswith('}TextCode')))
for f in out['files']:
 assert f['pages']>0;assert f['javaObjects']==len(f.pop('sourceXmlObjects'));assert len(f['resources'])==len(f.pop('expectedResources'));assert len(f['fontResources'])==len(f.pop('expectedFonts'));f['fontNamesAndPayloadEquality']=True;f['fullSourceXmlModelAndOrderEquality']=True;f['resourceBytesAndDecodedDimensionsEquality']=True;f['textXmlOrder']=''.join(f.pop('text'));f['textXmlOrderSha256']=hashlib.sha256(f['textXmlOrder'].encode()).hexdigest();print(f['name'],f['pages'],f['fonts'],f['javaTextObjects'],f['javaImageObjects'],len(f['resources']))
out['functionalPassed']=True;(d/'current-image-form-read.json').write_text(json.dumps(out,indent=2,ensure_ascii=False)+'\n')
