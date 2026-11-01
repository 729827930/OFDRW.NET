#!/usr/bin/env python3
"""Independent namespace oracle and real CJK CLI; extensions remain opaque."""
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,subprocess,time,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);E.register_namespace('vendor','urn:ofdrw-net:sample');calls=[];start=time.monotonic();report=dict(passed=False,commands=calls,oracle='Independent Python ZIP/ElementTree direct-child namespace predicate + Pillow + pypdf',scope='IMAGE_EXTENSION default common resources only;legacy14 checks/current16 rule rows, no full OFD-A/custom extension rendering/repair/cryptographic verification')
with zipfile.ZipFile(R/'samples/documents/reference-digests/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(base['OFD.xml']).find(q+'DocBody').find(q+'DocRoot').text;parent=posixpath.dirname(doc);respart=parent+'/Archive100/Resource.data';asset=parent+'/Archive100/added.png';m=io.BytesIO();Image.new('RGB',(3,2),(12,155,230)).save(m,format='PNG');png=m.getvalue()
def xml(root):return E.tostring(root,encoding='utf-8',xml_declaration=True)
def package(children=(),kind='Image',attribute=False):
 parts=dict(base);d=E.fromstring(parts[doc]);common=d.find(q+'CommonData');maxid=common.find(q+'MaxUnitID')
 if maxid is not None:maxid.text=str(max(1000001,int(maxid.text)))
 E.SubElement(common,q+'PublicRes').text='Archive100/Resource.data';parts[doc]=xml(d);res=E.Element(q+'Res');media=E.SubElement(E.SubElement(res,q+'MultiMedias'),q+'MultiMedia',ID='1000001',Format='PNG')
 if kind is not None:media.set('Type',kind)
 if attribute:media.set('{urn:ofdrw-net:sample}attribute','not inspected')
 E.SubElement(media,q+'MediaFile').text='added.png'
 for child in children:media.append(E.fromstring(E.tostring(child)))
 parts[respart]=xml(res);parts[asset]=png;return parts
def save(name,parts):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',compression=zipfile.ZIP_STORED)as z:
  for n,data in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),data)
 return path
def run(args,expected=0,parse=False):
 args=list(args)
 if args[0]=='inspect-archive'and '--rules'not in args:args+=['--rules','DOC_TYPE,SINGLE_DOC,PERMISSION,EXTENSION,NON_GOTO_ACTION,AUDIO_VIDEO,FONT_SUBSET,ATTACHMENT,IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE,OUTLINE_ACTION,ANNOTATION,IMAGE_EXTENSION']
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout
def check(name,parts,state='Passed',warnings=None):
 f=save(name,parts);before=f.read_bytes();v=run(['inspect-archive',f,'--rules','IMAGE_EXTENSION'],2 if state=='Failed'else 0,True);rule=next(r for r in v['Rules']if r['Rule']=='IMAGE_EXTENSION');assert rule['Status']==state and len(v['Rules'])==17 and len(v['NotImplementedRules'])==6 and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and not v['FullConformanceChecked'];assert v['Usage']['ImageParts']==0 and f.read_bytes()==before
 if warnings is not None:assert len(rule['Issues'])==warnings,(name,rule)
 return f,v
def oracle(parts):
 root=E.fromstring(parts[respart]);n=0
 for media in root.findall(q+'MultiMedias/'+q+'MultiMedia'):
  if media.get('Type','Image').lower()=='image':n+=sum(not child.tag.startswith(q)for child in media)
 return n
try:
 custom=E.Element('{urn:ofdrw-net:sample}Data',URL='https://invalid.example/NEVER-ACCESS');custom.text='中文扩展元数据，不执行';E.SubElement(custom,'Opaque').text='file:///DO-NOT-READ.pfx'
 variants=[('canonical',package()),('foreign',package([custom])),('empty-namespace',package([E.Element('Custom')])),('two-direct',package([custom,E.Element('Custom')])),('attributes-only',package(attribute=True)),('default-image',package([custom],kind=None)),('lowercase-image',package([custom],kind='image')),('audio-canonical',package(kind='Audio'))]
 for name,parts in variants:
  count=oracle(parts);check(name,parts,'Warning'if count else'Passed',count)
 for name,parts in[('unknown-type',package(kind='Other')),('audio-foreign',package([custom],kind='Audio')),('nested-foreign',package([E.fromstring('<ofd:Wrapper xmlns:ofd="http://www.ofdspec.org/2016"><Foreign/></ofd:Wrapper>')]))]:check(name,parts,'Failed')
 for name,raw in[('foreign-root',b'<Res/>'),('wrong-scope',b'<ofd:Res xmlns:ofd="http://www.ofdspec.org/2016"><Foreign/></ofd:Res>'),('dtd',b'<!DOCTYPE Res [<!ENTITY e SYSTEM "file:///DO-NOT-READ">]><Res xmlns="http://www.ofdspec.org/2016">&e;</Res>')]:
  parts=package();parts[respart]=raw;check(name,parts,'Failed')
 protected=package();d=E.fromstring(protected[doc]);d.find(q+'CommonData').findall(q+'PublicRes')[-1].text='Archive100/DO-NOT-READ.DER';protected[doc]=xml(d);protected[parent+'/Archive100/DO-NOT-READ.DER']=protected.pop(respart);check('protected-role',protected,'Failed')
 signed=package();root=E.fromstring(signed['OFD.xml']);E.SubElement(root.find(q+'DocBody'),q+'Signatures').text='DO-NOT-READ.pfx';signed['OFD.xml']=xml(root);run(['inspect-archive',save('signed-refused',signed),'--rules','IMAGE_EXTENSION'],1)
 # Hundreds of opaque extensions consume the unchanged global issue limit.
 many=package([E.Element('{urn:test}x'+str(i))for i in range(4097)]);run(['inspect-archive',save('issue-budget',many),'--rules','IMAGE_EXTENSION'],1)
 ordinary=package([custom]);source,v=check('source',ordinary,'Warning',1);(w/'selected-report.json').write_text(json.dumps(v,indent=2)+'\n');run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf');old=PdfReader(R/'samples/documents/reference-digests/source.pdf');norm=lambda p:(p.extract_text()or'').replace('\n','').replace(' ','');assert len(pdf.pages)==4 and[norm(p)for p in pdf.pages]==[norm(p)for p in old.pages]
 run(['render',source,1,200,180,w/'source-preview.png']);assert Image.open(w/'source-preview.png').convert('RGB').tobytes()==Image.open(R/'samples/documents/view-preferences/source-preview.png').convert('RGB').tobytes()
 archive=dict(ordinary);root=E.fromstring(archive['OFD.xml']);root.set('DocType','OFD-A');archive['OFD.xml']=xml(root);d=E.fromstring(archive[doc])
 for el in list(d):
  if el.tag==q+'Permissions':d.remove(el)
 archive[doc]=xml(d);declared=save('declared-ofd-a',archive);full=run(['inspect-archive',declared],parse=True);assert next(r for r in full['Rules']if r['Rule']=='IMAGE_EXTENSION')['Status']=='Warning'and not full['FullConformanceChecked'];(w/'partial-report.json').write_text(json.dumps(full,indent=2)+'\n');run(['convert-pdf',declared,w/'denied.pdf'],1);assert not(w/'denied.pdf').exists()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[4,1,2])])));run(['merge-pages',plan,w/'extension-merge-refused.ofd',source],1);assert not(w/'extension-merge-refused.ofd').exists()
 control=save('merge-control',package());run(['merge-pages',plan,w/'merged.ofd',control]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf');assert[norm(p)for p in merged.pages]==[norm(pdf.pages[i-1])for i in[4,1,2]]
 assert not list((w/'clean').iterdir());report.update(passed=True,pinnedDirectChildPredicateMatchesIndependentXML=True,foreignAttributesAndNestedCanonicalWrappersNotClaimedChecked=True,allNamespaceAndPayloadTargetsRemainOpaque=True,protectedSignedDTDBudgetFailureNoPartialJSON=True,realChineseFourPagePDFTextAndNativePixelsExact=True,unknownImageExtensionsMergeRefusedWithoutOutput=True,canonicalResourceMergeOrderPassed=True,declaredOFDAPDFStillRefused=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
