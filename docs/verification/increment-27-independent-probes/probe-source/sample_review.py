import os,json,hashlib,subprocess,zipfile
from pathlib import Path
from pypdf import PdfReader
from PIL import Image
root=Path(__file__).resolve().parents[4];own=Path(__file__).resolve().parents[1];sample=root/'samples/documents/links';work=own/os.environ.get('OFDRW_LINK_SAMPLE_WORK','sample-replay-bounded');work.mkdir(exist_ok=True);cwd=work/'fresh';cwd.mkdir(exist_ok=True);empty=work/'empty-path';empty.mkdir(exist_ok=True);cli=root/os.environ.get('OFDRW_LINK_PUBLISH','artifacts/local-increment-27/packaged-verified/published')/'Ofdrw.Cli';env=dict(os.environ,PATH=str(empty),DOTNET_ROOT='/workspace/.toolchains/dotnet');calls=[]
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
m=json.loads((sample/'manifest.json').read_text());assert len(m['files'])==8
for row in m['files']:assert sha(sample/row['path'])==row['sha256'] and (sample/row['path']).stat().st_size==row['bytes']
def run(args,tool=cli):
 v=subprocess.run([str(tool),*map(str,args)],cwd=cwd,env=env,capture_output=True,text=True);calls.append(dict(command=[str(tool),*map(str,args)],exitCode=v.returncode,stderr=v.stderr));assert v.returncode==0,(args,v.stderr);return v
run(['edit-links',sample/'link-plan.json',work/'source.ofd',root/'samples/documents/navigation/source.ofd']);inspect=json.loads(run(['inspect-links',work/'source.ofd']).stdout);assert len(inspect)==6 and sum(len(p['Links']) for p in inspect)==4
run(['edit-ofd',sample/'page-plan.json',work/'edited.ofd',work/'source.ofd']);run(['convert-pdf',work/'edited.ofd',work/'edited.pdf','--flatten-annotations','--embed-attachments']);run(['edit-links',sample/'remove-plan.json',work/'removed.ofd',work/'source.ofd']);run(['render',work/'edited.ofd',2,320,400,work/'preview.png']);det=work/'detached';det.mkdir(exist_ok=True);run(['-saveall','-o',det,work/'edited.pdf'],Path('/usr/bin/pdfdetach'))
for f in ['source.ofd','edited.ofd','edited.pdf','preview.png']:assert sha(work/f)==sha(sample/f)
with zipfile.ZipFile(work/'removed.ofd') as a,zipfile.ZipFile(root/'samples/documents/navigation/source.ofd') as b:
 assert a.namelist()==b.namelist()
 for name in a.namelist():assert a.read(name)==b.read(name),(name,'remove changed original part')
pdf=PdfReader(work/'edited.pdf',strict=True);assert len(pdf.pages)==7;assert sum(len(p.get('/Annots',[])) for p in pdf.pages)==6;assert len(pdf.attachments)==5
for name,values in pdf.attachments.items():assert len(values)==1 and (det/name).read_bytes()==values[0]
assert (sample/'FONT-LICENSE.txt').read_bytes()==(root/'samples/documents/navigation/FONT-LICENSE.txt').read_bytes();assert 'SIL OPEN FONT LICENSE' in (sample/'FONT-LICENSE.txt').read_text()
(own/'sample-bounded-review.json').write_text(json.dumps(dict(passed=True,calls=calls,literalCliCalls=5,supplementaryNativeAndPopplerCalls=2,manifestFiles=8,allFourOutputsByteExact=True,removedPartsByteExactNavigationBase=True,attachmentPayloads=5,fontLicenseUnchanged=True,pages=7,links=6),indent=2));print('7calls/8manifest/4outputs exact/5payloads')
