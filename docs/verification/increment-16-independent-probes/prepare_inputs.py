# Reviewer-authored controls; modified original OFL derivative retains full notices.
from pathlib import Path
import io,json,zipfile,xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
w=Path(__file__).resolve().parent;repo=w.parents[2];q='{http://www.ofdspec.org/2016}'
with zipfile.ZipFile(repo/'artifacts/local-increment-15/independent/appearance-own-source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
p='Doc_0/Pages/Page_0/Content.xml';root=E.fromstring(base[p]);t=next(root.iter(q+'TextObject'));assert t.attrib['ID']=='8';t.attrib.update(CTM='.98 .12 .1 .95 2 .2',HScale='1.2');code=t.find(q+'TextCode');code.attrib.update(X='2',Y='7',DeltaX='999 999 999');base[p]=E.tostring(root);fontPath='Doc_0/Res/font-1.otf';expect={}
def write(name,parts):
 with zipfile.ZipFile(w/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
for label in['A','B']:
 parts=dict(base);tt=TTFont(io.BytesIO(parts[fontPath]));cmap=tt.getBestCmap()
 if label=='B':
  name=cmap[ord('A')];width,bearing=tt['hmtx'][name];tt['hmtx'][name]=(width+500,bearing)
  for entry in tt['name'].names:
   if entry.nameID in[1,4,6]:entry.string='OfdrwIndependentScopeB'.encode(entry.getEncoding())
  if 'CFF 'in tt:
   cff=tt['CFF '].cff;top=cff.topDictIndex[0];cff.fontNames=['OfdrwIndependentScopeB'];top.FamilyName=top.FullName='OfdrwIndependentScopeB'
  b=io.BytesIO();tt.save(b);parts[fontPath]=b.getvalue();tt=TTFont(io.BytesIO(parts[fontPath]));cmap=tt.getBestCmap()
 text='A中 A'if label=='A'else'AA';adv=[tt['hmtx'][cmap[ord(c)]][0]*5/tt['head'].unitsPerEm*1.2 for c in text];expect[label]={'text':text,'advances':adv,'upm':tt['head'].unitsPerEm,'fontPath':fontPath,'widthA':tt['hmtx'][cmap[65]][0]};write('scope-'+label+'.ofd',parts)
 # Manually authored replacement reference: no editor involved, independent FontTools advances.
 ref=dict(parts);r=E.fromstring(ref[p]);c=next(r.iter(q+'TextCode'));c.text=text;c.attrib['DeltaX']=' '.join(format(a,'.17g')for a in adv[:-1]);ref[p]=E.tostring(r);write('reference-'+label+'.ofd',ref)
(w/'metric-expectations.json').write_text(json.dumps(expect,indent=2)+'\n');print(json.dumps(expect))
