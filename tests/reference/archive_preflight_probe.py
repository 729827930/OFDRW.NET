#!/usr/bin/env python3
"""Pinned-rule metadata oracle via independent ZIP/ElementTree, not full OFD-A validation.
Real clean-publish CLI, no Java runtime/network/certificate operation required.
"""
from pathlib import Path
import argparse,json,os,hashlib,subprocess,time,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];start=time.monotonic();report=dict(passed=False,scope='Original8 metadata scenarios under explicit legacy14rule selection; no full OFD-A compliance, full payload validation or cryptographic verification',independentOracle='Python ZIP/ElementTree, pypdf and Pillow; pinned Java inspected, not executed',commands=calls)
def save(name,parts):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',zipfile.ZIP_STORED)as z:
  for n,v in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),v)
 return f

def run(args,expected=0,parse=False):
 args=list(args)
 if args[0]=='inspect-archive'and '--rules'not in args:args+=['--rules','DOC_TYPE,SINGLE_DOC,PERMISSION,EXTENSION,NON_GOTO_ACTION,AUDIO_VIDEO,FONT_SUBSET,ATTACHMENT,IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE,OUTLINE_ACTION,ANNOTATION,IMAGE_EXTENSION']
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03}.stdout').write_bytes(r.stdout);(w/f'call-{i:03}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout

def xml(x):return E.tostring(x,encoding='utf-8',xml_declaration=True)
def change(parts,path,fn):
 v=dict(parts);node=E.fromstring(v[path]);fn(node);v[path]=xml(node);return v

def check(name,parts,violations=(),warnings=(),failed=(),rules=None):
 f=save(name,parts);before=hashlib.sha256(f.read_bytes()).hexdigest();v=run(['inspect-archive',f,*(['--rules',rules]if rules else[])],2 if violations or failed else 0,True);assert not v['FullConformanceChecked']and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and len(v['Rules'])==21 and len(v['NotImplementedRules'])==2;states={r['Rule']:r['Status']for r in v['Rules']};assert {k for k,x in states.items()if x=='Violated'}==set(violations)and{k for k,x in states.items()if x=='Warning'}==set(warnings)and{k for k,x in states.items()if x=='Failed'}==set(failed),(name,states);assert v['SelectedRulesPassed']==(not violations and not failed)and v['EvaluationCompleted']==(not failed);assert hashlib.sha256(f.read_bytes()).hexdigest()==before;return f,v
try:
 with zipfile.ZipFile(R/'samples/documents/reference-digests/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
 doc=E.fromstring(base['OFD.xml']).find(q+'DocBody').find(q+'DocRoot').text;parent=str(Path(doc).parent);source=save('source',base);archive=change(base,'OFD.xml',lambda n:n.set('DocType','OFD-A'));archive=change(archive,doc,lambda n:[n.remove(e)for e in list(n)if e.tag==q+'Permissions']);f,v=check('declared-ofd-a',archive);assert v['Usage']['XmlParts']>=2
 check('ordinary-ofd',base,('DOC_TYPE',),warnings=('PERMISSION',));check('selected-root',base,rules='SINGLE_DOC')
 multi=change(archive,'OFD.xml',lambda n:n.append(E.fromstring(E.tostring(n.find(q+'DocBody')))));check('multi',multi,('SINGLE_DOC',))
 def extras(n):E.SubElement(n,q+'Permissions');E.SubElement(n,q+'Extensions').text='https://invalid.example/DO-NOT-OPEN'
 check('warnings',change(archive,doc,extras),warnings=('PERMISSION','EXTENSION'))
 def action(n,op):E.SubElement(E.SubElement(n,q+'Actions'),q+'Action',Event='CLICK').append(E.Element(q+op))
 check('external-action',change(archive,doc,lambda n:action(n,'URI')),('NON_GOTO_ACTION',));check('goto',change(archive,doc,lambda n:action(n,'Goto')));outside=dict(archive);outside['UNREFERENCED-Page.xml']=b'<not-in-scope><URI>https://invalid.example/no-access</URI></not-in-scope>';check('page-outside-scope',outside)
 resource=E.Element(q+'Res',BaseLoc='../Assets');fonts=E.SubElement(resource,q+'Fonts');font=E.SubElement(fonts,q+'Font',ID='98765');E.SubElement(font,q+'FontFile').text='opaque.bin';E.SubElement(E.SubElement(resource,q+'MultiMedias'),q+'MultiMedia',ID='98766',Type='Audio')
 def resref(n):
  common=n.find(q+'CommonData')
  for e in list(common):
   if e.tag in[q+'PublicRes',q+'DocumentRes']:common.remove(e)
  E.SubElement(common,q+'PublicRes').text='Archive/Res.xml'
 resourceparts=change(archive,doc,resref);resourceparts[parent+'/Archive/Res.xml']=xml(resource);resourceparts[parent+'/Assets/opaque.bin']=b'OPAQUE_FONT97_NOT_A_FONT'
 check('resource-audio',resourceparts,('AUDIO_VIDEO',));missing=dict(resourceparts);del missing[parent+'/Assets/opaque.bin'];check('font-missing',missing,('AUDIO_VIDEO','FONT_SUBSET'))
 corrupt=dict(resourceparts);del corrupt[parent+'/Archive/Res.xml'];check('resource-index-missing',corrupt,failed=('AUDIO_VIDEO','FONT_SUBSET','IMAGE_FORMAT','COLOR_SPACE','COLOR_PROFILE','IMAGE_EXTENSION'))
 resource.find(q+'MultiMedias').clear();resourceparts[parent+'/Archive/Res.xml']=xml(resource);opaque,v=check('opaque-font',resourceparts);raw=opaque.read_bytes();marker=b'OPAQUE_FONT97_NOT_A_FONT';pos=raw.index(marker);raw=raw[:pos]+b'X'+raw[pos+1:];crc=w/'opaque-crc.ofd';crc.write_bytes(raw);assert run(['inspect-archive',crc],parse=True)['SelectedRulesPassed'];
 try:
  with zipfile.ZipFile(crc)as z:z.read(parent+'/Assets/opaque.bin')
 except zipfile.BadZipFile:pass
 else:raise AssertionError('Independent CRC oracle did not reject opaque payload')
 def attachment(n):E.SubElement(n,q+'Attachments').text='Archive/Attachments.xml'
 attached=change(archive,doc,attachment);index=E.Element(q+'Attachments');entry=E.SubElement(index,q+'Attachment',ID='asset97',Name='中文说明.txt',Format='TXT');E.SubElement(entry,q+'FileLoc').text='NOT-OPENED.bin';attached[parent+'/Archive/Attachments.xml']=xml(index);check('attachment-txt',attached);entry.set('Format','PDF');attached[parent+'/Archive/Attachments.xml']=xml(index);check('attachment-pdf',attached,('ATTACHMENT',))
 signed=change(archive,'OFD.xml',lambda n:E.SubElement(n.find(q+'DocBody'),q+'Signatures'));run(['inspect-archive',save('signed-declaration',signed)],1)
 for ids in['DOC_TYPE,DOC_TYPE','doc_type','EXTERNAL_RESOURCE',''] :run(['inspect-archive',source,'--rules',ids],1)
 for name,data in [('foreign',b'<OFD DocType="OFD-A"/>'),('dtd',b'<!DOCTYPE OFD [<!ENTITY e SYSTEM "file:///DO-NOT-READ">]><OFD>&e;</OFD>')]:
  bad=dict(base);bad['OFD.xml']=data;run(['inspect-archive',save(name,bad)],1)
 run(['convert-pdf',source,w/'source.pdf']);pdf=PdfReader(w/'source.pdf');assert len(pdf.pages)==4 and any('中文'in(p.extract_text()or'')for p in pdf.pages);assert(w/'source.pdf').read_bytes()==(R/'samples/documents/reference-digests/source.pdf').read_bytes();run(['render',source,1,200,180,w/'source.png']);assert Image.open(w/'source.png').convert('RGB').tobytes()==Image.open(R/'samples/documents/view-preferences/source-preview.png').convert('RGB').tobytes()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,document=1,pages=[2,1]),dict(source=1,document=1,pages=[4])])));run(['merge-pages',plan,w/'merged.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);mp=PdfReader(w/'merged.pdf');assert len(mp.pages)==3
 def text(p):return(p.extract_text()or'').replace('\n','').replace(' ','')
 assert[text(p)for p in mp.pages]==[text(pdf.pages[i-1])for i in[2,1,4]]
 run(['inspect-archive',w/'merged.ofd','--rules','SINGLE_DOC']);run(['inspect-archive',source,'--rules','SINGLE_DOC']);assert not list((w/'clean').iterdir());report.update(passed=True,allInputsUnchanged=True,metadataPayloadCRCDeliberatelyNotRead=True,originalCJKPDFAndNativeExact=True,mergedSelectedPageOrderIndependentPDFTextExact=True,fullConformanceClaimed=False,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
