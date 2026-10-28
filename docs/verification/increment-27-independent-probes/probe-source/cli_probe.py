import os,json,subprocess,hashlib,zipfile,xml.etree.ElementTree as E
from pathlib import Path
root=Path(__file__).resolve().parents[4];own=Path(__file__).resolve().parents[1];work=own/os.environ.get('OFDRW_LINK_CLI_WORK','cli-final');work.mkdir(exist_ok=True);cwd=work/'fresh-cwd';cwd.mkdir(exist_ok=True);empty=work/'empty-path';empty.mkdir(exist_ok=True)
cli=root/os.environ.get('OFDRW_LINK_PUBLISH','artifacts/local-increment-27/packaged-delivery/published')/'Ofdrw.Cli';source=own/'runtime-final/source.ofd';env=os.environ.copy();env.update(PATH=str(empty),DOTNET_ROOT='/workspace/.toolchains/dotnet');calls=[];assertions=0
ns='{http://www.ofdspec.org/2016}'
def run(name,args,code,output=None):
 global assertions
 v=subprocess.run([str(cli),*map(str,args)],cwd=cwd,env=env,capture_output=True,text=True);calls.append(dict(name=name,args=list(map(str,args)),exitCode=v.returncode,expectedCode=code,stdout=v.stdout,stderr=v.stderr));assert v.returncode==code,(name,v.returncode,v.stderr);assertions+=1
 if output is not None and code:assert not output.exists(),(name,'unexpected output');assertions+=1
 return v
inspect=run('inspect-source',['inspect-links',source],0);data=json.loads(inspect.stdout);assert len(data)==3 and len(data[0]['Links'])==2;assertions+=2
id=data[0]['Links'][0]['ObjectId']['Value']
for name,ops in [('noop',[]),('target-Fit',[dict(Page=1,Object=id,DestinationPage=3)]),('target-XYZ',[dict(Page=1,Object=id,DestinationPage=2,Type='XYZ',Left=5,Top=30,Zoom=0)]),('remove',[dict(Page=1,Object=id,Remove=True)])]:
 plan=work/(name+'.json');plan.write_text(json.dumps(dict(Operations=ops)));output=work/(name+'.ofd');run(name,['edit-links',plan,output,source],0);run('inspect-'+name,['inspect-links',output],0)
 if name=='noop':assert output.read_bytes()==source.read_bytes();assertions+=1
badplans={
 'unknown-root':dict(Operations=[],Unknown=1),
 'unknown-operation':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Unknown=1)]),
 'negative-page':dict(Operations=[dict(Page=-1,Object=id,DestinationPage=2)]),
 'zero-id':dict(Operations=[dict(Page=1,Object=0,DestinationPage=2)]),
 'both-targets':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Bookmark='结束 😀')]),
 'remove-with-target':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Remove=True)]),
 'xyz-missing-axis':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Type='XYZ',Left=5)]),
 'fit-with-coords':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Left=5,Top=30)]),
 'null-entry':dict(Operations=[None]),
 'missing-object':dict(Operations=[dict(Page=1,DestinationPage=2)]),
 'auto-type':dict(Operations=[dict(Page=1,Object=id,DestinationPage=2,Type='PO')]),
 'bookmark-coords':dict(Operations=[dict(Page=1,Object=id,Bookmark='结束 😀',Zoom=1)]),
 'undefined-bookmark':dict(Operations=[dict(Page=1,Object=id,Bookmark='absent')]),
}
for name,plan in badplans.items():
 path=work/(name+'.json');path.write_text(json.dumps(plan));output=work/(name+'.ofd');run(name,['edit-links',path,output,source],1,output)
p=work/'duplicate-json.json';p.write_text('{"Operations":[],"Operations":[]}');run('duplicate-json',['edit-links',p,work/'duplicate-json.ofd',source],1,work/'duplicate-json.ofd')
# Never execute an external action; all actual product invocations only read/render/convert this authored ZIP.
bad=work/'external-uri.ofd'
with zipfile.ZipFile(source) as zin,zipfile.ZipFile(bad,'w',zipfile.ZIP_DEFLATED) as zout:
 for n in zin.namelist():
  raw=zin.read(n)
  if n=='Doc_0/Pages/Page_0/Content.xml':
   x=E.fromstring(raw);a=x.find('.//'+ns+'Action');[a.remove(c) for c in list(a)];E.SubElement(a,ns+'URI',URI='https://never.invalid/no-access');raw=E.tostring(x)
  zout.writestr(n,raw)
run('uri-inspect',['inspect-links',bad],1)
run('uri-pdf',['convert-pdf',bad,work/'uri.pdf'],1,work/'uri.pdf')
run('uri-native',['render',bad,1,200,160,work/'uri.png'],1,work/'uri.png')
protected=work/'protected.ofd';protected.write_bytes(b'owned-protected');plan=work/'noop.json';run('no-overwrite',['edit-links',plan,protected,source],1);assert protected.read_bytes()==b'owned-protected';assertions+=1
assert not list(work.glob('*.tmp'));assertions+=1
(own/'cli-final-checks.json').write_text(json.dumps(dict(passed=True,commands=len(calls),assertions=assertions,cwd=str(cwd),emptyPath=str(empty),sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),calls=calls),indent=2));print(len(calls),assertions)
