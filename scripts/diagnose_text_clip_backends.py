#!/usr/bin/env python3
"""Owned174 role/sampling controls. Original OFD/reference/thresholds are never rewritten."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'))
from ofd_svg_text_clip_control import independent,part,q
from svg_rasterizer import render
p=argparse.ArgumentParser()
for n in ['runtime','dotnet-root','source','original-probe','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
sha=lambda v:hashlib.sha256(v).hexdigest()
def binaries():
 root=a.runtime.resolve();out={}
 for path in sorted(root.rglob('*')):
  assert not path.is_symlink()
  if path.is_file():out[str(path.relative_to(root))]=sha(path.read_bytes())
 return out
r=dict(originalSourceSha256=sha(a.source.read_bytes()),runtimeBefore=binaries(),runtimeAfter=None,calls=[],variants={},roleRecomposition=[],threshold=0,allOriginalsPreserved=True,attributionComplete=False,productChanges=False,browserCalls=0,SDKCalls=0,push=False,deployment=False)
def run(args):
 cmd=[str(a.runtime.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exit=v.returncode,stderr=v.stderr));assert v.returncode==0,(cmd,v.stderr,v.stdout)
def pixels(p):
 with Image.open(p)as im:assert im.size==(200,160);return im.convert('RGB').tobytes()
def difference(actual,expected):
 diffs=[abs(v-u)for v,u in zip(actual,expected)];return dict(differentChannels=sum(v!=0 for v in diffs),maxChannelError=max(diffs),tolerance=0,passed=actual==expected)
def variant(label,selected,mode=None):
 src=a.source.resolve();dst=w/(label+'.ofd');changes=[]
 with zipfile.ZipFile(src)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));pages={part(docpath,v.attrib['BaseLoc'])for v in doc.find(q+'Pages')}
  with zipfile.ZipFile(dst,'x',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    raw=z.read(name)
    if name.endswith('.xml'):
     node=E.fromstring(raw)
     for ob in node.iter():
      tag=ob.tag[len(q):]if ob.tag.startswith(q)else''
      if tag not in['PathObject','ImageObject','TextObject']:continue
      role='image'if tag=='ImageObject'else('clipped-text'if ob.find(q+'Clips')is not None else'caption')if tag=='TextObject'else'direct-path'if name in pages else'template-path'
      if role!=selected:changes.append(dict(part=name,id=ob.attrib['ID'],role=role,oldAlpha=ob.attrib.get('Alpha','255'),newAlpha='0'));ob.set('Alpha','0')
     raw=E.tostring(node,encoding='utf-8')
    elif name.endswith('.png')and mode:
     with Image.open(io.BytesIO(raw))as im:
      assert im.size==(2,1);rgba=list(im.convert('RGBA').get_flattened_data())
     if mode=='constant-rgb':rgba=[(40,130,210,v[3])for v in rgba]
     elif mode=='constant-alpha':rgba=[(*v[:3],255)for v in rgba]
     else:assert mode=='constant-rgba';rgba=[(40,130,210,173)]*2
     control=Image.new('RGBA',(2,1));control.putdata(rgba);m=io.BytesIO();control.save(m,format='PNG');raw=m.getvalue();changes.append(dict(part=name,pngControl=mode,rgba=rgba))
    out.writestr(name,raw)
 return dst,changes
try:
 roles=['template-path','direct-path','image','clipped-text','caption'];specs=[(v,v,None)for v in roles]+[(v,'image',v)for v in['constant-rgb','constant-alpha','constant-rgba']]
 for label,selected,mode in specs:
  source,changes=variant(label,selected,mode);folder=w/label;folder.mkdir();run(['convert-pdf',source,folder/'source.pdf']);row=dict(sourceSha256=sha(source.read_bytes()),selectedRole=selected,imageMode=mode,changes=changes,pages=[])
  for page in[1,2]:
   run(['render',source,page,200,160,folder/f'native-{page}.png']);run(['export-svg',source,page,2,folder/f'page-{page}.svg']);render(folder/f'page-{page}.svg',folder/f'svg-{page}.png');stats=independent(source,page,folder/f'reference-{page}.svg');render(folder/f'reference-{page}.svg',folder/f'reference-{page}.png')
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(folder/'source.pdf'),str(folder/f'cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
   ref=pixels(folder/f'reference-{page}.png');row['pages'].append(dict(page=page,rawStats=stats,SVG=difference(pixels(folder/f'svg-{page}.png'),ref),Native=difference(pixels(folder/f'native-{page}.png'),ref),Cairo=difference(pixels(folder/f'cairo-{page}.png'),ref)))
  r['variants'][label]=row
 for page in[1,2]:
  for backend,oldname in [('native',f'native-{page}.png'),('cairo',f'cairo-{page}.png'),('svg',f'svg-{page}.png'),('reference',f'control-{page}.png')]:
   old=pixels(a.original_probe/oldname);parts=[pixels(w/role/f'{backend}-{page}.png')for role in roles];overlaps=0;reconstructed=[]
   for i in range(len(old)):
    overlaps+=sum(v[i]!=255 for v in parts)>1;reconstructed.append(255+sum(v[i]-255 for v in parts))
   assert all(0<=x<=255 for x in reconstructed);diff=difference(bytes(reconstructed),old);r['roleRecomposition'].append(dict(page=page,backend=backend,overlappingChannelContributions=overlaps,**diff));assert overlaps==0 and diff['passed'],r['roleRecomposition'][-1]
  for backend,key in [('native','Native'),('cairo','Cairo')]:
   role_diffs=[r['variants'][role]['pages'][page-1][key]['differentChannels']for role in roles];expected=difference(pixels(a.original_probe/f'{backend}-{page}.png'),pixels(a.original_probe/f'control-{page}.png'));assert sum(role_diffs)==expected['differentChannels'];r.setdefault('exactErrorPartition',[]).append(dict(page=page,backend=backend,byRole=dict(zip(roles,role_diffs)),sum=sum(role_diffs),original=expected))
 r['runtimeAfter']=binaries();assert r['runtimeBefore']==r['runtimeAfter'];assert sha(a.source.read_bytes())==r['originalSourceSha256'];r['decompositionPassed']=True
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['runtimeBefore','runtimeAfter','calls','variants']},ensure_ascii=False,indent=2))
