#!/usr/bin/env python3
"""Owned OFD/FontTools oracle and real published CLI; no product geometry reused.

The raw PDF text layer, independent SVG pixels and negative CLI behaviour are
acceptance gates. Cross-backend raster differences are reported separately.
"""
from pathlib import Path
import argparse,hashlib,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
from PIL import Image
from pypdf import PdfReader
from svg_rasterizer import render

if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--source',required=True);p.add_argument('--output',required=True);a=p.parse_args()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
out=Path(a.output).absolute();assert not out.exists();out.mkdir();cli=Path(a.published).resolve(strict=True)/'Ofdrw.Cli';source=Path(a.source).resolve(strict=True);calls=[]
def run(name,args,expected=0):
 r=subprocess.run(list(map(str,args)),cwd=out,capture_output=True,text=True,timeout=180);(out/(name+'.stdout')).write_text(r.stdout);(out/(name+'.stderr')).write_text(r.stderr);calls.append(dict(name=name,exitCode=r.returncode,expected=expected));assert r.returncode==expected,(name,r.stdout,r.stderr)
 if expected:assert r.stderr and 'Unhandled exception'not in r.stderr
 return r
O='{http://www.ofdspec.org/2016}';S='http://www.w3.org/2000/svg';E.register_namespace('',S)
def svg(name,**attrs):return E.Element('{'+S+'}'+name,attrs)
with zipfile.ZipFile(source)as z:
 data={n:z.read(n)for n in z.namelist()};page_name='Doc_0/Pages/Page_0/Content.xml';page=E.fromstring(data[page_name])
 # A separately owned body-only control keeps original writer bytes archived;
 # removing the template is explicit, never used to replace the full sample.
 for t in list(page.findall(O+'Template')):page.remove(t)
 data[page_name]=E.tostring(page,encoding='utf-8');body=out/'body.ofd'
 with zipfile.ZipFile(body,'x',zipfile.ZIP_DEFLATED)as target:
  for n,b in data.items():target.writestr(n,b)
 res=E.fromstring(data['Doc_0/PublicRes.xml']);doc=E.fromstring(data['Doc_0/Document.xml']);box=list(map(float,doc.find('.//'+O+'PhysicalBox').text.split()));text=page.find('.//'+O+'TextObject');assert text is not None and text.get('Stroke')=='true'
 pen=next(n for n in res.findall('.//'+O+'DrawParam')if n.get('ID')==text.get('DrawParam'));width=float(text.get('LineWidth',pen.get('LineWidth','.353')));boundary=list(map(float,text.get('Boundary').split()));ctm=list(map(float,text.get('CTM','1 0 0 1 0 0').split()));assert width>0
 ff=next(n for n in res.findall('.//'+O+'Font')if n.get('ID')==text.get('Font'));font_bytes=data['Doc_0/Res/'+ff.find(O+'FontFile').text]
 with TTFont(io.BytesIO(font_bytes))as font:
  gs=font.getGlyphSet();cmap=font.getBestCmap();scale=float(text.get('Size'))/font['head'].unitsPerEm;hs=float(text.get('HScale','1'));units=font['head'].unitsPerEm
  root=svg('svg',width='120',height='80',viewBox='0 0 120 80');defs=svg('defs');root.append(defs)
  outer=svg('g',transform='matrix(2 0 0 2 '+str(-2*box[0])+' '+str(-2*box[1])+')');root.append(outer)
  cp=svg('clipPath',id='boundary',clipPathUnits='userSpaceOnUse');cp.append(svg('rect',x=str(boundary[0]),y=str(boundary[1]),width=str(boundary[2]),height=str(boundary[3])));defs.append(cp)
  frame=svg('g',**{'clip-path':'url(#boundary)'});outer.append(frame);ctm[4]+=boundary[0];ctm[5]+=boundary[1];placed=svg('g',transform='matrix('+' '.join(map(str,ctm))+')');frame.append(placed)
  clips=text.find(O+'Clips');assert clips.get('TransFlag')=='true';assert len(clips)==1;area=clips[0][0];assert not area.attrib;path=area[0];assert path.get('Stroke')=='false'and path.get('Fill')=='true';parts=path.find(O+'AbbreviatedData').text.split();parts[-1]='Z';cp=svg('clipPath',id='local',clipPathUnits='userSpaceOnUse');cp.append(svg('path',d=' '.join(parts)));defs.append(cp);placed.set('clip-path','url(#local)')
  def color(name):
   n=text.find(O+name);n=pen.find(O+name)if n is None else n
   return ('rgb('+','.join(n.get('Value').split())+')',str(int(n.get('Alpha','255'))*int(text.get('Alpha','255'))/65025))
  stroke,sa=color('StrokeColor');fill,fa=color('FillColor');source_text='';glyphs=0;pdf_glyph_paths=[]
  for code in text.findall(O+'TextCode'):
   x=float(code.get('X'));y=float(code.get('Y'));chars=code.text;dx=list(map(float,code.get('DeltaX','').split()));assert len(dx)==len(chars)-1;source_text+=chars
   for i,ch in enumerate(chars):
    dest=SVGPathPen(gs);gs[cmap[ord(ch)]].draw(TransformPen(dest,(scale*hs,0,0,-scale,x,y)));d=dest.getCommands();glyphs+=1
    record=DecomposingRecordingPen(gs);gs[cmap[ord(ch)]].draw(TransformPen(record,(scale*hs,0,0,-scale,x,y)));pdf_path=[]
    for op,points in record.value:
     assert op in ['moveTo','lineTo','curveTo','closePath','endPath'];pdf_op={'moveTo':'m','lineTo':'l','curveTo':'c','closePath':'h','endPath':'h'}[op];pdf_path.append((' '.join(format(v,'.17g')for pt in points for v in pt)+' '+pdf_op).strip())
    pdf_glyph_paths.append('\n'.join(pdf_path))
    placed.append(svg('path',d=d,fill='none',stroke=stroke,**{'stroke-opacity':sa,'stroke-width':str(width),'stroke-linecap':'butt','stroke-linejoin':'miter','stroke-miterlimit':'3.528'}))
    if text.get('Fill','true')=='true':placed.append(svg('path',d=d,fill=fill,**{'fill-opacity':fa}))
    if i<len(dx):x+=dx[i]
 reference=out/'fonttools-independent.svg';E.ElementTree(root).write(reference,encoding='utf-8',xml_declaration=True)
 # A real independent raw vector PDF isolates PDF backend behaviour without
 # importing a product path, coordinate or clip implementation.
 ps=72/25.4;rgb=lambda n:' '.join(str(int(v)/255)for v in pen.find(O+n).get('Value').split())
 content=f'q {ps} 0 0 {-ps} {-box[0]*ps} {(box[1]+box[3])*ps} cm\n'+' '.join(map(str,boundary))+' re W n\n'+' '.join(map(str,ctm))+' cm\n0 0 40 12 re W n\n/Ink gs\n'+rgb('StrokeColor')+' RG\n'+rgb('FillColor')+' rg\n'+str(width)+' w 0 J 0 j 3.528 M [] 0 d\n'
 for path in pdf_glyph_paths:content+=path+'\nS\n'+(path+'\nf\n'if text.get('Fill','true')=='true'else'')
 content+='Q\n';stream=content.encode('ascii');objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Count 1 /Kids [3 0 R] >>',f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {box[2]*ps} {box[3]*ps}] /Resources << /ExtGState << /Ink 5 0 R >> >> /Contents 4 0 R >>'.encode(),b'<< /Length '+str(len(stream)).encode()+b' >>\nstream\n'+stream+b'endstream',f'<< /Type /ExtGState /ca {fa} /CA {sa} >>'.encode()];raw=bytearray(b'%PDF-1.7\n');offsets=[]
 for i,obj in enumerate(objects,1):offsets.append(len(raw));raw+=f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
 xref=len(raw);raw+=f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode()+b''.join(f'{n:010d} 00000 n \n'.encode()for n in offsets)+f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode();(out/'fonttools-independent.pdf').write_bytes(raw)
run('svg',[cli,'export-svg',body,1,2,out/'actual.svg']);run('pdf',[cli,'convert-pdf',body,out/'actual.pdf']);run('native',[cli,'render',body,1,120,80,out/'native.png'])
render(reference,out/'fonttools-independent.png');render(out/'actual.svg',out/'actual-svg.png')
expected=Image.open(out/'fonttools-independent.png').convert('RGB');actual=Image.open(out/'actual-svg.png').convert('RGB');different=sum(x!=y for x,y in zip(expected.tobytes(),actual.tobytes()));assert different==0,('independentFontToolsSVGZero',different)
pdf=PdfReader(out/'actual.pdf');assert len(pdf.pages)==1;extracted=pdf.pages[0].extract_text();assert extracted.strip()==source_text,(extracted,source_text)
ops=pdf.pages[0].get_contents().operations;assert sum(op==b'S'for _,op in ops)==glyphs;assert sum(op==b'f'for _,op in ops)>=glyphs;assert any(op==b'w'and abs(float(v[0])-width)<1e-12 for v,op in ops)
run('pdf-text',['pdftotext','-enc','UTF-8',out/'actual.pdf',out/'poppler.txt']);assert(out/'poppler.txt').read_text().strip()==source_text
run('pdf-render',['pdftocairo','-png','-singlefile','-scale-to-x','120','-scale-to-y','80',out/'actual.pdf',out/'actual-pdf'])
run('pdf-independent-render',['pdftocairo','-png','-singlefile','-scale-to-x','120','-scale-to-y','80',out/'fonttools-independent.pdf',out/'fonttools-independent-pdf'])
run('full-pdf',[cli,'convert-pdf',source,out/'full.pdf']);full=PdfReader(out/'full.pdf');assert len(full.pages)==1;assert full.pages[0].extract_text().count('中A')==1 and full.pages[0].extract_text().count('中文')==1
plan=out/'edit.json';plan.write_text(json.dumps(dict(operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)],modificationDate='2026-11-01')))
run('edit',[cli,'edit-ofd',plan,out/'edited.ofd',source]);run('merge',[cli,'merge-ofd',out/'merged.ofd',source,out/'edited.ofd']);run('merged-pdf',[cli,'convert-pdf',out/'merged.ofd',out/'merged.pdf']);merged=PdfReader(out/'merged.pdf');assert len(merged.pages)==3
for page in merged.pages:assert page.extract_text().count('中A')==1 and page.extract_text().count('中文')==1
bad=E.fromstring(data[page_name]);bad.find('.//'+O+'TextObject').set('LineWidth','0');data[page_name]=E.tostring(bad,encoding='utf-8')
with zipfile.ZipFile(out/'bad.ofd','x',zipfile.ZIP_DEFLATED)as z:
 for n,b in data.items():z.writestr(n,b)
for label,args,target in [('bad-svg',['export-svg',out/'bad.ofd',1,2,out/'bad.svg'],out/'bad.svg'),('bad-pdf',['convert-pdf',out/'bad.ofd',out/'bad.pdf'],out/'bad.pdf'),('bad-native',['render',out/'bad.ofd',1,120,80,out/'bad.png'],out/'bad.png')]:run(label,[cli,*args],1);assert not target.exists()
run('no-overwrite',[cli,'convert-pdf',body,out/'actual.pdf'],1)
def delta(name):
 image=Image.open(out/name).convert('RGB');assert image.size==expected.size;return dict(differentChannels=sum(x!=y for x,y in zip(expected.tobytes(),image.tobytes())),maxChannelError=max(abs(x-y)for x,y in zip(expected.tobytes(),image.tobytes())),originalZeroGatePassed=expected.tobytes()==image.tobytes())
report=dict(passed=True,CLI=calls,independentFontToolsSVGZeroDifferentChannels=different,sourceUnicode=source_text,PDFPypdfAndPopplerExactText=True,PDFStrokeOperations=glyphs,PDFPages=[1,1,3],fontSHA256=hashlib.sha256(font_bytes).hexdigest(),unitsPerEm=units,zeroThresholdDiagnostics=dict(native=delta('native.png'),PDFCairo=delta('actual-pdf.png')),platform=sys.platform,fullVisualAcceptanceClaimed=False,upstreamAWTPenPixelParityClaimed=False)
actual_pdf=Image.open(out/'actual-pdf.png').convert('RGB').tobytes();oracle_pdf=Image.open(out/'fonttools-independent-pdf.png').convert('RGB').tobytes();report['independentPDFCairoVersusActualPDFCairoZero']=dict(passed=actual_pdf==oracle_pdf,tolerance=0,differentChannels=sum(x!=y for x,y in zip(actual_pdf,oracle_pdf)),maxChannelError=max(abs(x-y)for x,y in zip(actual_pdf,oracle_pdf)));report['independentPDFCairoVersusIndependentSVG']=delta('fonttools-independent-pdf.png')
(out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False))
