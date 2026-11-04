#!/usr/bin/env python3
"""Actual optional PDF source dots on unchanged161 input and selected pixel sets.
Strict visual false is retained; functional success is a separate relation.
"""
from pathlib import Path
from fractions import Fraction as F
import argparse,hashlib,json,os,subprocess
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for k in ['published','old-published','output']:p.add_argument('--'+k,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'empty-path').mkdir();(out/'clean').mkdir()
original=root/'artifacts/round-dots-161-final-probe';source=original/'dots.ofd';source_hash=hashlib.sha256(source.read_bytes()).hexdigest();env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,functionalPassed=False,strictVisualPassed=False,calls=[],pixelTolerance=0,gates=[],originalInputSHA256=source_hash,newFullRestore=False,push=False,deploy=False)
def run(*args,old=False,external=False,exit=0):
    cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s.stdout
def text(path):return[''.join((p.extract_text()or'').split())for p in PdfReader(path,strict=True).pages]
rows=[(20,8,0,1,(0,0,0),255),(35,8,2,1,(20,100,180),255),(50,8,6,1,(140,50,100),255),(65,3,0,2,(0,0,0),128)]
try:
    run('convert-pdf',source,out/'default.pdf');run('convert-pdf',source,out/'old-default.pdf',old=True);assert(out/'default.pdf').read_bytes()==(out/'old-default.pdf').read_bytes()==(original/'dots.pdf').read_bytes()
    run('convert-pdf',source,out/'explicit-pdf.pdf','--round-dots','pdf');assert(out/'explicit-pdf.pdf').read_bytes()==(out/'default.pdf').read_bytes()
    run('convert-pdf',source,out/'source.pdf','--round-dots','source','--pages','1');assert text(out/'source.pdf')==['中文表单']
    reader=PdfReader(out/'source.pdf',strict=True);ops=reader.pages[0].get_contents().operations;starts=[tuple(map(float,args))for args,op in ops if op==b'm'];wanted=[]
    for y,gap,phase,radius,color,alpha in rows:wanted +=[(x+radius,y)for x in range(10+(0 if phase==0 else gap-phase),90,gap)]
    assert starts==wanted;assert sum(op==b'c'for _,op in ops)==4*57 and sum(op==b'f'for _,op in ops)==4 and not any(op in[b'S',b'B',b'B*']for _,op in ops)
    r['PDFStructure']=dict(circles=len(starts),cubics=228,unionFills=4,strokedSourcePathOperators=0,localCircleStartsExact=True,sourcePageSelection=[1],outputPages=1)
    for mode in ['default','source']:
        for tool in ['pdftocairo','pdftoppm']:
            prefix=out/(mode+'-'+tool);run('/usr/bin/'+tool,'-f',1,'-singlefile','-scale-to-x',400,'-scale-to-y',320,'-png',out/(mode+'.pdf'),prefix,external=True)
            with Image.open(str(prefix)+'.png')as image:
                image=image.convert('RGB');assert image.size==(400,320)
                for index,(y,gap,phase,radius,color,alpha)in enumerate(rows):
                    centers=range(10+(0 if phase==0 else gap-phase),90,gap);g=dict(mode=mode,tool=tool,row=y,passed=True,differingChannels=0,maxDifference=0,checked=0)
                    for line in(original/f'queries-{index}.tsv').read_text().splitlines():
                        x,yy=map(F,line.split('\t'));core=min((x-c)**2+(yy-y)**2 for c in centers)<radius**2;px=int(x*4-F(1,2));py=int(yy*4-F(1,2));target=tuple((c*alpha+255*(255-alpha)+127)//255 for c in color)if core else(255,255,255);actual=image.getpixel((px,py));d=[abs(a-b)for a,b in zip(actual,target)];g['checked']+=1;g['differingChannels']+=sum(v!=0 for v in d);g['maxDifference']=max(g['maxDifference'],max(d))
                    g['passed']=g['differingChannels']==0;r['gates'].append(g)
    # Only this observed representation-specific relation is accepted; the
    # separate strict visual gate remains false when Splash differs.
    assert all(g['passed']for g in r['gates']if g['mode']=='source'and g['tool']=='pdftocairo')
    run('render',source,1,400,320,out/'native.png');assert(out/'native.png').read_bytes()==(original/'native1.png').read_bytes()
    # Original page2 contains unsupported zero-dashed glyph pens: refuse the
    # complete source, rather than silently discarding that page/text.
    run('convert-pdf',source,out/'whole-unsupported.pdf','--round-dots','source',exit=1);assert not(out/'whole-unsupported.pdf').exists()
    run('convert-pdf',source,out/'bad-mode.pdf','--round-dots','bogus',exit=1);assert not(out/'bad-mode.pdf').exists()
    sentinel=out/'exists.pdf';sentinel.write_bytes(b'keep');run('convert-pdf',source,sentinel,'--round-dots','source','--pages','1',exit=1);assert sentinel.read_bytes()==b'keep'
    plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='remove',pages=[2]),dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)])))
    run('edit-ofd',plan,out/'edited.ofd',source);run('convert-pdf',out/'edited.ofd',out/'edited.pdf','--round-dots','source');run('render',out/'edited.ofd',2,320,400,out/'edited.png');assert text(out/'edited.pdf')==['中文表单','中文表单']
    run('merge-ofd',out/'merged.ofd',out/'edited.ofd',out/'edited.ofd');run('convert-pdf',out/'merged.ofd',out/'merged.pdf','--round-dots','source');assert text(out/'merged.pdf')==['中文表单']*4
    assert hashlib.sha256(source.read_bytes()).hexdigest()==source_hash
    strict=all(g['passed']for g in r['gates']if g['mode']=='source');r.update(passed=strict,functionalPassed=True,strictVisualPassed=strict,defaultPDFRawBytesUnchanged=True,nativeRawPNGUnchanged=True,originalQueriesUnchanged=True,AAEdgesNotClaimed=True,editedPages=2,mergedPages=4,wholeOriginalSourceModeRejected=True,sourceCircleModeNotAllZeroDashes=True,signatureStatus='NOT_VERIFIED',Windows=False,macOS=False,GUI=False)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['calls','gates']},ensure_ascii=False))
raise SystemExit(0 if r['passed']else 1)
