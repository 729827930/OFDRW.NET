#!/usr/bin/env python3
"""Independent bounded physical-page declaration oracle plus real CJK CLI flows.

Pinned predicates are reproduced on independent XML nodes; standard Content/Layer
traversal is an explicit adaptation of upstream's direct-Page-only selection.
"""
from pathlib import Path
import argparse,hashlib,json,os,posixpath,subprocess,time,zipfile,copy,struct,shutil
import xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);rules=['TEXT_SIZE','TEXT_HSCALE','IMAGE_INTERPOLATE','PAGEBLOCK_DEPTH'];calls=[];cases=[];start=time.monotonic()
with zipfile.ZipFile(R/'samples/documents/archive-preflight/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
body=E.fromstring(base['OFD.xml']).find(q+'DocBody');docpart=body.find(q+'DocRoot').text;doc=E.fromstring(base[docpart]);pageparts=[posixpath.normpath(posixpath.join(posixpath.dirname(docpart),e.get('BaseLoc')))for e in doc.find(q+'Pages')];first=pageparts[0]
def xml(n):return E.tostring(n,encoding='utf-8',xml_declaration=True)
def save(label,parts):
 f=w/(label+'.ofd')
 with zipfile.ZipFile(f,'x',compression=zipfile.ZIP_STORED)as z:
  for n,b in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b)
 return f
def run(args,expected=0,parse=False):
 args=list(map(str,args));r=subprocess.run([str(exe),*args],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=args,exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout
def local_nodes(page):
 def objects(children,depth):
  for n in children:
   name=n.tag.removeprefix(q)
   assert name in ['PageBlock','TextObject','ImageObject','PathObject','CompositeObject']
   d=depth+(name=='PageBlock');yield n,d
   if name=='PageBlock':yield from objects(n,d)
 for n in page:
  name=n.tag.removeprefix(q)
  if name=='Content':
   for layer in n:
    assert layer.tag==q+'Layer';yield from objects(layer,0)
  elif name in ['PageBlock','TextObject','ImageObject','PathObject','CompositeObject']:yield from objects([n],0)
  else:assert name in ['Area','Template','PageRes','Actions']
def oracle(parts):
 counts=dict.fromkeys(rules,0)
 for path in pageparts:
  for n,depth in local_nodes(E.fromstring(parts[path])):
   name=n.tag.removeprefix(q)
   if name=='PageBlock'and depth==4:counts['PAGEBLOCK_DEPTH']+=1
   if name=='ImageObject'and n.get('Interpolate','').lower()=='true':counts['IMAGE_INTERPOLATE']+=1
   if name=='TextObject':
    if not n.get('Size'):counts['TEXT_SIZE']+=1
    raw=n.get('CTM')
    if raw:
     v=list(map(float,raw.split()));assert len(v)==6
     if abs(v[1])<1e-6 and abs(v[2])<1e-6 and abs(v[3]-1)<1e-6 and abs(v[0]-1)>1e-6 and not n.get('HScale'):counts['TEXT_HSCALE']+=1
 return counts
def inspect(label,parts,selected=None,failed=False):
 f=save(label,parts);before=hashlib.sha256(f.read_bytes()).hexdigest();counts=oracle(parts)if not failed else None;expected=2 if failed or counts['PAGEBLOCK_DEPTH']and selected is None else 0;v=run(['inspect-archive',f,'--rules',','.join(selected or rules)],expected,True);assert len(v['Rules'])==23 and len(v['NotImplementedRules'])==0 and not v['FullConformanceChecked']and v['CryptographicSignatureStatus']=='NOT_VERIFIED'
 for id in selected or rules:
  result=next(x for x in v['Rules']if x['Rule']==id)
  if failed:assert result['Status']=='Failed'
  else:assert len(result['Issues'])==counts[id]and result['Status']==('Violated'if counts[id]and id=='PAGEBLOCK_DEPTH'else'Warning'if counts[id]else'Passed'),(label,id,result,counts)
 assert hashlib.sha256(f.read_bytes()).hexdigest()==before;cases.append(dict(label=label,counts=counts,failed=failed));return f,v
def page(parts,element):parts=dict(parts);parts[first]=xml(element);return parts
def physical(children):root=E.Element(q+'Page');content=E.SubElement(root,q+'Content');layer=E.SubElement(content,q+'Layer',ID='70000');layer.extend(children);return root
def text(size='3',ctm=None,hscale=None):
 n=E.Element(q+'TextObject',ID='70001')
 if size is not None:n.set('Size',size)
 if ctm is not None:n.set('CTM',ctm)
 if hscale is not None:n.set('HScale',hscale)
 return n
try:
 for label,size,ctm,hscale,raw in [('missing',None,'2 0 0 1 0 0',None,'true'),('empty','','-2 0 0 1 7 -8','','TRUE'),('blank',' ','2 0 0 1 0 0',' ',' true '),('epsilon','3','2 0.000001 0 1 0 0',None,'false'),('y-scale','3','2 0 0 2 0 0',None,'1')]:
  img=E.Element(q+'ImageObject',ID='70002',Interpolate=raw);inspect(label,page(base,physical([text(size,ctm,hscale),img])))
 for depth in [1,3,4,5,12]:
  block=text()
  for i in range(depth):parent=E.Element(q+'PageBlock',ID=str(71000+i));parent.append(block);block=parent
  inspect('depth-'+str(depth),page(base,physical([block])))
 # Pinned direct Page diagnostic remains available, without claiming schema validity.
 direct=E.Element(q+'Page');direct.append(text(None,'2 0 0 1 0 0'));inspect('pinned-direct',page(base,direct))
 for i,raw in enumerate(['2 0 0 1 0','NaN 0 0 1 0 0','Infinity 0 0 1 0 0','1e999 0 0 1 0 0']):inspect('bad-ctm-'+str(i),page(base,physical([text(ctm=raw)])),['TEXT_HSCALE'],True)
 for i,raw in enumerate([b'<Page/>',b'<!DOCTYPE Page [<!ENTITY x SYSTEM "file:///DO-NOT-READ">]><Page xmlns="http://www.ofdspec.org/2016">&x;</Page>']):
  parts=dict(base);parts[first]=raw;inspect('bad-xml-'+str(i),parts,failed=True)
 wrapper=E.Element(q+'Wrapper');wrapper.append(text());inspect('unknown-container',page(base,physical([wrapper])),failed=True)
 # Every part remains opaque when no physical-page rule is selected.
 parts=dict(base);del parts[first];f=save('missing-physical-page',parts);v=run(['inspect-archive',f,'--rules','SINGLE_DOC'],parse=True);assert v['SelectedRulesPassed'];run(['inspect-archive',f,'--rules','TEXT_SIZE'],2,True)
 # Aggregate issue budget: no partial JSON and no crash.
 f=save('issue-budget',page(base,physical([text(None)for _ in range(257)])));run(['inspect-archive',f,'--rules','TEXT_SIZE'],1)
 # Real searchable Chinese source: group a physical layer into depth3; rendering must retain exact order/geometry.
 baseline=save('source',base);parts=dict(base);root=E.fromstring(parts[first]);layer=root.find(q+'Content').find(q+'Layer');children=list(layer)
 for child in children:layer.remove(child)
 parent=layer
 for i in range(3):parent=E.SubElement(parent,q+'PageBlock',ID=str(900000+i))
 parent.extend(children);parts[first]=xml(root);d=E.fromstring(parts[docpart]);d.find(q+'CommonData').find(q+'MaxUnitID').text='900010';parts[docpart]=xml(d);grouped,v=inspect('grouped-source',parts);assert v['SelectedRulesPassed']
 run(['convert-pdf',baseline,w/'baseline.pdf']);run(['convert-pdf',grouped,w/'grouped.pdf']);b=PdfReader(w/'baseline.pdf');g=PdfReader(w/'grouped.pdf');assert len(b.pages)==len(g.pages)>=3;assert [p.extract_text()for p in b.pages]==[p.extract_text()for p in g.pages]and any(ord(c)>127 for p in g.pages for c in p.extract_text())
 cairo=shutil.which('pdftocairo');assert cairo
 for name in ['baseline','grouped']:
  args=[cairo,'-png','-scale-to-x','240','-scale-to-y','200',str(w/(name+'.pdf')),str(w/(name+'-pdf'))];r=subprocess.run(args,capture_output=True,timeout=120);calls.append(dict(kind='independentPDFRenderer',args=args,exitCode=r.returncode,expected=0,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==0
 for i in range(1,len(g.pages)+1):
  assert Image.open(w/f'baseline-pdf-{i}.png').convert('RGBA').tobytes()==Image.open(w/f'grouped-pdf-{i}.png').convert('RGBA').tobytes()
 for i in range(1,len(g.pages)+1):
  run(['render',baseline,i,240,200,w/f'b-{i}.png']);run(['render',grouped,i,240,200,w/f'g-{i}.png']);assert Image.open(w/f'b-{i}.png').convert('RGBA').tobytes()==Image.open(w/f'g-{i}.png').convert('RGBA').tobytes()
 # Actual page duplicate/move and selection merge preserve text and the page diagnostics.
 edit=w/'edit.json';edit.write_text(json.dumps(dict(operations=[dict(action='duplicate',page=1,before=2)],modificationDate='2026-11-01')))
 run(['edit-ofd',edit,w/'edited.ofd',grouped]);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);edited=PdfReader(w/'edited.pdf');assert[p.extract_text()for p in edited.pages]==[g.pages[0].extract_text(),*[p.extract_text()for p in g.pages]]
 order=[len(g.pages),1,2,1];plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=order)])));run(['merge-pages',plan,w/'merged.ofd',grouped]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf');assert[p.extract_text()for p in merged.pages]==[g.pages[i-1].extract_text()for i in order]
 for name in ['edited','merged']:
  v=run(['inspect-archive',w/(name+'.ofd'),'--rules',','.join(rules)],parse=True);assert v['SelectedRulesPassed']
 run(['convert-pdf',grouped,w/'grouped.pdf'],1)
 report=dict(passed=True,scope='23 bounded archive diagnostic IDs; physical pages only, not fullOFD-A, effective transforms or complete schema validation',upstreamDirectPageSelectorLimitationExplicit=True,commands=calls,cases=cases,realChinesePages=len(g.pages),independentPDFTextExact=True,actualDuplicateAndSelectionMergeTextOrderExact=True,original240x200NativeBytesExact=True,independentCairo240x200BeforeAfterBytesExact=True,oldVisualFalseGatesNotReplaced=True,signatureStatus='NOT_VERIFIED',elapsedSeconds=time.monotonic()-start);(w/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,cases=len(cases),commands=len(calls),pages=len(g.pages))))
except BaseException:
 (w/'failure.json').write_text(json.dumps(dict(passed=False,commands=calls,cases=cases,elapsedSeconds=time.monotonic()-start),indent=2)+'\n');raise
