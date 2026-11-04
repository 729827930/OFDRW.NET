#!/usr/bin/env python3
"""Missing DeltaX: independent hmtx, original Java method, actual CLI and PDF matrices.
Same-backend source/explicit-control pairs use zero tolerance, not an AA parity claim.
"""
import argparse, hashlib, json, os, subprocess, zipfile
from pathlib import Path
from io import BytesIO
import xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import BoundsPen
from pypdf import PdfReader

p=argparse.ArgumentParser()
for k in ['published','old-published','assets','upstream','output']:p.add_argument('--'+k,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,calls=[],zeroTolerance=0,wholeLibraryVisualAcceptancePassed=False,unrelatedVisualGatesInherited=True)
def run(*args,old=False,external=False,exit=0,compat=True):
    cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)]
    if not external and not old and compat and args[0]in['render','convert-pdf','export-svg']:cmd+=['--missing-deltax','font']
    s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s.stdout
def pixel_gate(x,y):
    with Image.open(x)as left,Image.open(y)as right:
        assert left.size==right.size;u=left.convert('RGB').tobytes();v=right.convert('RGB').tobytes();d=[abs(a-b)for a,b in zip(u,v)]
        return dict(passed=u==v,differingChannels=sum(x!=0 for x in d),maxDifference=max(d,default=0))
def text(name):return [''.join((p.extract_text()or'').split())for p in PdfReader(out/name,strict=True).pages]
def visible_matrices(pdf,page):
    ops=PdfReader(pdf,strict=True).pages[page].get_contents().operations;matrices=[]
    for i,(args,op)in enumerate(ops):
        if op==b'Do':
            assert i>0 and ops[i-1][1]==b'cm';matrices.append([float(v)for v in ops[i-1][0]])
    return matrices
def generated_docid_relation(left,right):
    """Generated document identities may differ; preserve raw false and prove scope.
    No PDF bytes are rewritten. All other bytes, including streams/xref, must match.
    """
    x=PdfReader(left,strict=True);y=PdfReader(right,strict=True);u=left.read_bytes();v=right.read_bytes();key='/OfdDocumentInfo0'
    assert set(x.metadata)==set(y.metadata)
    assert all(x.metadata[k]==y.metadata[k]for k in x.metadata if k!=key)
    a=E.fromstring(x.metadata[key]);b=E.fromstring(y.metadata[key]);ns='{http://www.ofdspec.org/2016}';ai=a.find(ns+'DocID');bi=b.find(ns+'DocID');assert ai is not None and bi is not None
    ida=ai.text;idb=bi.text;assert ida and idb and len(ida)==len(idb)==32 and all(c in'0123456789abcdef'for c in ida+idb)
    pa=ida.encode('utf-16-be').hex().upper().encode();pb=idb.encode('utf-16-be').hex().upper().encode();assert u.count(pa)==v.count(pb)==1
    ai.text=bi.text='generated-identity';assert E.tostring(a)==E.tostring(b)
    assert u.replace(pa,b'0'*len(pa))==v.replace(pb,b'0'*len(pb))
    return dict(rawBytesEqual=u==v,onlyGeneratedDocIDDifference=True,documentIDs=[ida,idb],allOtherRawPDFBytesEqual=True,PDFBytesRewritten=False)
try:
    source=(a.assets/'natural-advance.ofd').resolve();control=(a.assets/'natural-advance-control.ofd').resolve();input_hashes={str(f):hashlib.sha256(f.read_bytes()).hexdigest()for f in[source,control]}
    with zipfile.ZipFile(source)as z:parts={n:z.read(n)for n in z.namelist()}
    with zipfile.ZipFile(control)as z:nominal={n:z.read(n)for n in z.namelist()}
    assert parts.keys()==nominal.keys();font_names=[n for n in parts if n.endswith('.otf')];assert len(font_names)==1
    font=TTFont(BytesIO(parts[font_names[0]]));units=font['head'].unitsPerEm;cmap=font.getBestCmap();hmtx=font['hmtx'].metrics;glyphset=font.getGlyphSet();bounds={}
    def has_ink(g):
        if g not in bounds:
            pen=BoundsPen(glyphset);glyphset[g].draw(pen);bounds[g]=pen.bounds
        return bounds[g]is not None
    checked_codes=0;metric_cases={(0,1000,10),(600,1000,10),(700,1000,10)};expected={}
    for name,data in parts.items():
        if not name.endswith('.xml'):continue
        x=E.fromstring(data);y=E.fromstring(nominal[name]);sx=list(x.iter(q+'TextCode'));sy=list(y.iter(q+'TextCode'));assert len(sx)==len(sy)
        for s,c in zip(sx,sy):
            value=s.text or'';assert value==(c.text or'')and'DeltaX'not in s.attrib
            owner=next(e for e in x.iter()if s in list(e));size=float(owner.attrib['Size']);advances=[hmtx[cmap[ord(ch)]][0]/units*size for ch in value[:-1]];assert [float(v)for v in c.attrib.get('DeltaX','').split()]==advances
            checked_codes+=1;local_x=float(s.attrib.get('X',0));local_y=float(s.attrib.get('Y',0));visible=[]
            for ch in value:
                gid=cmap[ord(ch)];width=hmtx[gid][0];metric_cases.add((width,units,size))
                if has_ink(gid):visible.append([size/units,0,0,-size/units,local_x,local_y])
                local_x+=(width/units*size if width else size)
            expected[value]=visible
    # Compile the exact pinned method body, with a deliberately minimal width
    # carrier instead of FontBox. This isolates its arithmetic, not all AWT.
    upstream=a.upstream.resolve();pin=subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip();assert pin=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
    upstream_file=upstream/'ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java';raw=upstream_file.read_text();start=raw.index('    static double estimateAdvanceWidth(');begin=raw.index('{',start);depth=1;end=begin+1
    while depth:
        depth+=int(raw[end]=='{')-int(raw[end]=='}');end+=1
    method=raw[start:end];java=out/'OriginalAdvanceMethod.java';java.write_text('import java.util.*; import java.nio.file.*;\npublic final class OriginalAdvanceMethod {\nstatic class TrueTypeFont {final int width;TrueTypeFont(int w){width=w;}double getAdvanceWidth(int gid){return width;}}\n'+method+'\npublic static void main(String[] a)throws Exception{for(String row:Files.readAllLines(Path.of(a[0]))){var f=row.split("\\t");System.out.println(estimateAdvanceWidth(new TrueTypeFont(Integer.parseInt(f[0])),7,Double.parseDouble(f[2]),List.of(1d/Integer.parseInt(f[1]))));}}\n}\n')
    cases=sorted(metric_cases);tsv=out/'metric-cases.tsv';tsv.write_text(''.join(f'{w}\t{u}\t{s:.17g}\n'for w,u,s in cases));run('/usr/bin/java','com.sun.tools.javac.Main','-d',out,java,external=True);java_values=[float(v)for v in run('/usr/bin/java','-cp',out,'OriginalAdvanceMethod',tsv,external=True).splitlines()];assert len(java_values)==len(cases)
    r['fontTools']=dict(unitsPerEm=units,codesChecked=checked_codes,fontSHA256=hashlib.sha256(parts[font_names[0]]).hexdigest())
    r['originalJavaMethod']=dict(pin=pin,sourceSHA256=hashlib.sha256(upstream_file.read_bytes()).hexdigest(),methodSHA256=hashlib.sha256(method.encode()).hexdigest(),widthCarrierNotFullAWT=True,cases=[dict(width=w,units=u,size=s,java=actual,managedFormula=(w/u*s if w else s),binary64Equal=actual==(w/u*s if w else s))for(w,u,s),actual in zip(cases,java_values)],notArbitraryFontMatrixParity=True)
    for suffix,input in [('source',source),('control',control)]:
        run('inspect',input);run('convert-pdf',input,out/(suffix+'.pdf'))
        for page in[1,2]:run('render',input,page,400,320,out/f'{suffix}-{page}.png');run('export-svg',input,page,4,out/f'{suffix}-{page}.svg')
    r['nativePairs']=[pixel_gate(out/f'source-{p}.png',out/f'control-{p}.png')for p in[1,2]];assert all(g['passed']for g in r['nativePairs'])
    assert(out/'source.pdf').read_bytes()==(out/'control.pdf').read_bytes();assert all((out/f'source-{p}.svg').read_bytes()==(out/f'control-{p}.svg').read_bytes()for p in[1,2])
    expected_pages=[expected['中文表单']+expected['中文测试 AB']+expected['项目编号 123'],expected['内容说明 ABC']]
    r['visiblePDFMatrices']=[]
    for page,wanted in enumerate(expected_pages):
        actual=visible_matrices(out/'source.pdf',page);assert actual==wanted,(actual,wanted);r['visiblePDFMatrices'].append(dict(page=page+1,glyphs=len(actual),actual=actual,expected=wanted,passed=True,scope='Glyph-local cm only; parent Boundary/Composite/page transforms are not these matrix assertions.'))
    assert text('source.pdf')==['中文表单中文测试AB项目编号123','内容说明ABC']
    for suffix,input in [('source',source),('control',control)]:run('render',input,1,400,320,out/f'old-{suffix}.png',old=True);run('convert-pdf',input,out/f'old-{suffix}.pdf',old=True)
    old_gate=pixel_gate(out/'old-source.png',out/'old-control.png');assert not old_gate['passed'];assert(out/'old-control.pdf').read_bytes()==(out/'control.pdf').read_bytes()
    r['legacyDeclaredVsNaturalFalse']=old_gate;r['oldPDFMatricesOriginalFalse']=visible_matrices(out/'old-source.pdf',0);assert r['oldPDFMatricesOriginalFalse']!=expected_pages[0]
    run('render',source,1,400,320,out/'declared-source.png',compat=False);run('convert-pdf',source,out/'declared-source.pdf',compat=False)
    assert(out/'declared-source.png').read_bytes()==(out/'old-source.png').read_bytes();assert(out/'declared-source.pdf').read_bytes()==(out/'old-source.pdf').read_bytes()
    run('export-svg',source,1,4,out/'declared-source.svg',compat=False,exit=1);assert not(out/'declared-source.svg').exists()
    r['PDFBackendPairs']=[]
    for tool in['pdftocairo','pdftoppm']:
        for suffix in['source','control']:run('/usr/bin/'+tool,'-f',1,'-l',2,'-scale-to-x',400,'-scale-to-y',320,'-png',out/(suffix+'.pdf'),out/(tool+'-'+suffix),external=True)
        for page in[1,2]:
            gate=pixel_gate(out/f'{tool}-source-{page}.png',out/f'{tool}-control-{page}.png');r['PDFBackendPairs'].append(dict(tool=tool,page=page,**gate));assert gate['passed']
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=3,degrees=90)])))
    for suffix,input in [('source',source),('control',control)]:
        edit=out/f'edited-{suffix}.ofd';run('edit-ofd',plan,edit,input);run('convert-pdf',edit,out/f'edited-{suffix}.pdf');run('render',edit,3,320,400,out/f'edited-{suffix}.png');merged=out/f'merged-{suffix}.ofd';run('merge-ofd',merged,input,edit);run('convert-pdf',merged,out/f'merged-{suffix}.pdf');run('render',merged,1,400,320,out/f'merged-{suffix}.png')
    r['editedPair']=pixel_gate(out/'edited-source.png',out/'edited-control.png');r['mergedPair']=pixel_gate(out/'merged-source.png',out/'merged-control.png');assert r['editedPair']['passed']and r['mergedPair']['passed']
    assert len(text('edited-source.pdf'))==3 and len(text('merged-source.pdf'))==5
    r['editedMergedDocIDRelations']={name:generated_docid_relation(out/f'{name}-source.pdf',out/f'{name}-control.pdf')for name in['edited','merged']}
    assert text('edited-source.pdf')==['中文表单中文测试AB项目编号123','中文表单中文测试AB项目编号123','内容说明ABC']
    assert text('merged-source.pdf')==['中文表单中文测试AB项目编号123','内容说明ABC','中文表单中文测试AB项目编号123','中文表单中文测试AB项目编号123','内容说明ABC']
    for mode,cmd in [('png',['render',source,1,400,320]),('pdf',['convert-pdf',source]),('svg',['export-svg',source,1,4])]:
        target=out/('invalid-mode.'+mode);run(*cmd,target,'--missing-deltax','bogus',compat=False,exit=1);assert not target.exists()
    sentinel=out/'exists.pdf';sentinel.write_bytes(b'keep');run('convert-pdf',source,sentinel,exit=1);assert sentinel.read_bytes()==b'keep'
    assert all(hashlib.sha256(Path(p).read_bytes()).hexdigest()==h for p,h in input_hashes.items())
    r.update(passed=True,inputHashes=input_hashes,explicitFontMetricsMode=True,defaultPolicyPreserved=True,sourceUnicodeUnchanged=True,rawSourceBaselineExtractionScope='Source extraction implementation unchanged; no independent baseline extraction comparison claimed',explicitControlPDFUnchangedVersus161=True,sourcePages=2,editedPages=3,mergedPages=5,basePDFAndSVGPairsByteIdentical=True,signatures='NOT_VERIFIED',Windows=False,macOS=False,GUI=False,newFullRestore=False,newBundle=False,push=False,deploy=False)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['calls','visiblePDFMatrices','oldPDFMatricesOriginalFalse','originalJavaMethod']},ensure_ascii=False))
