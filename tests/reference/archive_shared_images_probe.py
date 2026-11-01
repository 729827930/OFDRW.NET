#!/usr/bin/env python3
"""Pinned metadata predicates plus real Chinese/raster/PDF/merge checks."""
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,subprocess,time,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];start=time.monotonic();report=dict(passed=False,commands=calls,scope='23 bounded bounded checks; shared common image heuristic is not actual placement/visibility/full OFD-A validation',oracle='Independent Python ZIP/XML logical-page reference sets and common ID map; Pillow and pypdf')
with zipfile.ZipFile(R/'samples/documents/reference-digests/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(base['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;parent=posixpath.dirname(doc);part=parent+'/Archive101/Shared.xml';palette=[(13,77,211),(229,65,133),(24,201,91),(242,173,33)];im=Image.new('RGB',(2,2));im.putdata(palette);buf=io.BytesIO();im.save(buf,format='PNG');png=buf.getvalue();rgb=im.tobytes()
def xml(n):return E.tostring(n,encoding='utf-8',xml_declaration=True)
def save(name,parts):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',zipfile.ZIP_STORED)as z:
  for n,b in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b)
 return f
def run(args,expected=0,parse=False):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:800]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout
def prepare(ids=('1010000','1010000'),declared_id='1010000',kind='Image',alias=False):
 parts=dict(base);d=E.fromstring(parts[doc]);d.find(q+'CommonData/'+q+'MaxUnitID').text='1011000';E.SubElement(d.find(q+'CommonData'),q+'DocumentRes').text='Archive101/Shared.xml';rows=d.find(q+'Pages').findall(q+'Page')
 if alias:rows[1].set('BaseLoc',rows[0].get('BaseLoc'))
 parts[doc]=xml(d);res=E.Element(q+'Res');media=E.SubElement(E.SubElement(res,q+'MultiMedias'),q+'MultiMedia',ID=declared_id,Type=kind,Format='PNG');E.SubElement(media,q+'MediaFile').text='shared.png';parts[part]=xml(res);parts[parent+'/Archive101/shared.png']=png
 for i,id in enumerate(ids):
  pagepart=posixpath.normpath(posixpath.join(parent,rows[i].get('BaseLoc')));page=E.fromstring(parts[pagepart]);layer=page.find(q+'Content/'+q+'Layer');assert layer is not None;E.SubElement(layer,q+'ImageObject',ID=str(1010010+i),ResourceID=id,Boundary='4 4 16 10',CTM='16 0 0 10 0 0');parts[pagepart]=xml(page)
 return parts
def resolve_part(directory,location):
 value=posixpath.normpath(location.lstrip('/')if location.startswith('/')else posixpath.join(directory,location));assert value not in['.','..']and not value.startswith('../');return value
def shared_oracle(parts):
 dp=E.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;basisdir=posixpath.dirname(dp);d=E.fromstring(parts[dp]);resources={}
 for name in['PublicRes','DocumentRes']:
  for ref in d.find(q+'CommonData').findall(q+name):
   rp=resolve_part(basisdir,ref.text);res=E.fromstring(parts[rp]);basis=posixpath.normpath(posixpath.join(posixpath.dirname(rp),res.get('BaseLoc','.')))
   for m in res.findall(q+'MultiMedias/'+q+'MultiMedia'):resources[str(int(m.get('ID')))]=(m.get('Type','Image'),m.findtext(q+'MediaFile'),basis)
 counts={}
 for row in d.find(q+'Pages'):
  pagepart=resolve_part(basisdir,row.get('BaseLoc'));ids={e.get('ResourceID')for e in E.fromstring(parts[pagepart]).iter(q+'ImageObject')if e.get('ResourceID')is not None}
  for id in ids:counts[id]=counts.get(id,0)+1
 return {id:n for id,n in counts.items()if n>=2 and id in resources and resources[id][0].lower()=='image'}
def painted_target_bounds(reader,page):
 # PDF resource dictionaries are shared: enumerate actual Do operations instead.
 def multiply(a,b):
  x,y,z,t,u,v=a;A,B,C,D,E,F=b
  return (x*A+z*B,y*A+t*B,x*C+z*D,y*C+t*D,x*E+z*F+u,y*E+t*F+v)
 target_ids={}
 for x in page.images:
  image=x.image
  if image.size==(2,2)and image.convert('RGB').tobytes()==rgb:
   ref=x.indirect_reference;target_ids[(ref.idnum,ref.generation)]=True
 output=[];work=[0]
 def walk(stream,resources,ctm,ancestors=()):
  stack=[]
  for args,op in stream.operations:
   work[0]+=1;assert work[0]<=50000
   if op==b'q':stack.append(ctm)
   elif op==b'Q':assert stack;ctm=stack.pop()
   elif op==b'cm':ctm=multiply(ctm,tuple(map(float,args)))
   elif op==b'Do':
    ref=resources['/XObject'].raw_get(args[0]);obj=ref.get_object();key=(ref.idnum,ref.generation)
    if obj['/Subtype']=='/Image'and key in target_ids:
     a,b,c,d,e,f=ctm;points=[(a*x+c*y+e,b*x+d*y+f)for x,y in[(0,0),(1,0),(0,1),(1,1)]];output.append([min(p[0]for p in points),min(p[1]for p in points),max(p[0]for p in points),max(p[1]for p in points)])
    elif obj['/Subtype']=='/Form':
     assert key not in ancestors and len(ancestors)<32
     walk(ContentStream(obj,reader),obj.get('/Resources',resources),multiply(ctm,tuple(map(float,obj.get('/Matrix',[1,0,0,1,0,0])))),(*ancestors,key))
  assert not stack
 walk(page.get_contents(),page['/Resources'],(1,0,0,1,0,0));return output
def inspect(name,parts,rule='IMAGE_RESOURCE_REG',failed=False):
 f=save(name,parts);raw=f.read_bytes();v=run(['inspect-archive',f,'--rules',rule],2 if failed else 0,True);r=next(r for r in v['Rules']if r['Rule']==rule);assert len(v['Rules'])==23 and len(v['NotImplementedRules'])==0 and not v['FullConformanceChecked']and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and v['Usage']['ImageParts']==0 and f.read_bytes()==raw
 if failed:assert r['Status']=='Failed'
 elif rule=='IMAGE_RESOURCE_REG':assert sorted(i['Actual']for i in r['Issues'])==sorted(id+':'+str(n)for id,n in shared_oracle(parts).items())
 return f,v
try:
 for name,parts in[('shared',prepare()),('one-page',prepare(ids=('1010000',))),('distinct-ids',prepare(ids=('1010000','unknown'))),('lexical-mismatch',prepare(ids=('01010000','01010000'))),('normalized-definition',prepare(declared_id='01010000')),('aliased-physical-page',prepare(ids=('1010000',),alias=True)),('audio',prepare(kind='Audio'))]:inspect(name,parts)
 override=prepare();d=E.fromstring(override[doc]);E.SubElement(d.find(q+'CommonData'),q+'DocumentRes').text='Archive101/Later.xml';override[doc]=xml(d);later=E.fromstring(override[part]);later.find(q+'MultiMedias/'+q+'MultiMedia').set('Type','Audio');override[parent+'/Archive101/Later.xml']=xml(later);inspect('later-audio-overrides',override)
 missing=prepare();d=E.fromstring(missing[doc]);d.find(q+'Pages/'+q+'Page').set('BaseLoc','Archive101/NEVER.DER');missing[doc]=xml(d);inspect('protected-page',missing,failed=True)
 dtd=prepare();d=E.fromstring(dtd[doc]);pp=posixpath.normpath(posixpath.join(parent,d.find(q+'Pages/'+q+'Page').get('BaseLoc')));dtd[pp]=b'<!DOCTYPE Page [<!ENTITY e SYSTEM "file:///DO-NOT-READ">]><Page xmlns="http://www.ofdspec.org/2016">&e;</Page>';inspect('dtd-page',dtd,failed=True)
 bad=prepare(ids=('x'*65,'1010000'));inspect('oversized-id',bad,failed=True)
 fixed=prepare();fixed[parent+'/PublicRes.xml']=xml(E.Element(q+'Res'));inspect('empty-fixed-public',fixed,'RESOURCE_PLACEMENT')
 fixed=prepare();root=E.Element(q+'Res')
 for name in['MultiMedias','CompositeGraphicUnits','DrawParams']:E.SubElement(root,q+name)
 fixed[parent+'/PublicRes.xml']=xml(root);_,v=inspect('fixed-empty-containers',fixed,'RESOURCE_PLACEMENT');assert len(next(r for r in v['Rules']if r['Rule']=='RESOURCE_PLACEMENT')['Issues'])==3
 ordinary=prepare();source,v=inspect('source',ordinary);(w/'selected-report.json').write_text(json.dumps(v,indent=2)+'\n');run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf');original=PdfReader(R/'samples/documents/reference-digests/source.pdf');norm=lambda p:(p.extract_text()or'').replace('\n','').replace(' ','');assert len(pdf.pages)==4 and[norm(p)for p in pdf.pages]==[norm(p)for p in original.pages]
 for index,page in enumerate(pdf.pages):
  painted=painted_target_bounds(pdf,page);assert len(painted)==(1 if index<2 else 0),(index,painted)
  for bounds in painted:
   expected=[v*72/25.4 for v in[4,76,20,86]];assert max(abs(x-y)for x,y in zip(bounds,expected))<1e-4,(bounds,expected)
 run(['render',source,1,200,180,w/'source-preview.png']);preview=Image.open(w/'source-preview.png').convert('RGB');d=E.fromstring(ordinary[doc]);box=list(map(float,d.find(q+'CommonData/'+q+'PageArea/'+q+'PhysicalBox').text.split()));assert box==[0,0,100,90]
 for (xx,yy),color in zip([(8,6.5),(16,6.5),(8,11.5),(16,11.5)],palette):assert preview.getpixel((round(xx*2),round(yy*2)))==color
 archive=dict(ordinary);root=E.fromstring(archive['OFD.xml']);root.set('DocType','OFD-A');archive['OFD.xml']=xml(root);d=E.fromstring(archive[doc])
 for e in list(d):
  if e.tag==q+'Permissions':d.remove(e)
 archive[doc]=xml(d);declared=save('declared-ofd-a',archive);full=run(['inspect-archive',declared],parse=True);assert next(r for r in full['Rules']if r['Rule']=='IMAGE_RESOURCE_REG')['Status']=='Warning'and not full['FullConformanceChecked'];(w/'partial-report.json').write_text(json.dumps(full,indent=2)+'\n');run(['convert-pdf',declared,w/'denied.pdf'],1);assert not(w/'denied.pdf').exists()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[4,1,2,1])])));run(['merge-pages',plan,w/'merged.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf');assert[norm(p)for p in merged.pages]==[norm(pdf.pages[i-1])for i in[4,1,2,1]]
 assert[len(painted_target_bounds(merged,p))for p in merged.pages]==[0,1,1,1]
 with zipfile.ZipFile(w/'merged.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
 md=E.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;assert md in parts
 v=run(['inspect-archive',w/'merged.ofd','--rules','IMAGE_RESOURCE_REG'],parse=True);expected=shared_oracle(parts);assert sorted(i['Actual']for r in v['Rules']if r['Rule']=='IMAGE_RESOURCE_REG'for i in r['Issues'])==sorted(id+':'+str(n)for id,n in expected.items())
 assert not list((w/'clean').iterdir());report.update(passed=True,pinnedHeuristicMatchesIndependentLogicalPageOracle=True,DocumentResStillWarnsExplicitly=True,logicalAliasesAndLexicalIDsAndLastWinsChecked=True,allImageTargetsOpaqueToSelectedMetadataRules=True,realChineseFourPagePDFTextRasterBytesAndNativeColorsPassed=True,mergedFourPagesFontTextImageReferencesPassed=True,declaredOFDAPDFStillRefused=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
