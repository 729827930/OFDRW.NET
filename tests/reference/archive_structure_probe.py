#!/usr/bin/env python3
"""Independent annotation/outline metadata oracle and real published CJK workflows."""
from pathlib import Path
import argparse,hashlib,json,os,posixpath,subprocess,time,zipfile,shutil,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];start=time.monotonic();report=dict(passed=False,commands=calls,scope='legacy14 checks; current23 bounded bounded checks, no OFD-A/appearance/signature conformance',oracle='Independent Python ZIP/XML getter semantics and pypdf navigation/text')
with zipfile.ZipFile(R/'samples/documents/text-annotations/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(base['OFD.xml']).find(q+'DocBody').find(q+'DocRoot').text;parent=posixpath.dirname(doc);d=E.fromstring(base[doc]);indexpart=posixpath.normpath(posixpath.join(parent,d.find(q+'Annotations').text.lstrip('/')))if not d.find(q+'Annotations').text.startswith('/')else d.find(q+'Annotations').text[1:];index=E.fromstring(base[indexpart]);pageparts=[posixpath.normpath(posixpath.join(posixpath.dirname(indexpart),x.find(q+'FileLoc').text))if not x.find(q+'FileLoc').text.startswith('/')else x.find(q+'FileLoc').text[1:]for x in index];first=pageparts[0];firstid=d.find(q+'Pages').find(q+'Page').get('ID');asciiwhite=''.join(map(chr,range(33)))
def xml(n):return E.tostring(n,encoding='utf-8',xml_declaration=True)
def change(parts,path,fn):
 parts=dict(parts);n=E.fromstring(parts[path]);fn(n);parts[path]=xml(n);return parts

def save(name,parts):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',compression=zipfile.ZIP_STORED)as z:
  for n,b in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b)
 return f

def run(args,expected=0,parse=False):
 args=list(args)
 if args[0]=='inspect-archive'and '--rules'not in args:args+=['--rules','DOC_TYPE,SINGLE_DOC,PERMISSION,EXTENSION,NON_GOTO_ACTION,AUDIO_VIDEO,FONT_SUBSET,ATTACHMENT,IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE,OUTLINE_ACTION,ANNOTATION,IMAGE_EXTENSION']
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1200]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout

def inspect(name,parts,expected=0,selected=None):
 f=save(name,parts);before=hashlib.sha256(f.read_bytes()).hexdigest();v=run(['inspect-archive',f,*(['--rules',selected]if selected else[])],expected,True);assert not v['FullConformanceChecked']and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and len(v['Rules'])==23 and len(v['NotImplementedRules'])==0;assert hashlib.sha256(f.read_bytes()).hexdigest()==before;return f,v

def rule(v,n):return next(x for x in v['Rules']if x['Rule']==n)
def annotation_warnings(parts):
 count=0
 for name in pageparts:
  for n in E.fromstring(parts[name]):
   for flag,default in[('ReadOnly',True),('NoZoom',False),('NoRotate',False)]:
    text=n.get(flag);value=default if text is None or not text.strip(asciiwhite)else text.lower()=='true'
    if not value:count+=1
   ap=n.find(q+'Appearance')
   if ap is not None and ap.find(q+'PageBlock')is not None:count+=1
 return count
try:
 archive=change(base,'OFD.xml',lambda n:n.set('DocType','OFD-A'));f,v=inspect('declared-archive',archive);expected=annotation_warnings(archive);assert expected>0 and len(rule(v,'ANNOTATION')['Issues'])==expected and rule(v,'ANNOTATION')['Status']=='Warning';report['sourceAnnotationWarnings']=expected
 for label,raw in[('true','true'),('mixed','TRUE'),('spaced',' true '),('blank',' \t'),('false','false'),('one','1'),('nbsp','\u00a0')]:
  parts=dict(archive)
  for name in pageparts:
   def flags(root):
    for n in root:
     n.set('ReadOnly',raw);n.set('NoZoom','true');n.set('NoRotate','true')
   parts=change(parts,name,flags)
  f,v=inspect('flags-'+label,parts);assert len(rule(v,'ANNOTATION')['Issues'])==annotation_warnings(parts)
 # Direct PageBlock warning is a presence check, not recursive appearance validation.
 for label,direct in[('direct',True),('deeper-only',False)]:
  parts=dict(archive)
  def block(root):
   n=root.find(q+'Annot');ap=n.find(q+'Appearance');ap.clear();host=ap if direct else E.SubElement(ap,q+'Wrapper');E.SubElement(host,q+'PageBlock')
  parts=change(parts,first,block);f,v=inspect('blocks-'+label,parts);assert len(rule(v,'ANNOTATION')['Issues'])==annotation_warnings(parts)
 # Precise associations/missing parts fail rather than swallowed empty results.
 for label,value in[('unknown','4294967295'),('zero','0'),('bad','abc')]:
  parts=change(archive,indexpart,lambda n:n[0].set('PageID',value));f,v=inspect('association-'+label,parts,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 parts=change(archive,indexpart,lambda n:n.append(E.fromstring(E.tostring(n[0]))));f,v=inspect('duplicate-index',parts,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 missing=dict(archive);del missing[first];f,v=inspect('missing-annotation-part',missing,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 for label,path in[('escape','../../../../outside.xml'),('uri','https://invalid.example/no-access'),('cycle',posixpath.basename(indexpart))]:
  parts=change(archive,indexpart,lambda n:n[0].find(q+'FileLoc').__setattr__('text',path));f,v=inspect('location-'+label,parts,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 # Index not traversed when explicitly selecting only a root rule.
 f,v=inspect('skipped-bad-annotation',missing,selected='SINGLE_DOC');assert rule(v,'ANNOTATION')['Status']=='Skipped'
 def action(op,nested=False):
  outlines=E.Element(q+'Outlines');o=E.SubElement(outlines,q+'OutlineElem',Title='中文 offline')
  if nested:o=E.SubElement(o,q+'OutlineElem',Title='nested not in pinned rule')
  operation=E.SubElement(E.SubElement(E.SubElement(o,q+'Actions'),q+'Action',Event='CLICK'),q+op)
  if op=='Goto':E.SubElement(operation,q+'Dest',Type='Fit',PageID=firstid)
  return outlines
 for op in['Goto','URI','Launch','Sound']:
  parts=change(archive,doc,lambda n:n.append(action(op)));f,v=inspect('outline-'+op,parts,0 if op=='Goto'else 2);assert rule(v,'OUTLINE_ACTION')['Status']==('Passed'if op=='Goto'else'Violated')
 parts=change(archive,doc,lambda n:n.append(action('URI',True)));f,v=inspect('nested-outline-outside-scope',parts);assert rule(v,'OUTLINE_ACTION')['Status']=='Passed'
 # Late issue exhaustion aborts entire JSON, no pretend selected-rule pass.
 many=dict(archive);root=E.Element(q+'PageAnnot')
 for i in range(130):E.SubElement(root,q+'Annot',ID=str(990000+i))
 many[first]=xml(root);run(['inspect-archive',save('issue-budget',many)],1)
 foreign=dict(archive);foreign[first]=b'<PageAnnot/>';f,v=inspect('foreign',foreign,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 dtd=dict(archive);dtd[first]=b'<!DOCTYPE PageAnnot [<!ENTITY e SYSTEM "file:///DO-NOT-READ">]><PageAnnot>&e;</PageAnnot>';f,v=inspect('dtd',dtd,2);assert rule(v,'ANNOTATION')['Status']=='Failed'
 # Real Chinese source with supported annotations and a valid top-level outline.
 ordinary=change(base,doc,lambda n:n.append(action('Goto')));source=save('structure-source',ordinary);archive=change(ordinary,'OFD.xml',lambda n:n.set('DocType','OFD-A'));declared,v=inspect('structure-declared-ofd-a',archive);(w/'partial-report.json').write_text(json.dumps(v,indent=2)+'\n');assert rule(v,'ANNOTATION')['Status']=='Warning';run(['convert-pdf',source,w/'structure-source.pdf','--flatten-annotations']);pdf=PdfReader(w/'structure-source.pdf');assert len(pdf.pages)>0 and any('中文'in(p.extract_text()or'')for p in pdf.pages)and pdf.outline;assert pdf.get_destination_page_number(pdf.outline[0])==0
 run(['convert-pdf',R/'samples/documents/text-annotations/source.ofd',w/'baseline.pdf','--flatten-annotations']);oracle=shutil.which('pdftoppm');assert oracle;oracle_calls=[]
 for label,file in[('new',w/'structure-source.pdf'),('baseline',w/'baseline.pdf')]:
  cmd=[oracle,'-r','72','-png',str(file),str(w/(label+'-render'))];r=subprocess.run(cmd,capture_output=True,timeout=120);(w/(label+'-oracle.stderr')).write_bytes(r.stderr);assert r.returncode==0;oracle_calls.append(dict(args=cmd,exitCode=0))
 newimages=sorted(w.glob('new-render-*.png'));oldimages=sorted(w.glob('baseline-render-*.png'));assert len(newimages)==len(oldimages)==len(pdf.pages)
 for x,y in zip(newimages,oldimages):assert Image.open(x).convert('RGB').tobytes()==Image.open(y).convert('RGB').tobytes()
 report['independentPDFPixelsExactToCurrentSameContentBaseline']=True;report['independentRenderOracleCalls']=oracle_calls
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[1]),dict(source=1,pages=[1])])));run(['merge-pages',plan,w/'merged.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations']);merged=PdfReader(w/'merged.pdf');assert len(merged.pages)==2;norm=lambda p:(p.extract_text()or'').replace('\n','').replace(' ','');assert norm(merged.pages[0])==norm(merged.pages[1])==norm(pdf.pages[0]);v=run(['inspect-archive',w/'merged.ofd','--rules','ANNOTATION,OUTLINE_ACTION'],parse=True);assert v['SelectedRulesPassed']and rule(v,'ANNOTATION')['Status']=='Warning';run(['convert-pdf',declared,w/'unsupported-ofda.pdf','--flatten-annotations'],1);assert not(w/'unsupported-ofda.pdf').exists()
 assert not list((w/'clean').iterdir());report.update(passed=True,flagsMatchedIndependentGetterOracle=True,topLevelOnlyOutlineScopeDemonstrated=True,missingMalformedAssociationsRefused=True,lateBudgetNoPartialJSON=True,ChineseFlattenedPDFAndOutlineIndependent=True,mergedDuplicatePagesKeepAnnotationText=True,declaredOFDAPDFConversionStillRefused=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='commands'}))
