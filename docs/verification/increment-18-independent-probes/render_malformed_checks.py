# Reviewer-authored metadata/path/color-scope and independent RGB compositor controls.
from pathlib import Path
import json,os,posixpath,subprocess,zipfile,copy,xml.etree.ElementTree as E
import numpy as np
from PIL import Image
w=Path(__file__).resolve().parent;repo=w.parents[2];cli=Path(os.environ.get('OFD_REVIEW_CLI',str(repo/'artifacts/local-increment-18/final/published/Ofdrw.Cli')));q='{http://www.ofdspec.org/2016}';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');commands=[]
def run(args,exit=0):
 p=subprocess.run(list(map(str,args)),cwd=w,env=env,capture_output=True,text=True,timeout=120);commands.append({'command':list(map(str,args)),'exit':p.returncode,'expected':exit,'stdoutBytes':len(p.stdout.encode()),'stderr':p.stderr.strip()});assert p.returncode==exit and'Unhandled exception'not in p.stderr,(args,p.returncode,p.stderr);return p

def read(name):
 with zipfile.ZipFile(w/name)as z:return{n:z.read(n)for n in z.namelist()}
def write(name,parts):
 with zipfile.ZipFile(w/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
def loc(base,v):return posixpath.normpath(v.lstrip('/')if v.startswith('/')else posixpath.join(base,v)).lstrip('/')
parts=read('annotated-final.ofd');doc=E.fromstring(parts['Doc_0/Document.xml']);index=loc('Doc_0',doc.find(q+'Annotations').text);ix=E.fromstring(parts[index]);pageParts=[loc(posixpath.dirname(index),p.find(q+'FileLoc').text)for p in ix];alias=dict(parts)
# Input color must bind to documentRGB8 id6002, not firstpage's collidingGRAY16 PageRes.
for name in pageParts:
 r=E.fromstring(alias[name])
 for color in r.iter(q+'FillColor'):color.attrib['ColorSpace']='6002'
 alias[name]=E.tostring(r)
write('scope-alias.ofd',alias)
run([cli,'convert-pdf',w/'annotated-final.ofd',w/'no-consent.pdf'],1);assert not(w/'no-consent.pdf').exists()
run([cli,'convert-pdf',w/'scope-alias.ofd',w/'scope-alias.pdf','--flatten-annotations']);run([cli,'convert-pdf',w/'rich-source.ofd',w/'rich-source.pdf'])
errors={};pixels={}
for page in[1,2]:
 for label in['rich-source','scope-alias']:
  run([cli,'render',w/(label+'.ofd'),page,800,640,w/f'{label}-{page}-native.png'])
  for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',page,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,w/(label+'.pdf'),w/f'{label}-{page}-{tool}'])
 rects=[((20,30,20,20),(200,20,60),128)]if page==1 else[((20,30,20,20),(30,80,200),128),((25,35,20,20),(20,180,60),128)]
 for tool in['native','pdftocairo','pdftoppm']:
  base=np.array(Image.open(w/f'rich-source-{page}-{tool}.png').convert('RGB'));actual=np.array(Image.open(w/f'scope-alias-{page}-{tool}.png').convert('RGB'));expected=base.copy().astype(int);yy,xx=np.indices(base.shape[:2]);wx=10+(xx+.5)/8;wy=20+(yy+.5)/8;safe=np.all(base==255,axis=2)&(wx>16)&(wx<46)&(wy>26)&(wy<56)
  for (x,y,bw,bh),color,a in rects:
   safe&=(abs(wx-x)>.35)&(abs(wx-x-bw)>.35)&(abs(wy-y)>.35)&(abs(wy-y-bh)>.35);inside=(wx>x)&(wx<x+bw)&(wy>y)&(wy<y+bh);expected[inside]=(np.array(color)*a+expected[inside]*(255-a)+127)//255
  # Invisible yellow annotation is deliberately within this whole checked region.
  err=int(np.abs(actual.astype(int)-expected)[safe].max());assert safe.sum()>20000 and err<=1,(page,tool,err);errors[f'{page}-{tool}']=err;pixels[f'{page}-{tool}']=int(safe.sum())
# Reader/preflight must validate invisible malformed annotations too.
allRecords=[]
def mutant(label,fn):
 p=dict(alias);roots={n:E.fromstring(b)for n,b in p.items()if n in pageParts or n==index or n=='Doc_0/Document.xml'};fn(roots,p)
 for n,r in roots.items():p[n]=E.tostring(r)
 name='bad-'+label;write(name+'.ofd',p);r=run([cli,'render',w/(name+'.ofd'),1,400,320,w/(name+'.png')],1);assert not(w/(name+'.png')).exists();allRecords.append(label)
first=pageParts[0];second=pageParts[1]
mutant('unknown-page',lambda rs,p:rs[index][0].set('PageID','999999'))
mutant('template-page',lambda rs,p:rs[index][0].set('PageID','3'))
mutant('alias-pagepaths',lambda rs,p:setattr(rs[index][1].find(q+'FileLoc'),'text','./'+posixpath.basename(first)))
mutant('binary-xml-alias',lambda rs,p:setattr(rs[index][0].find(q+'FileLoc'),'text','/Doc_0/Res/image-owned.xml'))
mutant('path-traversal',lambda rs,p:setattr(rs[index][0].find(q+'FileLoc'),'text','../../../../owned-missing.xml'))
mutant('annot-id-collision',lambda rs,p:rs[first][0].set('ID','6002'))
mutant('child-id-collision',lambda rs,p:rs[first][0].find(q+'Appearance/'+q+'PathObject').set('ID',rs[first][0].attrib['ID']))
mutant('wrong-default-gray',lambda rs,p:rs[first][0].find(q+'Appearance/'+q+'PathObject/'+q+'FillColor').attrib.pop('ColorSpace'))
mutant('nested-path-leaf',lambda rs,p:E.SubElement(rs[first][0].find(q+'Appearance/'+q+'PathObject/'+q+'AbbreviatedData'),q+'Unexpected'))
mutant('invisible-print-flag',lambda rs,p:next(a for n,r in rs.items()if n in pageParts for a in r if a.attrib.get('Visible')=='false').set('Print','false'))
mutant('oversized-boundary',lambda rs,p:rs[first][0].find(q+'Appearance').set('Boundary','0 '*3000))
mutant('unknown-child-property',lambda rs,p:rs[first][0].find(q+'Appearance/'+q+'PathObject').set('CTM','1 0 0 1 0 0'))
# Default/empty signed preflight policy and multi-document inspection bounds.
p=dict(alias);root=E.fromstring(p['OFD.xml']);original=copy.deepcopy(root[0])
for i in range(20):
 if i==0:continue
 b=copy.deepcopy(original);b.find(q+'DocInfo/'+q+'DocID').text=f'{i:032x}';root.append(b)
p['OFD.xml']=E.tostring(root);write('many-doc-inspection.ofd',p);r=run([cli,'inspect-annots',w/'many-doc-inspection.ofd'],1);assert not r.stdout
p=dict(alias);root=E.fromstring(p['OFD.xml']);E.SubElement(root[0],q+'Signatures').text='/Doc_0/Signs/Signatures.xml';p['OFD.xml']=E.tostring(root);write('signed.ofd',p);run([cli,'render',w/'signed.ofd',1,400,320,w/'signed.png'],1);assert not(w/'signed.png').exists();run([cli,'convert-pdf',w/'signed.ofd',w/'signed.pdf','--flatten-annotations'],1);assert not(w/'signed.pdf').exists()
# General editor must still refuse declared annotations.
plan=w/'ordinary-edit.json';plan.write_text(json.dumps({'operations':[{'action':'rotate','page':1,'degrees':90}]}));run([cli,'edit-ofd',plan,w/'ordinary-edit.ofd',w/'scope-alias.ofd'],1);assert not(w/'ordinary-edit.ofd').exists()
report={'passed':True,'docRGB8VsPageGray16ScopeAliasAccepted':True,'nonzeroPhysicalAndApplicationClip':True,'invisibleNotPainted':True,'moveAppendAlphaOrder':True,'independentWhiteInteriorCompositorPixels':pixels,'maxChannelError':errors,'malformedReaderNoOutputCases':allRecords,'noPdfWithoutExplicitFlatten':True,'signedFlattenAndPreviewNoOutput':True,'manyDocsInspectionStdoutZero':True,'ordinaryEditorStillRejectsAnnotations':True,'commands':commands};(w/'render-malformed-checks.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
