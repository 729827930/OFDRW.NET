#!/usr/bin/env python3
"""Owned collection COLR0 ordinary-glyph probe: FontTools/raw OFD/pypdf and clean CLI."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,struct,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont,TTCollection
from fontTools.pens.recordingPen import RecordingPen
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,ordinaryGlyphEquivalencePassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
sha=lambda b:hashlib.sha256(b).hexdigest()
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def part(base,name):
 assert'\\'not in name and':'not in name
 v=posixpath.normpath(posixpath.join(posixpath.dirname(base),name)if not name.startswith('/')else name[1:]);assert v!='..'and not v.startswith('../')and not v.startswith('/');return v

def embedded(path):
 with zipfile.ZipFile(path)as z:
  dp=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(dp));out=[]
  for kind in ['PublicRes','DocumentRes']:
   for ref in doc.findall(q+'CommonData/'+q+kind):
    rp=part(dp,ref.text);res=E.fromstring(z.read(rp));rb=part(rp,res.attrib.get('BaseLoc','.')+'/placeholder')
    for f in res.findall(q+'Fonts/'+q+'Font'):
     path=part(rb,f.find(q+'FontFile').text);out.append(dict(name=f.attrib['FontName'],family=f.attrib.get('FamilyName'),path=path,data=z.read(path)))
  assert len(out)==2;return out

def pixels(x,y,label):
 with Image.open(x)as a,Image.open(y)as b:
  assert a.size==b.size;aa=a.convert('RGB').tobytes();bb=b.convert('RGB').tobytes();ds=[abs(x-y)for x,y in zip(aa,bb)];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=aa==bb);r['pairs'].append(row);assert aa==bb,row

def pdf(path,pages):
 d=PdfReader(path,strict=True);assert len(d.pages)==pages;texts=[''.join(v.extract_text().split())for v in d.pages];assert all('测试文字Mono'in t and'文字AB'in t and'表单测试Font'in t and'A文'in t for t in texts),texts;return d,texts

def tables(data,offset):
 out={}
 for i in range(struct.unpack_from('>H',data,offset+4)[0]):
  at=offset+12+16*i;tag=data[at:at+4].decode('ascii');checksum,start,size=struct.unpack_from('>III',data,at+4);out[tag]=(at,start,size,checksum)
 return out

def sum32(data):
 data=bytes(data)+b'\0'*((-len(data))%4);return sum(struct.unpack('>'+str(len(data)//4)+'I',data))&0xffffffff
try:
 source=a.assets/'collection-colour.ofd';control=a.assets/'collection-colour-control.ofd';src=embedded(source);ctrl=embedded(control);assert src[0]['path']==src[1]['path']and src[0]['data']==src[1]['data'];raw=src[0]['data'];original=w/'source.otc';original.write_bytes(raw)
 info=json.loads(run(['font-collection-info',original]).stdout);assert info['Count']==2 and all(v['IsCff']and v['GlyphCount']==757 for v in info['faces'])
 collection=TTCollection(io.BytesIO(raw),lazy=False);r['fontTools']=[]
 try:
  for i,f in enumerate(collection.fonts):
   assert f['COLR'].version==f['CPAL'].version==0;name=f['name'].getDebugName(6);assert name==src[i]['name']==f'OfdrwCollectionMono{i}-Regular';assert any(n.toUnicode()=='集合普通'+str(i)for n in f['name'].names if n.nameID==1)
   extracted=w/f'face-{i}.otf';run(['font-extract-face',original,extracted,i]);out=extracted.read_bytes();assert sum32(out)==0xb1b0afba
   with TTFont(io.BytesIO(out),recalcTimestamp=False)as extracted_font,TTFont(io.BytesIO(ctrl[i]['data']),recalcTimestamp=False)as c:
    assert set(f.reader.tables)==set(extracted_font.reader.tables);preserved=[]
    for tag in f.reader.tables:
     aa=bytearray(f.reader[tag]);bb=bytearray(extracted_font.reader[tag]);
     if tag=='head':aa[8:12]=bb[8:12]=b'\0'*4
     assert aa==bb,tag;preserved.append(str(tag))
    cmap=f.getBestCmap();base=cmap[ord('中')];assert list(f['COLR'].ColorLayers)==[base];assert[(v.name,v.colorID)for v in f['COLR'].ColorLayers[base]]==[(cmap[ord('文')],0),(cmap[ord('A')],1)]
    assert f.getGlyphOrder()==c.getGlyphOrder()==extracted_font.getGlyphOrder();assert cmap==c.getBestCmap()==extracted_font.getBestCmap();assert f['hmtx'].metrics==c['hmtx'].metrics==extracted_font['hmtx'].metrics
    fs=f.getGlyphSet();cs=c.getGlyphSet();es=extracted_font.getGlyphSet();ordinary=0
    for glyph in f.getGlyphOrder():
     if glyph==base:continue
     pens=[]
     for gs in[fs,cs,es]:pen=RecordingPen();gs[glyph].draw(pen);pens.append(pen.value)
     assert pens[0]==pens[1]==pens[2];ordinary+=1
    assert ordinary==756;r['fontTools'].append(dict(face=i,postScriptName=name,ordinaryGlyphOutlinesCompared=ordinary,colorBase=f.getGlyphID(base),allCmapMetricsEqual=True,preservedTables=preserved,excludedHeadBytes=[8,12],extractedChecksum='b1b0afba',sourceCollectionSha256=sha(raw),extractedSha256=sha(out)))
  cmap=collection.fonts[0].getBestCmap();g=cmap[ord('A')];assert collection.fonts[1]['hmtx'][g][0]-collection.fonts[0]['hmtx'][g][0]==40
 finally:
  for f in collection.fonts:f.close()
 fonts=json.loads(run(['inspect-fonts',source]).stdout);assert[v['FaceIndex']for v in fonts['fonts']]==[0,1]and fonts['usage']['Sources']==1 and fonts['usage']['Faces']==2;aliases=json.loads(run(['inspect-font-aliases',source]).stdout);assert[v['FaceIndex']for v in aliases['fonts']]==[0,1]
 for label,path in [('source',source),('control',control)]:
  run(['convert-pdf',path,w/(label+'.pdf')]);_,texts=pdf(w/(label+'.pdf'),2);r[label+'PdfUnicode']=texts
  for page in[1,2]:
   run(['render',path,page,200,160,w/f'{label}-native-{page}.png']);run(['export-svg',path,page,2,w/f'{label}-{page}.svg']);cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 for page in[1,2]:
  pixels(w/f'source-native-{page}.png',w/f'control-native-{page}.png',f'Native-source-control-{page}');pixels(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo-source-control-{page}');assert(w/f'source-{page}.svg').read_bytes()==(w/f'control-{page}.svg').read_bytes()
 assert(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes();r['PDFBytesEqual']=True;r['SVGBytesEqualBothPages']=True
 doc=PdfReader(w/'source.pdf',strict=True);seen=set();fonts_seen=set();charprocs=0
 def inspect(resources):
  global charprocs
  rs=resources.get_object()
  for ref in rs.get('/Font',{}).get_object().values()if'/Font'in rs else[]:
   f=ref.get_object();assert f['/Subtype']=='/Type3';fonts_seen.add((ref.idnum,ref.generation));charprocs+=len(f['/CharProcs']);assert all(v.get_object().get_data()for v in f['/CharProcs'].values())
  for ref in rs.get('/XObject',{}).get_object().values()if'/XObject'in rs else[]:
   key=(ref.idnum,ref.generation)
   if key in seen:continue
   seen.add(key);ob=ref.get_object();assert ob['/Subtype']=='/Form';inspect(ob['/Resources'])
 for page in doc.pages:inspect(page['/Resources'])
 assert len(fonts_seen)>=2 and charprocs>0;r['pdfVectors']=dict(type3Fonts=len(fonts_seen),charProcVisits=charprocs,vectorForms=len(seen),noImageFallback=True)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf(w/'merged.pdf',5);run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg']);run(['inspect-fonts',w/'merged.ofd'])
 for command,args,extension in[('convert-pdf',[],'.pdf'),('export-svg',[1,2],'.svg'),('render',[1,200,160],'.png')]:
  target=w/('color-refused'+extension);run([command,a.assets/'collection-colour-refused.ofd',*args,target],1);assert not target.exists()and'COLR color presentation'in r['calls'][-1]['stderr']
 # Unsupported metadata in only the second candidate: first face still has
 # valid original tables. No CRC shortcut and no silent skip of bad candidate.
 bad=bytearray(raw);offset=struct.unpack_from('>I',bad,16)[0];record,start,size,_=tables(bad,offset)['COLR'];payload=bytearray(bad[start:start+size]);struct.pack_into('>H',payload,0,1);new=(len(bad)+3)&~3;bad+=b'\0'*(new-len(bad))+payload;struct.pack_into('>III',bad,record+4,sum32(payload),new,size);broken=w/'bad-second.otc';broken.write_bytes(bad)
 run(['font-extract-face',broken,w/'valid-first.otf',0]);run(['font-extract-face',broken,w/'bad-second.otf',1],1);assert not(w/'bad-second.otf').exists()and'COLR0/CPAL0'in r['calls'][-1]['stderr']
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'bad-candidate.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():out.writestr(name,bytes(bad)if name==src[0]['path']else z.read(name))
 run(['inspect-fonts',w/'bad-candidate.ofd'],1);assert'COLR0/CPAL0'in r['calls'][-1]['stderr']
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['ordinaryGlyphEquivalencePassed']=True;r['pdfRendererCalls']=4;r['scope']='Two CFF1 collection faces, ordinary glyphs only; same-backend source/control0, not color drawing/cross-backend/fullvisual/Java/API parity. Malformed/unselected candidate fails; no system fallback.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
