# Owned strict scope/cache/hidden controls against frozen apphost, no product reader as oracle.
from pathlib import Path
import json,os,zipfile,xml.etree.ElementTree as E,posixpath,subprocess
from PIL import Image
D=Path(__file__).resolve().parent;R=D.parents[2];W=D/'frozen-cli-reviewed';W.mkdir(exist_ok=False);(W/'empty-path').mkdir();CLI=R/'artifacts/local-increment-23/packaged-verified/published/Ofdrw.Cli';N='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',N[1:-1]);env={'DOTNET_ROOT':'/workspace/.toolchains/dotnet','PATH':str(W/'empty-path'),'LANG':'C.UTF-8'};commands=[]
with zipfile.ZipFile(D/'frozen-controls/own-text-0.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
loc=lambda base,p:posixpath.normpath(p.lstrip('/')if p.startswith('/')else posixpath.join(base,p))
def save(name,parts):
 path=W/(name+'.ofd')
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
 return path
def run(args,rc=0):
 p=subprocess.run([str(CLI),*map(str,args)],cwd=W,env=env,capture_output=True,text=True);commands.append({'args':list(map(str,args)),'exit':p.returncode,'stdout':p.stdout,'stderr':p.stderr});assert p.returncode==rc and'Unhandled exception'not in p.stderr,(args,p.returncode,p.stderr);return p
source=D/'frozen-controls/own-text-0.ofd';run(['inspect-annots',source]);run(['render',source,1,400,320,W/'source-native.png'])
doc=E.fromstring(parts['Doc_0/Document.xml']);base='Doc_0';pagepath=loc(base,doc.find(N+'Pages')[0].get('BaseLoc'));pp=dict(parts);page=E.fromstring(pp[pagepath]);page.insert(0,E.Element(N+'PageRes'));page[0].text='/shadow.xml';pp[pagepath]=E.tostring(page);pp['shadow.xml']=f'<ofd:Res xmlns:ofd="{N[1:-1]}"><ofd:Fonts><ofd:Font ID="1" FontName="unembedded page shadow"/></ofd:Fonts></ofd:Res>'.encode();shadow=save('page-font-shadow',pp);run(['inspect-annots',shadow]);run(['render',shadow,1,400,320,W/'shadow-native.png']);assert Image.open(W/'source-native.png').tobytes()==Image.open(W/'shadow-native.png').tobytes();run(['convert-pdf',shadow,W/'shadow.pdf','--flatten-annotations'])
# First valid note warms the annotation font cache before the second descriptor alias is consulted.
pp=dict(parts);doc=E.fromstring(pp['Doc_0/Document.xml']);doc.find(N+'CommonData/'+N+'MaxUnitID').text='1000';rp=next(loc(base,ref.text)for ref in doc.find(N+'CommonData')if ref.tag in[N+'PublicRes',N+'DocumentRes']and E.fromstring(pp[loc(base,ref.text)]).find(N+'Fonts')is not None);res=E.fromstring(pp[rp]);fonts=res.find(N+'Fonts');alias=E.fromstring(E.tostring(fonts[0]));alias.set('ID','1000');alias.set('Bold','true');fonts.append(alias);pp[rp]=E.tostring(res);pp['Doc_0/Document.xml']=E.tostring(doc);ap=loc(base,doc.find(N+'Annotations').text);index=E.fromstring(pp[ap]);notePath=loc(posixpath.dirname(ap),index[1].find(N+'FileLoc').text);notes=E.fromstring(pp[notePath]);notes.find('.//'+N+'TextObject').set('Font','1000');pp[notePath]=E.tostring(notes);alias=save('cached-font-alias-bold',pp);run(['inspect-annots',alias],1);run(['convert-pdf',alias,W/'alias.pdf','--flatten-annotations'],1);assert not(W/'alias.pdf').exists()
pp=dict(parts)
for name,data in list(pp.items()):
 if not name.endswith('.xml'):continue
 root=E.fromstring(data)
 if root.tag!=N+'PageAnnot':continue
 for a in root:
  a.set('Visible','false');obj=a.find(N+'Appearance/'+N+'TextObject');obj.set('Alpha','0');code=obj.find(N+'TextCode');code.text=chr(0x9fff);code.attrib.pop('DeltaX',None)
 pp[name]=E.tostring(root)
bad=save('hidden-missing-glyph',pp);run(['inspect-annots',bad],1);run(['convert-pdf',bad,W/'hidden.pdf','--flatten-annotations'],1);assert not(W/'hidden.pdf').exists()
report={'passed':True,'freshEmptyPathCommands':commands,'documentFontIgnoresPageShadow':True,'sourceAndShadowNativePixelBuffersByteExact':True,'validFirstReferenceCannotHideUnsupportedCachedFontAlias':True,'hiddenAlpha0MissingGlyphActuallyRejected':True,'failedExportsLeaveNoOutput':True};(D/'cli-scope-checks.json').write_text(json.dumps(report,indent=2,ensure_ascii=False));print(len(commands))
