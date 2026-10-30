#!/usr/bin/env python3
"""Real CJK metadata -> exact XML/PDF, explicit merge policy, editing and bounded failure."""
import argparse, json, subprocess, os, copy, zipfile, hashlib, io
from pathlib import Path
import xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image

p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir()
pub=a.published.resolve()/'Ofdrw.Cli';base=root/'samples/documents/compatibility-cmaps';q='{http://www.ofdspec.org/2016}'
env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'}
report={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'environment':env,'platform':'Debian13linux-x64','windowsTested':False,'macosTested':False,'guiTested':False}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(pub),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180)
 report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def save(name,value):
 p=w/(name+'.json');p.write_text(json.dumps(value,ensure_ascii=True,indent=2)+'\n');return p
def xmlbytes(x):return E.tostring(x,encoding='utf-8',xml_declaration=True).replace(b'\r',b'&#13;')
def write_zip(target,payload):
 with zipfile.ZipFile(target,'x',compression=zipfile.ZIP_DEFLATED)as z:
  for name,data in payload.items():
   info=zipfile.ZipInfo(name,(1980,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED;z.writestr(info,data)
def contents(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def info(path,document=0):return E.fromstring(contents(path)['OFD.xml']).findall(q+'DocBody')[document].find(q+'DocInfo')
def values(x):
 return {'subject':None if x.find(q+'Subject')is None else x.find(q+'Subject').text or'','abstract':None if x.find(q+'Abstract')is None else x.find(q+'Abstract').text or'',
 'keywords':None if x.find(q+'Keywords')is None else [c.text or''for c in x.find(q+'Keywords')],
 'customData':None if x.find(q+'CustomDatas')is None else [{'name':c.attrib['Name'],'value':c.text or''}for c in x.find(q+'CustomDatas')]}
def rgb(path):
 im=Image.open(path).convert('RGB');return im.size,im.tobytes()
def text(path):return [''.join((p.extract_text()or'').split())for p in PdfReader(path).pages]
def pdf_metadata(path,expected,index=0):
 pdf=PdfReader(path);raw=pdf.metadata['/OfdDocumentInfo'+str(index)];assert values(E.fromstring(raw))==expected
 if index==0:assert pdf.metadata['/Subject']==expected['subject']and pdf.metadata['/Keywords']==', '.join(expected['keywords'])
 return len(pdf.pages)
try:
 metadata={'title':'中文业务元数据 <>&','author':'OFDRW.NET owned sample','subject':' 主题\r\n & <topic> 𠀀 ','abstract':'摘要\n第二行\r尾行\r\n','keywords':['  中文  ','重复','重复','a,b','\u00a0','𠀀','line\r\nend'],
 'customData':[{'name':'case/id','value':'owned-example-60'},{'name':'x','value':' first '},{'name':'x','value':'second'},{'name':'X','value':'THIRD'},{'name':'空','value':''},{'name':'对象','value':'<plain> & 𠀀\r\n'},{'name':'line\tname','value':' tab\tvalue '} ]}
 expected={k:metadata[k]for k in ['subject','abstract','keywords','customData']};plan=save('metadata',{'modificationDate':'2026-10-30','metadata':metadata,'operations':[]})
 run(['edit-ofd',plan,w/'source.ofd',base/'source.ofd']);view=json.loads(run(['inspect-metadata',w/'source.ofd']).stdout);save('source-info',view)
 for key,val in expected.items():
  actual=view['Info'][key[0].upper()+key[1:]]
  if key=='customData':actual=[{'name':e['Name'],'value':e['Value']}for e in actual]
  assert actual==val
 assert not view['DeclaredSignatures']and not view['SignatureVerificationPerformed'];assert values(info(w/'source.ofd'))==expected
 assert info(w/'source.ofd').find(q+'DocID').text!=info(base/'source.ofd').find(q+'DocID').text
 run(['convert-pdf',w/'source.ofd',w/'source.pdf']);assert pdf_metadata(w/'source.pdf',expected)==3;run(['render',w/'source.ofd',1,240,180,w/'source.png']);assert rgb(w/'source.png')==rgb(base/'preview.png');assert text(w/'source.pdf')==text(base/'source.pdf')
 report.update(sourcePages=3,exactUnicodeWhitespaceCRLFAndDuplicateValues=True,sourceMetadataViewExact=True,sourceNativeUnchanged=True,sourcePDFOrderedTextUnchanged=True)
 edited=copy.deepcopy(metadata);edited['subject']=' 第二来源主题 𠀀\r ';edited['customData'][1]['value']=' edited first '
 edit=save('edit',{'modificationDate':'2026-10-30','metadata':{'subject':edited['subject'],'customData':edited['customData']},'operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]})
 run(['edit-ofd',edit,w/'edited.ofd',w/'source.ofd']);edited_expected={k:edited[k]for k in expected};assert values(info(w/'edited.ofd'))==edited_expected
 run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);assert pdf_metadata(w/'edited.pdf',edited_expected)==4;run(['render',w/'edited.ofd',2,180,240,w/'rotated.png']);assert Image.open(w/'source.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes()
 run(['merge-ofd',w/'default-merge.ofd',w/'source.ofd',w/'edited.ofd'],1);assert not(w/'default-merge.ofd').exists()
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd','--metadata-source','2']);assert values(info(w/'merged.ofd'))==edited_expected
 run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert pdf_metadata(w/'merged.pdf',edited_expected)==7;assert text(w/'merged.pdf')==text(w/'source.pdf')+text(w/'edited.pdf');run(['render',w/'merged.ofd',1,240,180,w/'merged.png']);assert rgb(w/'merged.png')==rgb(w/'source.png')
 assert info(w/'merged.ofd').find(q+'DocID').text not in [info(w/n).find(q+'DocID').text for n in ['source.ofd','edited.ofd']]
 report.update(editedPages=4,mergedPages=7,mergeExplicitSelectedMetadataExact=True,defaultMergeImplicitLossRefused=True,nativeRotateMergeStrictZero=True)
 # Two actual document bodies retain separate Info XML and first-selected display metadata.
 one=contents(w/'source.ofd');two=contents(w/'edited.ofd');tree=E.fromstring(one['OFD.xml']);other=E.fromstring(two['OFD.xml']).find(q+'DocBody');other.find(q+'DocRoot').text='Other/'+other.find(q+'DocRoot').text;tree.append(other);one['OFD.xml']=xmlbytes(tree)
 one.update({'Other/'+name:data for name,data in two.items()if name!='OFD.xml'});write_zip(w/'multi.ofd',one)
 view=json.loads(run(['inspect-metadata',w/'multi.ofd',2]).stdout);assert view['Info']['Subject']==edited['subject'];save('second-info',view)
 run(['convert-pdf',w/'multi.ofd',w/'multi.pdf']);assert pdf_metadata(w/'multi.pdf',expected)==7;assert values(E.fromstring(PdfReader(w/'multi.pdf').metadata['/OfdDocumentInfo1']))==edited_expected
 run(['merge-ofd',w/'selected-document.ofd',w/'multi.ofd','--metadata-source','1:2']);assert values(info(w/'selected-document.ofd'))==edited_expected
 report['multipleDocumentMetadataIndependentAndExplicitDocumentSelection']=True
 # Clearing uses absent fields; explicit empty collections remain present in another output.
 for label,patch in [('clear',{'subject':None,'abstract':None,'keywords':None,'customData':None}),('empty',{'subject':'','abstract':'','keywords':[],'customData':[]})]:
  plan=save(label,{'modificationDate':'2026-10-30','metadata':patch,'operations':[]});run(['edit-ofd',plan,w/(label+'.ofd'),w/'source.ofd']);assert values(info(w/(label+'.ofd')))==patch
 report['absentVersusPresentEmptyPreserved']=True
 for tool in ['pdftocairo','pdftoppm']:
  for label,path in [('source',w/'source.pdf'),('control',base/'source.pdf')]:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','180',path,w/(tool+'-'+label)],external=True)
  assert rgb(w/(tool+'-source.png'))==rgb(w/(tool+'-control.png'))
 report['sameRendererBodyControlsAll43200PixelsExact']=True
 # Strict whole metadata validation precedes opening even a missing input.
 bads=[{'subject':'x'*4097},{'abstract':'a'*16385},{'keywords':['x']*129},{'customData':[{'name':'n','value':''}]*65},{'keywords':['ok','\ud800']},{'customData':[{'name':'ok','value':'ok'},{'name':'bad','value':'\ud800'}]},{'keywords':['x'*4096]*8,'subject':'x'},{'customData':[{'name':'','value':''}]},{'customData':[{'name':'n','value':None}]}]
 for i,patch in enumerate(bads):
  plan=save('bad-plan-'+str(i),{'modificationDate':'2026-10-30','metadata':patch,'operations':[]});out=w/('bad-plan-'+str(i)+'.ofd');v=run(['edit-ofd',plan,out,w/'missing-input.ofd'],1);assert 'missing-input.ofd'not in v.stderr and not out.exists()
 for value in ['0','2','1:0','1:3','1:2:3','-1','true']:
  out=w/('bad-selector-'+str(len(report['checks']))+'.ofd');run(['merge-ofd',out,w/'source.ofd','--metadata-source',value],1);assert not out.exists()
 # Unsupported document metadata is not silently ignored by the new inspection/edit API.
 payload=contents(w/'source.ofd');tree=E.fromstring(payload['OFD.xml']);tree.find(q+'DocBody/'+q+'DocInfo').append(E.Element(q+'Cover'));payload['OFD.xml']=xmlbytes(tree);write_zip(w/'unsupported.ofd',payload)
 run(['inspect-metadata',w/'unsupported.ofd'],1);run(['edit-ofd',w/'clear.json',w/'unsupported-output.ofd',w/'unsupported.ofd'],1);assert not(w/'unsupported-output.ofd').exists()
 # Signed inputs remain rejected by edits, merge, native and PDF; no certificate/key/signature payload exists.
 payload=contents(w/'source.ofd');tree=E.fromstring(payload['OFD.xml']);sign=E.SubElement(tree.find(q+'DocBody'),q+'Signatures');sign.text='not-read.xml';payload['OFD.xml']=xmlbytes(tree);write_zip(w/'declared-signature.ofd',payload)
 view=json.loads(run(['inspect-metadata',w/'declared-signature.ofd']).stdout);assert view['DeclaredSignatures']and not view['SignatureVerificationPerformed']
 for args,target in [(['edit-ofd',w/'clear.json',w/'signed-edit.ofd',w/'declared-signature.ofd'],w/'signed-edit.ofd'),(['merge-ofd',w/'signed-merge.ofd',w/'declared-signature.ofd','--metadata-source','1'],w/'signed-merge.ofd'),(['convert-pdf',w/'declared-signature.ofd',w/'signed.pdf'],w/'signed.pdf'),(['render',w/'declared-signature.ofd',1,240,180,w/'signed.png'],w/'signed.png')]:run(args,1);assert not target.exists()
 report.update(functionalPassed=True,allInvalidMetadataPlansRejectedBeforeSourceOpen=True,signedInputRejectionsRetained=True,scope='Bounded exact plain metadata and explicit output policy. Full per-document ordered XML in PDF; standard Keywords is a display string, not a reversible list. No DocUsage/Cover/general metadata/signature or visual parity completion claim.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
