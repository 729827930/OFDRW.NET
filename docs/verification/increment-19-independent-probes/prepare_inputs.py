from pathlib import Path
import zipfile,json,hashlib
D=Path(__file__).resolve().parent; N='http://www.ofdspec.org/2016'
def xml(root): return ('<?xml version="1.0" encoding="utf-8"?>'+root).encode()
def wrap(tag,text='',attrs=''): return f'<{tag} xmlns="{N}"{attrs}>{text}</{tag}>'
def write(name,parts):
 with zipfile.ZipFile(D/name,'w',zipfile.ZIP_DEFLATED) as z:
  for path,data in sorted(parts.items()): z.writestr(path,data)
 return {p:hashlib.sha256(v).hexdigest() for p,v in parts.items()}
def annot(i,color,box,readonly='true',visible='true',remark='owned 中文'):
 x,y,w,h=box
 return f'<Annot ID="{i}" Type="Path" Creator="independent" LastModDate="2020-02-03" ReadOnly="{readonly}" Visible="{visible}"><Remark>{remark}</Remark><Appearance Boundary="{x} {y} {w} {h}"><PathObject ID="{i+1}" Boundary="0 0 {w} {h}" Stroke="false" Fill="true" Alpha="128"><FillColor Value="{color}"/><AbbreviatedData>M 0 0 L {w} 0 L {w} {h} L 0 {h} C</AbbreviatedData></PathObject></Appearance></Annot>'
def doc(prefix,variant):
 pagecount=3;parts={}
 parts[prefix+'/Document.xml']=xml(wrap('Document','<CommonData><MaxUnitID>5</MaxUnitID><DefaultCS>50</DefaultCS><PageArea><PhysicalBox>10 20 100 80</PhysicalBox><ApplicationBox>15 25 90 70</ApplicationBox></PageArea><PublicRes>Res.xml</PublicRes></CommonData><Pages>'+''.join(f'<Page ID="{j}" BaseLoc="P{j}.xml"/>' for j in range(1,4))+'</Pages><Annotations>Annots/Index.xml</Annotations>'))
 parts[prefix+'/Res.xml']=xml(wrap('Res','<ColorSpaces><ColorSpace ID="50" Type="RGB" BitsPerComponent="8"/></ColorSpaces>', ' BaseLoc="."'))
 parts[prefix+'/PageRes.xml']=xml(wrap('Res','<ColorSpaces><ColorSpace ID="50" Type="GRAY" BitsPerComponent="16"/></ColorSpaces>', ' BaseLoc="."'))
 for j in range(1,4):
  parts[prefix+f'/P{j}.xml']=xml(wrap('Page','<PageRes>PageRes.xml</PageRes><Content><Layer ID="10" Type="Body"><PathObject ID="11" Boundary="10 20 100 80" Stroke="false" Fill="true"><FillColor Value="32768" ColorSpace="50"/><AbbreviatedData>M 0 0 L 100 0 L 100 80 L 0 80 C</AbbreviatedData></PathObject></Layer></Content>'))
 parts[prefix+'/Annots/Index.xml']=xml(wrap('Annotations','<Page PageID="3"><FileLoc>P3.xml</FileLoc></Page><Page PageID="1"><FileLoc>P1.xml</FileLoc></Page>'))
 color='255 0 0' if variant=='A' else '0 0 255'
 parts[prefix+'/Annots/P1.xml']=xml(wrap('PageAnnot',annot(200,color,(25,35,30,20))+annot(202,'0 255 0',(45,40,20,20),'false','false')))
 parts[prefix+'/Annots/P3.xml']=xml(wrap('PageAnnot',annot(204,'0 255 0',(80,70,20,20),'false','true','p3')))
 return parts
parts=doc('A','A')|doc('B','B')
parts['OFD.xml']=xml(wrap('OFD',''.join(f'<DocBody><DocInfo><DocID>{i:032x}</DocID><Title>{s}</Title></DocInfo><DocRoot>{s}/Document.xml</DocRoot></DocBody>' for i,s in [(1,'A'),(2,'B')]),' Version="1.2" DocType="OFD"'))
write('scope-multidoc.ofd',parts)
bad=dict(parts);bad['A/Annots/P3.xml']=bad['A/Annots/P3.xml'].replace(b'Type="Path"',b'Type="Stamp"');write('invalid-unselected.ofd',bad)
signed=dict(parts);signed['OFD.xml']=signed['OFD.xml'].replace(b'<DocRoot>B/Document.xml</DocRoot>',b'<DocRoot>B/Document.xml</DocRoot><Signatures>B/Signed.xml</Signatures>');signed['B/Signed.xml']=b'owned';write('signed-otherdoc.ofd',signed)
# Shared ordered scopes, canonical aliases and reverse precedence.
g={'OFD.xml':xml(wrap('OFD','<DocBody><DocInfo><DocID>0123456789abcdef0123456789abcdef</DocID></DocInfo><DocRoot>D/Document.xml</DocRoot></DocBody>',' Version="1.2" DocType="OFD"')),
'D/Document.xml':xml(wrap('Document','<CommonData><MaxUnitID>100</MaxUnitID><PageArea><PhysicalBox>0 0 100 100</PhysicalBox></PageArea><PublicRes>Base.xml</PublicRes></CommonData><Pages>'+''.join(f'<Page ID="{j}" BaseLoc="P{j}.xml"/>' for j in range(1,7))+'</Pages>'))}
for name,size in [('Base',8),('One',8),('Two',16)]:g[f'D/{name}.xml']=xml(wrap('Res',f'<ColorSpaces><ColorSpace ID="50" Type="RGB" BitsPerComponent="{size}"/></ColorSpaces>',' BaseLoc="."'))
for j in range(1,7):
 refs=['One.xml','Two.xml'] if j<5 else ['Two.xml','One.xml']
 if j==2:refs=['./One.xml','./Two.xml']
 g[f'D/P{j}.xml']=xml(wrap('Page',''.join(f'<PageRes>{x}</PageRes>' for x in refs)+'<Content/>'))
write('shared-scopes.ofd',g)
(D/'inputs.json').write_text(json.dumps({'owned':True,'noExternalFontsImagesOrInputData':True,'files':['scope-multidoc.ofd','invalid-unselected.ofd','signed-otherdoc.ofd','shared-scopes.ofd'],'sourceParts':{p:hashlib.sha256(v).hexdigest() for p,v in parts.items()}},indent=2)+'\n')
print('owned fixtures prepared')
