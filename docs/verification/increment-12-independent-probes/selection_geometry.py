from pathlib import Path
import subprocess,xml.etree.ElementTree as E,json
work=Path(__file__).resolve().parent;out=work/'selection-bbox.xml';subprocess.run(['/usr/bin/pdftotext','-bbox-layout',str(work/'selection.pdf'),str(out)],check=True,capture_output=True)
source={'TPL':(25,68,60,12,74),'HOST':(25,36,60,12,42),'中文':(25,36,60,12,42),'office':(25,45,60,12,52),'ALPHA':(22,55,70,25,None),'ALPH':(22,55,70,25,None),'A':(22,55,70,25,None),'CLIPPED':(25,80,60,9,86),'HIDDEN':(55,80,40,9,86),'SECOND':(25,36,60,12,42)};records=[]
for word in E.parse(out).getroot().iter():
 if word.tag.split('}')[-1]!='word':continue
 text=word.text;bx,by,bw,bh,baseline=source[text];bounds=[20+float(word.attrib['xMin'])*25.4/72,30+float(word.attrib['yMin'])*25.4/72,20+float(word.attrib['xMax'])*25.4/72,30+float(word.attrib['yMax'])*25.4/72];x=(bounds[0]+bounds[2])/2;y=(bounds[1]+bounds[3])/2;assert bx<=x<=bx+bw and by<=y<=by+bh,(text,bounds);baselineIn=None if baseline is None else bounds[1]<=baseline<=bounds[3];assert baselineIn is not False,(text,baseline,bounds);records.append({'word':text,'boundsWorldMm':bounds,'centerWithinSourceBoundary':True,'baselineWithinTextBounds':baselineIn})
report={'passed':True,'words':records,'scope':'Programmatic Poppler conservative word bounds and source baseline/Boundary centers; not exact ink or GUI drag-selection acceptance. Clipped and alpha-zero words remain extractable.'};(work/'selection-bbox-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print('word bounds',len(records),'passed')
