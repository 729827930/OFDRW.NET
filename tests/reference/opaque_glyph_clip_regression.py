#!/usr/bin/env python3
"""Original105 zero gate/current replay; byte-preserving Glyph Group ablation.
--reuse checks this run's completed outputs without rerunning CLI/render processes.
No SDK, network or browser. Not a full AWT/PDF conformance checker.
"""
import argparse,hashlib,io,json,os,platform,posixpath,re,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--work',type=Path,required=True);p.add_argument('--reuse',action='store_true');a=p.parse_args()
root=Path(__file__).resolve().parents[2];w=a.work.resolve();pub=a.published.resolve();q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1])
if not a.reuse:w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty-path').mkdir()
assert w.is_dir();env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
sha=lambda b:hashlib.sha256(b).hexdigest()
def publication():
 nodes=sorted(pub.rglob('*'));assert len(nodes)<=72 and not any(p.is_symlink()for p in nodes)
 paths=[p for p in nodes if p.is_file()];assert len(paths)<=64 and all(p.name=='Ofdrw.Cli'or p.suffix in['.dll','.pdb','.json','.txt','.md']for p in paths)and sum(p.stat().st_size for p in paths)<=128*1024**2
 return[dict(name=p.relative_to(pub).as_posix(),bytes=p.stat().st_size,sha256=sha(p.read_bytes()))for p in paths]
bound=publication();r=dict(passed=False,platform=platform.platform(),reuse=a.reuse,calls=[],publication=bound,pixelTolerance=0,fullLibraryVisualAcceptancePassed=False)
def run(args,external=False):
 cmd=list(map(str,args))if external else[str(pub/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exit=s.returncode,stderr=s.stderr));assert s.returncode==0,s.stderr
def png(name,kind):
 path=w/(name+'-'+kind+'.png')
 if kind=='pdftocairo'and not path.exists():path=w/(name+'-cairo.png')
 im=Image.open(path).convert('RGB');assert im.size==(240,200);return im.tobytes()
try:
 baseline=(root/'samples/documents/archive-preflight/source.ofd').read_bytes();assert sha(baseline)=='2118cbfff4212c423df567db2b85c593febf07aec3ad8209c767e61aa9fd0fdb'
 with zipfile.ZipFile(io.BytesIO(baseline))as z:parts={n:z.read(n)for n in z.namelist()}
 docpart=E.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(parts[docpart]);first=doc.find(q+'Pages')[0];part=posixpath.normpath(posixpath.join(posixpath.dirname(docpart),first.attrib['BaseLoc']));page=E.fromstring(parts[part]);owner=next(page.iter(q+'TextObject'));clip=E.SubElement(E.SubElement(owner,q+'Clips',TransFlag='true'),q+'Clip')
 for raw in['M -1000 -1000 L 1000 -1000 L 1000 1000 L -1000 1000 C','M 0 0 L 0 0 L 0 3 L 0 3 C']:
  path=E.SubElement(E.SubElement(clip,q+'Area'),q+'Path',Stroke='false',Fill='true');E.SubElement(path,q+'AbbreviatedData').text=raw
 parts[part]=E.tostring(page,encoding='utf-8',xml_declaration=True);b=io.BytesIO()
 with zipfile.ZipFile(b,'w',compression=zipfile.ZIP_STORED)as z:
  for n,data in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),data)
 source=b.getvalue();assert sha(source)=='0283a5c2514d43105b15cad0bd38341f04e8cf01c000d391423aeb3da710992a'
 for name,raw in [('source',source),('baseline',baseline)]:
  f=w/(name+'.ofd')
  if a.reuse:
   # The first managed replay used the original retained files directly.
   if f.exists():assert f.read_bytes()==raw
  else:f.write_bytes(raw);run(['convert-pdf',f,w/(name+'.pdf')]);run(['render',f,1,240,200,w/(name+'-native.png')])
 r['originalInputHashes']=dict(source=sha(source),baseline=sha(baseline));r['originalInputBytesActuallyReconstructed']=True
 group=b' /Group << /S /Transparency /CS /DeviceRGB /I true /K false >>';pattern=re.compile(rb'(/Type /XObject /Subtype /Form /FormType 1 /BBox \[[^\]]+\] /Resources << >>)'+re.escape(group));changed={}
 for name in['source','baseline']:
  raw=(w/(name+'.pdf')).read_bytes();matches=list(pattern.finditer(raw));assert len(matches)==13;patched=pattern.sub(lambda m:m.group(1)+b' '*len(group),raw);assert len(patched)==len(raw)
  target=w/(name+'-no-glyph-group.pdf')
  if a.reuse:assert target.read_bytes()==patched
  else:target.write_bytes(patched)
  changed[name]=len(matches);old=PdfReader(io.BytesIO(raw),strict=True);new=PdfReader(io.BytesIO(patched),strict=True);assert len(old.pages)==len(new.pages)==4;assert[p.extract_text()for p in old.pages]==[p.extract_text()for p in new.pages]
  for label in[name,name+'-no-glyph-group']:
   if not a.reuse:
    for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',1,'-singlefile','-scale-to-x',240,'-scale-to-y',200,'-png',w/(label+'.pdf'),w/(label+'-'+tool)],external=True)
 r['ablatedGlyphGroups']=changed;r['unchangedOtherBytesAndStreamOffsets']=True;r['sourceUnicodeRetained']=True
 r['gates']=[]
 for mode,suffix,kinds in [('current','',['native','pdftocairo','pdftoppm']),('glyphGroupsRemoved','-no-glyph-group',['pdftocairo','pdftoppm'])]:
  for kind in kinds:
   x,y=png('source'+suffix,kind),png('baseline'+suffix,kind);d=[abs(a-b)for a,b in zip(x,y)];r['gates'].append(dict(mode=mode,backend=kind,passed=x==y,differingChannels=sum(v!=0 for v in d),max=max(d),tolerance=0))
 assert all(g['passed']and g['differingChannels']==g['max']==0 for g in r['gates']if(g['mode'],g['backend'])!=('glyphGroupsRemoved','pdftocairo'))
 control=next(g for g in r['gates']if(g['mode'],g['backend'])==('glyphGroupsRemoved','pdftocairo'));assert(control['passed'],control['differingChannels'],control['max'])==(False,170,187)
 assert publication()==bound;r.update(passed=True,productionRuntimeChanged=False,existingMechanism='Opaque per-glyph Form isolation introduced in149 has causal support in current159 chain; original149 publication not run',oldFrozenFailureNotRewritten=True,backendInternalUniqueCauseNotProved=True,sdkCalls=0,networkCalls=0,browserCalls=0)
finally:(w/('replay-verification.json'if a.reuse else'compatibility-report.json')).write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['calls','publication']},ensure_ascii=False))
