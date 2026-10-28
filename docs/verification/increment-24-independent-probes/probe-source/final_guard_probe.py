# SPDX-License-Identifier: MIT
from pathlib import Path
import subprocess,json,os,zipfile,xml.etree.ElementTree as E,hashlib
root=Path('/workspace/OFDRW.NET');ind=root/'artifacts/local-increment-24/independent';out=ind/'guards-fixed';out.mkdir(exist_ok=True);(out/'empty-path').mkdir(exist_ok=True)
pub=root/'artifacts/local-increment-24/packaged-crc/published';env=os.environ.copy();env['DOTNET_ROOT']='/workspace/.toolchains/dotnet';env['PATH']=str(out/'empty-path');calls=[];checks=[]
def check(name,value):
 checks.append({'name':name,'passed':bool(value)});assert value,name
def run(args,code):
 a=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=out,env=env,capture_output=True,text=True);calls.append({'args':list(map(str,args)),'exit':a.returncode,'expected':code,'stdout':a.stdout,'stderr':a.stderr});check('CLI '+args[0],a.returncode==code);return a
for label in ('stored','deflated'):
 bad=ind/'crc-before'/f'{label}-stale-crc.ofd';target=out/(label+'-must-not-export.bin');a=run(['extract-attachment',bad,'crc',target],1);check(label+' reports actual CRC mismatch','CRC-32 mismatch' in a.stderr);check(label+' leaves no target',not target.exists())
 valid=ind/'crc-before'/f'{label}-valid.ofd';target=out/(label+'-valid-export.bin');run(['extract-attachment',valid,'crc',target],0);check(label+' valid known A1024 bytes',target.read_bytes()==b'A'*1024)
 # Lossless editing also reads every existing part; corrupted payload must not get repackaged with a new good CRC.
 plan=out/(label+'-crc-plan.json');plan.write_text(json.dumps({'Operations':[{'Action':'metadata','Id':'crc','Name':'renamed'}]}));output=out/(label+'-must-not-repackage.ofd');a=run(['edit-attachments',plan,output,bad],1);check(label+' no corrupt repackage output',not output.exists())
with zipfile.ZipFile(ind/'runtime/owned-source.ofd') as z:parts={n:z.read(n) for n in z.namelist()}
ns='http://www.ofdspec.org/2016';parts['Doc/Nested/List/Attachments.xml']=f'<ofd:Attachments xmlns:ofd="{ns}"><ofd:Attachment ID="doc" Name="document-alias"><ofd:FileLoc>/Doc/Document.xml</ofd:FileLoc></ofd:Attachment></ofd:Attachments>'.encode();source=out/'document-payload-alias.ofd'
with zipfile.ZipFile(source,'w',zipfile.ZIP_DEFLATED) as z:
 for name,data in parts.items():z.writestr(name,data)
run(['inspect-attachments',source],0);export=out/'document-alias-export.xml';run(['extract-attachment',source,'doc',export],0);check('document alias is readable inert payload',export.read_bytes()==parts['Doc/Document.xml'])
plan=out/'document-alias-plan.json';plan.write_text(json.dumps({'Operations':[{'Action':'remove','Id':'doc'}]}));target=out/'document-alias-no-edit.ofd';a=run(['edit-attachments',plan,target,source],1);check('actively rewritten document alias explicit refusal','aliases the Document.xml' in a.stderr);check('document alias refuses before output',not target.exists());check('temporary files cleaned',not list(out.glob('*.tmp')) and not list(out.glob('.*.tmp')))
result={'passed':True,'calls':calls,'checks':checks,'resolvedFinding':'stale payload CRC accepted by BCL ReadPart before independent discovery; original archives/exports retained unchanged in crc-before','sourceSha256':{str(p.relative_to(root)):hashlib.sha256(p.read_bytes()).hexdigest() for p in [root/'src/Ofdrw.Packaging/OfdPackage.cs',root/'src/Ofdrw.Tool/OfdAttachmentEditor.cs']},'publishedSha256':{p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in pub.glob('*.dll')}}
(out/'guard-checks.json').write_text(json.dumps(result,indent=2)+'\n');print({'passed':True,'calls':len(calls),'checks':len(checks)})
