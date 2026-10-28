# SPDX-License-Identifier: MIT. Replays final navigation sample recipe in fresh empty-PATH cwd.
from pathlib import Path
import json,hashlib,subprocess,os
from pypdf import PdfReader
r=Path('/workspace/OFDRW.NET');ind=r/'artifacts/local-increment-26/independent';out=ind/'sample-replay';out.mkdir(exist_ok=False);(out/'empty-path').mkdir();s=r/'samples/documents/navigation';prior=r/'samples/documents/attachment-pipeline';pub=r/'artifacts/local-increment-26/packaged-delivery/published';env={'PATH':str(out/'empty-path'),'DOTNET_ROOT':'/workspace/.toolchains/dotnet','LANG':'C.UTF-8'};calls=[];sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def run(cmd,app=False):
 a=subprocess.run(list(map(str,cmd)),cwd=out,env=env if app else None,capture_output=True,text=True);calls.append({'command':list(map(str,cmd)),'exitCode':a.returncode,'stderr':a.stderr});assert a.returncode==0,a.stderr;return a
def cli(*args):return run([pub/'Ofdrw.Cli',*args],True)
m=json.loads((s/'manifest.json').read_text());assert len(m['files'])==8
for f in m['files']:assert sha(s/f['path'])==f['sha256']and(s/f['path']).stat().st_size==f['bytes']
assert(s/'FONT-LICENSE.txt').read_bytes()==(prior/'FONT-LICENSE.txt').read_bytes()
libs={p.name:sha(p)for p in pub.glob('*.dll')if p.name!='Ofdrw.Cli.dll'};assert all(sha(r/'artifacts/local-increment-26/published-final'/name)==value for name,value in libs.items())
cli('edit-navigation',s/'navigation-plan.json',out/'source.ofd',prior/'edited.ofd');result=cli('inspect-navigation',out/'source.ofd');assert len(json.loads(result.stdout)['Bookmarks'])==2;cli('edit-ofd',s/'page-plan.json',out/'edited.ofd',out/'source.ofd');cli('convert-pdf',out/'edited.ofd',out/'edited.pdf','--flatten-annotations','--embed-attachments');cli('edit-navigation',s/'clear-plan.json',out/'cleared.ofd',out/'source.ofd');cli('render',out/'edited.ofd',1,360,280,out/'preview.png');d=out/'detached';d.mkdir();run(['/usr/bin/pdfdetach','-saveall','-o',d,out/'edited.pdf'])
for name in ['source.ofd','edited.ofd','edited.pdf','preview.png']:assert(out/name).read_bytes()==(s/name).read_bytes()
assert(out/'cleared.ofd').read_bytes()==(prior/'edited.ofd').read_bytes()
pdf=PdfReader(out/'edited.pdf',strict=True);assert len(pdf.pages)==7 and len(pdf.named_destinations)==2 and len(pdf.attachments)==5
for name,values in pdf.attachments.items():assert len(values)==1 and(d/name).read_bytes()==values[0]
report={'passed':True,'manifestPayloads':8,'calls':calls,'actualCalls':len(calls),'allFourProductOutputsByteExact':True,'clearRestoresOriginalBaseOFDByteExact':True,'namedDestinations':2,'PDFpages':7,'allFivePopplerAndPypdfAttachmentsExact':True,'sameExistingOFLNotice':True,'runtimeLibrariesByteExactOwnReviewedFinal':True,'librarySHA256':libs,'deliveryCLIsha256':sha(pub/'Ofdrw.Cli.dll'),'scope':'Five README apphost calls plus one preview+one Poppler call; no new build/full336 rerun/GUI/formalISO claim'}
(ind/'sample-review.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print({'passed':True,'calls':len(calls),'files':8})
