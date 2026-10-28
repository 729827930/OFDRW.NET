import json,os,subprocess,zipfile,xml.etree.ElementTree as E,zlib,struct,hashlib
from pathlib import Path
from PIL import Image
D=Path(__file__).resolve().parent
for n in ['cli-image.ofd','cli-flatten.pdf']: (D/n).unlink(missing_ok=True)
CLI=D.parent/'packaged-verified/published/Ofdrw.Cli'
env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH='/usr/bin:/bin')
F=D/'fresh-cwd';F.mkdir(exist_ok=True)
checks=[];commands=[]
def check(name,value,**details):
 checks.append(dict(name=name,passed=bool(value),**details))
 if not value: raise AssertionError(name)
def run(args,expected=0):
 p=subprocess.run([str(CLI),*map(str,args)],cwd=F,env=env,capture_output=True,text=True)
 commands.append(dict(args=list(map(str,args)),exit=p.returncode,stdout=p.stdout,stderr=p.stderr))
 check('CLI '+str(args[0]),p.returncode==expected)
 return p
# Explicit file argument: path unavailable from new cwd unless resolved deliberately.
plan=dict(ModificationDate='2026-10-28',Operations=[dict(Action='add-image',Page=1,Image=1,Boundary=[12,8,12,18],Alpha=128,Rotation=90,Creator='独立作者',LastModDate='2026-10-28',ReadOnly=False)])
(D/'image-plan.json').write_text(json.dumps(plan,ensure_ascii=False))
run(['edit-annots',D/'image-plan.json',D/'cli-image.ofd',D/'body.ofd',D/'owned-2x3.png'])
ins=json.loads(run(['inspect-annots',D/'cli-image.ofd']).stdout)
a=ins[0]['Pages'][0]['Annotations'][0]
check('inspector metadata only',a['ImageInfo']['Width']==2 and a['ImageInfo']['Height']==3 and 'Rgba' not in json.dumps(ins))
run(['convert-pdf',D/'cli-image.ofd',D/'cli-default.pdf'],1);check('no default PDF output',not(D/'cli-default.pdf').exists())
run(['convert-pdf',D/'cli-image.ofd',D/'cli-flatten.pdf','--flatten-annotations'])
# Independent cell coordinates and integer source-over; no product reader or PNG decoder as oracle.
src=[(255,0,0,255),(0,255,0,128),(0,0,255,255),(255,255,0,64),(255,0,255,0),(0,255,255,191)]
bg=(30,80,130)
for rot in [0,90,180,270]:
 for tool in ['cairo','splash']:
  prefix=D/f'orientation-{rot}-{tool}'
  cmd=['pdftocairo','-png','-singlefile','-r','101.6',str(D/f'orientation-{rot}.pdf'),str(prefix)] if tool=='cairo' else ['pdftoppm','-png','-singlefile','-r','101.6',str(D/f'orientation-{rot}.pdf'),str(prefix)]
  p=subprocess.run(cmd,capture_output=True,text=True);check(f'{tool} {rot} parse/render',p.returncode==0,stderr=p.stderr)
 for backend in ['native','cairo','splash']:
  im=Image.open(D/f'orientation-{rot}-{backend}.png').convert('RGB')
  errors=[]
  for k,pixel in enumerate(src):
   u=(k%2+.5)/2;v=(k//2+.5)/3
   x,y={0:(12*u,18*v),90:(12*(1-v),18*u),180:(12*(1-u),18*(1-v)),270:(12*v,18*(1-u))}[rot]
   point=(round((12+x)*4),round((8+y)*4))
   alpha=(pixel[3]*128+127)//255
   expect=tuple((pixel[c]*alpha+bg[c]*(255-alpha)+127)//255 for c in range(3))
   actual=im.getpixel(point)
   error=max(abs(a-b)for a,b in zip(actual,expect));errors.append(error)
  check(f'{backend} rotation {rot} six RGBA cell interiors',max(errors)<=1,errors=errors)
clip=Image.open(D/'viewport-native.png').convert('RGB')
check('viewport hides right cell retains body',clip.getpixel((84,44))==bg)
# Every resource declaration must be checked before an already valid PNG asset cache hit.
N='http://www.ofdspec.org/2016';q=lambda s:'{'+N+'}'+s
with zipfile.ZipFile(D/'normal.ofd') as z: original={n:z.read(n)for n in z.namelist()}
for typ in ['GIF','JPEG']:
 parts=original.copy()
 for name,data in list(parts.items()):
  if not name.endswith('.xml'):continue
  root=E.fromstring(data)
  media=root.find('.//'+q('MultiMedias'))
  if media is not None:
   copy=E.fromstring(E.tostring(media[0]));copy.set('ID','13');copy.set('Format',typ);media.append(copy);parts[name]=E.tostring(root)
  if root.tag==q('PageAnnot'):
   copy=E.fromstring(E.tostring(root[0]));copy.set('ID','14');obj=copy.find('.//'+q('ImageObject'));obj.set('ID','15');obj.set('ResourceID','13');root.append(copy);parts[name]=E.tostring(root)
 # MaxUnitID is an advisory definition maximum; preserve correct new maximum for strict source validation.
 for name,data in list(parts.items()):
  if name.endswith('Document.xml'):
   r=E.fromstring(data);m=r.find('.//'+q('MaxUnitID'));m.text='15';parts[name]=E.tostring(r)
 target=D/f'cache-alias-{typ}.ofd'
 with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as z:
  for name,data in parts.items():z.writestr(name,data)
 run(['inspect-annots',target],1)
 out=D/f'cache-alias-{typ}.png';run(['render',target,1,160,120,out],1);check('alias no render output '+typ,not out.exists())
# Mutate actual IDAT stream and repair CRC: parser must decode hidden image and reject bad zlib.
parts=original.copy();data=bytearray(parts['Doc_0/img.png']);at=8
while data[at+4:at+8]!=b'IDAT':at+=12+int.from_bytes(data[at:at+4],'big')
length=int.from_bytes(data[at:at+4],'big');data[at+8]=0;data[at+8+length:at+12+length]=struct.pack('>I',zlib.crc32(data[at+4:at+8+length]));parts['Doc_0/img.png']=data
for name,data in list(parts.items()):
 if not name.endswith('.xml'):continue
 r=E.fromstring(data)
 if r.tag==q('PageAnnot'):
  r[0].set('Visible','false');r.find('.//'+q('ImageObject')).set('Alpha','0');parts[name]=E.tostring(r)
with zipfile.ZipFile(D/'hidden-bad-zlib.ofd','w',zipfile.ZIP_DEFLATED)as z:
 for name,data in parts.items():z.writestr(name,data)
run(['inspect-annots',D/'hidden-bad-zlib.ofd'],1)
run(['convert-pdf',D/'hidden-bad-zlib.ofd',D/'hidden-bad.pdf','--flatten-annotations'],1);check('bad hidden PNG no PDF output',not(D/'hidden-bad.pdf').exists())
(D/'runtime-checks.json').write_text(json.dumps(dict(passed=True,checks=checks,commands=commands),indent=2,ensure_ascii=False))
