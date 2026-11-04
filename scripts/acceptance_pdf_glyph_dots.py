#!/usr/bin/env python3
"""Whole original dotted document plus independent FontTools nominal glyph paths.
Curve positions are chord approximations; inherited strict raster failures stay false.
"""
from pathlib import Path
from io import BytesIO
from copy import deepcopy
import argparse,hashlib,json,math,os,subprocess,zipfile
import xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import RecordingPen
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for k in ['published','old-published','output']:p.add_argument('--'+k,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();ns='{http://www.ofdspec.org/2016}'
source=root/'samples/documents/round-dots/dots.ofd';source_hash=hashlib.sha256(source.read_bytes()).hexdigest();env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,functionalPassed=False,strictLibraryVisualPassed=False,calls=[],pairs=[],pixelTolerance=0,sourceInputSHA256=source_hash,newFullRestore=False,push=False,deploy=False)
def run(*args,old=False,external=False,exit=0):
    cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr)
def text(p):return[''.join((page.extract_text()or'').split())for page in PdfReader(p,strict=True).pages]
def pair(left,right):
    with Image.open(left)as x,Image.open(right)as y:
        assert x.size==y.size;u=x.convert('RGB').tobytes();v=y.convert('RGB').tobytes();d=[abs(a-b)for a,b in zip(u,v)];return dict(passed=u==v,differingChannels=sum(v!=0 for v in d),maxDifference=max(d,default=0))
def write_package(parts,p):
    with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
        for n,b in parts.items():z.writestr(n,b)
def first_target(page):return next(t for t in page.iter(ns+'TextObject')if ''.join(c.text or''for c in t.findall(ns+'TextCode'))=='A')
def nominal(parts,font,fill=False,direction=0,hscale=1):
    data=dict(parts);path='Doc_0/Pages/Page_1/Content.xml';page=E.fromstring(data[path]);target=first_target(page);code=target.find(ns+'TextCode');assert code is not None;size=float(target.attrib['Size']);units=font['head'].unitsPerEm;s=size/units;x=float(code.attrib.get('X',0));y=float(code.attrib.get('Y',0));h=hscale
    # Independently compose clockwise glyph rotation after horizontal ink scale.
    matrices={0:(s*h,0,0,-s),90:(0,s*h,s,0),180:(-s*h,0,0,s),270:(0,-s*h,-s,0)};A,B,C,D=matrices[direction]
    def point(p):return(A*p[0]+C*p[1]+x,B*p[0]+D*p[1]+y)
    recording=RecordingPen();font.getGlyphSet()[font.getBestCmap()[65]].draw(recording);commands=[]
    for op,args in recording.value:
        if op=='moveTo':commands.append(('M',[point(args[0])]))
        elif op=='lineTo':commands +=[('L',[point(v)])for v in args]
        elif op=='curveTo':assert len(args)==3;commands.append(('B',[point(v)for v in args]))
        elif op=='closePath':commands.append(('C',[]))
        else:raise AssertionError('Unimplemented nominal FontTools operation '+op)
    pathdata=' '.join(op+(' '+' '.join(format(c,'.17g')for p in points for c in p)if points else'')for op,points in commands)
    target.set('CharDirection',str(direction));target.set('HScale',str(hscale))
    if fill:
        target.set('Fill','true');target.set('Alpha','200')
        for kind,values,alpha in[('FillColor','20 40 180','64'),('StrokeColor','180 30 40','128')]:
            for old in target.findall(ns+kind):target.remove(old)
            E.SubElement(target,ns+kind,dict(Value=values,Alpha=alpha))
    modified_source=dict(data);modified_source[path]=E.tostring(page,encoding='utf-8');parent=next(e for e in page.iter()if target in list(e));index=list(parent).index(target)
    attrs={k:v for k,v in target.attrib.items()if k in['ID','Boundary','CTM','DrawParam','LineWidth','Alpha','Visible','Stroke','Fill']};attrs.update(Stroke='true',Fill='false');stroke=E.Element(ns+'PathObject',attrs)
    for c in target:
        if c.tag in[ns+'FillColor',ns+'StrokeColor',ns+'Clips',ns+'Actions']:stroke.append(deepcopy(c))
    E.SubElement(stroke,ns+'AbbreviatedData').text=pathdata;parent.remove(target);parent.insert(index,stroke)
    if fill:
        doc=E.fromstring(data['Doc_0/Document.xml']);maximum=doc.find('.//'+ns+'MaxUnitID');assert maximum is not None;fresh=int(maximum.text)+1;maximum.text=str(fresh);data['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8')
        overlay=deepcopy(stroke);overlay.set('ID',str(fresh));overlay.set('Stroke','false');overlay.set('Fill','true');parent.insert(index+1,overlay)
    data[path]=E.tostring(page,encoding='utf-8');return modified_source,data,commands
def dense_centers(commands,spacing=1,steps=65536):
    contours=[];points=None
    for op,v in commands:
        if op=='M':points=[v[0]];contours.append(points)
        elif op=='L':points.append(v[0])
        elif op=='C':
            if points[-1]!=points[0]:points.append(points[0])
        elif op=='B':
            a=points[-1];b,c,d=v
            for i in range(1,steps+1):
                t=i/steps;u=1-t;points.append(tuple(u*u*u*a[j]+3*u*u*t*b[j]+3*u*t*t*c[j]+t*t*t*d[j]for j in[0,1]))
    centers=[]
    for points in contours:
        remaining=0
        for a,b in zip(points,points[1:]):
            dx,dy=b[0]-a[0],b[1]-a[1];length=math.hypot(dx,dy);at=0
            if not length:continue
            while remaining<length-at:
                at+=remaining;centers.append((a[0]+dx*(at/length),a[1]+dy*(at/length)));remaining=spacing
            remaining-=length-at
    return centers
try:
    with zipfile.ZipFile(source)as z:original={n:z.read(n)for n in z.namelist()}
    font_names=[n for n in original if n.endswith('.otf')];assert len(font_names)==1;font=TTFont(BytesIO(original[font_names[0]]));base_commands=None
    for name,fill,direction,hscale in[('original',False,0,1),('filled',True,0,1),('turned',True,90,.75)]:
        mutated,control,commands=nominal(original,font,fill,direction,hscale);input=source if name=='original'else out/(name+'.ofd')
        if name!='original':write_package(mutated,input)
        nominal_path=out/(name+'-nominal.ofd');write_package(control,nominal_path)
        if name=='original':base_commands=commands
        for label,pkg in[('source',input),('nominal',nominal_path)]:
            pdf=out/f'{name}-{label}.pdf';run('convert-pdf',pkg,pdf,'--round-dots','source','--round-dot-flatness','.001')
            if label=='source':assert text(pdf)==['中文表单','中文测试A']
            for tool in['pdftocairo','pdftoppm']:
                run('/usr/bin/'+tool,'-f',1 if name=='original'else 2,'-l',2,'-scale-to-x',400,'-scale-to-y',320,'-png',pdf,out/f'{name}-{label}-{tool}',external=True)
        for tool in['pdftocairo','pdftoppm']:
            for page in([1,2]if name=='original'else[2]):
                gate=pair(out/f'{name}-source-{tool}-{page}.png',out/f'{name}-nominal-{tool}-{page}.png');r['pairs'].append(dict(case=name,tool=tool,page=page,**gate));assert gate['passed'],r['pairs'][-1]
    # A dense, independently evaluated Bernstein reference measures this sample's
    # chord-placement error. This is not a global error bound for the option.
    ops=PdfReader(out/'original-source.pdf',strict=True).pages[1].get_contents().operations;groups=[];group=[]
    for values,op in ops:
        if op==b'm':group.append((float(values[0])-.3,float(values[1])))
        if op==b'f'and group:groups.append(group);group=[]
    actual=groups[-1];expected=dense_centers(base_commands);assert len(actual)==len(expected);errors=[math.dist(x,y)for x,y in zip(actual,expected)];assert max(errors)<.001
    r['glyphPlacement']=dict(circles=len(actual),referenceCurves=2,samplesPerCurve=65536,maxObservedDistanceMm=max(errors),sampleCheckLimitMm=.001,globalBoundClaim=False)
    run('convert-pdf',source,out/'default.pdf');run('convert-pdf',source,out/'old-default.pdf',old=True);assert(out/'default.pdf').read_bytes()==(out/'old-default.pdf').read_bytes()
    run('convert-pdf',source,out/'linear-only.pdf','--round-dots','source',exit=1);assert not(out/'linear-only.pdf').exists()
    run('convert-pdf',source,out/'first-page.pdf','--round-dots','source','--pages','1');assert(out/'first-page.pdf').read_bytes()==(root/'artifacts/pdf-source-dots-163-probe/source.pdf').read_bytes()
    for page in[1,2]:run('render',source,page,400,320,out/f'native-{page}.png');assert(out/f'native-{page}.png').read_bytes()==(root/f'artifacts/round-dots-161-final-probe/native{page}.png').read_bytes()
    run('convert-pdf',source,out/'wrong-mode.pdf','--round-dot-flatness','.001',exit=1);assert not(out/'wrong-mode.pdf').exists()
    run('convert-pdf',source,out/'bad-tolerance.pdf','--round-dots','source','--round-dot-flatness','NaN',exit=1);assert not(out/'bad-tolerance.pdf').exists()
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=3,degrees=90)])))
    run('edit-ofd',plan,out/'edited.ofd',source);run('convert-pdf',out/'edited.ofd',out/'edited.pdf','--round-dots','source','--round-dot-flatness','.001');assert text(out/'edited.pdf')==['中文表单','中文表单','中文测试A']
    run('merge-ofd',out/'merged.ofd',source,out/'edited.ofd');run('convert-pdf',out/'merged.ofd',out/'merged.pdf','--round-dots','source','--round-dot-flatness','.001');assert text(out/'merged.pdf')==['中文表单','中文测试A','中文表单','中文表单','中文测试A']
    assert hashlib.sha256(source.read_bytes()).hexdigest()==source_hash
    inherited=root/'artifacts/pdf-source-dots-163-probe/completion-report.json';old=json.loads(inherited.read_text());r.update(functionalPassed=True,originalPagesConverted=2,originalUnicodePreserved=True,defaultRawPDFUnchanged=True,linearSourceFirstPagePDFUnchanged=True,nativeRawPNGsUnchanged=True,editedPages=3,mergedPages=5,sourceCircleOriginalStrictVisualPassed=old['strictVisualPassed'],sourceCircleOriginalGatesInherited=old['gates'],sourceCircleOriginalReportSHA256=hashlib.sha256(inherited.read_bytes()).hexdigest(),signatures='NOT_VERIFIED',Windows=False,macOS=False,GUI=False)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['calls','pairs','sourceCircleOriginalGatesInherited']},ensure_ascii=False))
raise SystemExit(1 if not r['passed']else 0)
