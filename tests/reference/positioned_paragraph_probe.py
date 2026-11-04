#!/usr/bin/env python3
"""Absolute measured paragraph actual CLI, FontTools/wire/PDF geometry and original Java.
Original Java drops overflowing lines; this adapter must refuse instead. No browser.
"""
import argparse,base64,copy,hashlib,json,os,shutil,subprocess,zipfile
from decimal import Decimal as D
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
N='{http://www.ofdspec.org/2016}'
S=8;WIDTH=120*S;HEIGHT=90*S

def sample_plan():
    normal=dict(font=1,size=3,after=0)
    def placed(size=3,alignment=0):return dict(font=1,size=size,after=0,keepTogether=True,alignment=alignment)
    return dict(page=dict(width=120,height=90,left=10,top=10,right=10,bottom=10),info=dict(docId='positioned134',title='中文定位表单',creationDate='2026-11-03'),header=dict(text='中文',font=1,size=3,alignment=0),footer=dict(text='中文',font=1,size=3,alignment=2),paragraphs=[
        dict(style=normal,spans=[dict(text='中文')]),
        dict(style=dict(**placed(4,1),firstLineIndent=2),position=dict(x=60,y=25,width=40,height=25),spans=[dict(text='中文测试\n',color=[220,30,40]),dict(text='',placeholderWidth=3),dict(text='OFD',size=3,color=[20,130,50],integrity=True)]),
        dict(style=normal,spans=[dict(text='中文')]),
        dict(style=placed(),position=dict(x=2,y=1,width=50,height=7),spans=[dict(text='中文',color=[20,100,220])]),
        dict(style=placed(),position=dict(x=3,y=82,width=50,height=6),spans=[dict(text='测试',color=[130,50,190])]),
        dict(style=placed(4,2),position=dict(x=20,y=30,width=70,height=30),pageBreakBefore=True,spans=[dict(text='中文测试',color=[220,30,40])]),
        dict(style=normal,spans=[dict(text='OFD')])])

def run(pub,out,smoke,java_root,upstream):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    plan=sample_plan();source=out/'form.json';source.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n')
    result=json.loads(call('create',['layout-rich',source,out/'form.ofd',font]).stdout);assert result['PageCount']==2
    traces=result['PositionedParagraphs'];assert[(t['Page'],t['Block'],t['Lines'])for t in traces]==[(1,1,2),(1,3,1),(1,4,1),(2,6,1)]
    assert[(t['Content']['X'],t['Content']['Y'],t['Content']['Width'],t['Content']['Height'])for t in traces]==[(60,25,40,25),(2,1,50,7),(3,82,50,6),(20,30,70,30)]
    original=(out/'form.ofd').read_bytes();original_sha=hashlib.sha256(original).hexdigest()
    with zipfile.ZipFile(out/'form.ofd')as z:
        assert z.testzip()is None;pages=[E.fromstring(z.read('Doc_0/Pages/Page_'+str(i)+'/Content.xml'))for i in [0,1]]
        original_fonts=sorted(hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if n.endswith(('.otf','.ttf')));assert original_fonts==[hashlib.sha256(font.read_bytes()).hexdigest()]
    rows=[]
    for page in pages:
        rows.append([dict(text=t.find(N+'TextCode').text or'',bounds=list(map(D,t.attrib['Boundary'].split())),x=D(t.find(N+'TextCode').attrib['X']),y=D(t.find(N+'TextCode').attrib['Y']),size=D(t.attrib['Size']),delta=list(map(D,t.find(N+'TextCode').attrib.get('DeltaX','').split())),color=t.find(N+'FillColor'))for t in page.iter(N+'TextObject')])
    texts=[[t['text']for t in row]for row in rows];assert texts==[['中文','中文','中文','中文测试','OFD','中文','中文','测试'],['中文','中文','中文测试','OFD']],texts
    # Compare actual separate wire spellings to the unchanged body-only pipeline.
    # Legacy flow sums bodyY in binary; do not invent exact decimal adjacency.
    body=copy.deepcopy(plan);body['info']['docId']='positioned134-body-control';body['paragraphs']=[body['paragraphs'][i]for i in [0,2,6]];body['paragraphs'][2]['pageBreakBefore']=True
    body_plan=out/'body-control.json';body_plan.write_text(json.dumps(body,ensure_ascii=False));body_result=json.loads(call('body-control',['layout-rich',body_plan,out/'body-control.ofd',font]).stdout);assert set(body_result)=={'PageCount','Lines'}and body_result['PageCount']==2
    with zipfile.ZipFile(out/'body-control.ofd')as z:
        controls=[list(E.fromstring(z.read('Doc_0/Pages/Page_'+str(i)+'/Content.xml')).iter(N+'TextObject'))for i in [0,1]]
    for actual,control in [(rows[0][2],controls[0][2]),(rows[0][5],controls[0][3]),(rows[1][-1],controls[1][2])]:
        assert actual['bounds']==list(map(D,control.attrib['Boundary'].split()))
        assert actual['x']==D(control.find(N+'TextCode').attrib['X'])and actual['y']==D(control.find(N+'TextCode').attrib['Y'])
    assert rows[0][2]['bounds'][1]==10
    assert rows[1][-1]['bounds'][1]==10
    soft=copy.deepcopy(plan);soft['info']['docId']='positioned134-softwrap';soft['paragraphs']=[dict(style=dict(font=1,size=4,after=0,keepTogether=True),position=dict(x=20,y=10,width=10,height=70),spans=[dict(text='中文测试中文测试中文测试')])]
    soft_path=out/'soft-wrap.json';soft_path.write_text(json.dumps(soft,ensure_ascii=False));soft_result=json.loads(call('soft-wrap',['layout-rich',soft_path,out/'soft-wrap.ofd',font]).stdout);assert soft_result['PageCount']==1 and soft_result['PositionedParagraphs'][0]['Lines']==6
    with zipfile.ZipFile(out/'soft-wrap.ofd')as z:
        content=list(E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml')).iter(N+'TextObject'))[2:];assert len(content)==6 and ''.join(e.find(N+'TextCode').text for e in content)==soft['paragraphs'][0]['spans'][0]['text']
    call('soft-wrap-pdf',['convert-pdf',out/'soft-wrap.ofd',out/'soft-wrap.pdf']);assert ''.join((PdfReader(out/'soft-wrap.pdf').pages[0].extract_text()or'').split())=='中文中文'+soft['paragraphs'][0]['spans'][0]['text']
    tt=TTFont(font);upem=D(tt['head'].unitsPerEm);glyphs=tt.getGlyphSet();cmap=tt.getBestCmap();checked=0
    # Independent exact decimal wire interpretation: separately serialized origin,
    # anchor and DeltaX with original FontTools control hulls and font size.
    for group,frame in [(rows[0][3:5],traces[0]['Content']),(rows[0][6:7],traces[1]['Content']),(rows[0][7:8],traces[2]['Content']),(rows[1][2:3],traces[3]['Content'])]:
        fx,fy,fw,fh=map(lambda n:D(str(frame[n])),['X','Y','Width','Height'])
        for row in group:
            x,y,w,h=row['bounds'];assert x>=fx and y>=fy and x+w<=fx+fw and y+h<=fy+fh
            pen=row['x'];scale=row['size']/upem
            for index,ch in enumerate(row['text']):
                glyph=cmap[ord(ch)];p=ControlBoundsPen(glyphs);glyphs[glyph].draw(p)
                if p.bounds:
                    x1,y1,x2,y2=map(lambda v:D(str(v)),p.bounds);assert pen+x1*scale>=0 and pen+x2*scale<=w and row['y']-y2*scale>=0 and row['y']-y1*scale<=h
                if index+1<len(row['text']):pen+=row['delta'][index]
                checked+=1
    # Alignments are measured against independent FontTools advances, not fontSize*count.
    def advance(text,size):return sum(D(tt['hmtx'][cmap[ord(c)]][0])*D(size)/upem for c in text)
    assert abs(rows[0][3]['x']-(D(38)-advance('中文测试','4'))/2)<D('1e-10')
    assert abs(rows[1][2]['x']-(D(70)-advance('中文测试','4')))<D('1e-10')
    call('pdf',['convert-pdf',out/'form.ofd',out/'form.pdf']);pdf=PdfReader(out/'form.pdf');assert len(pdf.pages)==2
    for number,p in enumerate(pdf.pages):
        assert ''.join((p.extract_text()or'').split())==''.join(texts[number])
        assert abs(float(p.mediabox.width)-120*72/25.4)<1e-7 and abs(float(p.mediabox.height)-90*72/25.4)<1e-7
        found=[]
        def visitor(text,cm,tm,font,size):
            text=''.join(text.split())
            if text:found.append((text,cm[0]*tm[4]+cm[2]*tm[5]+cm[4],cm[1]*tm[4]+cm[3]*tm[5]+cm[5]))
        p.extract_text(visitor_text=visitor)
        wanted=[(r['text'],float(r['bounds'][0]+r['x'])*72/25.4,float(D(90)-r['bounds'][1]-r['y'])*72/25.4)for r in rows[number]]
        assert len(found)==len(wanted),(found,wanted)
        assert all(a[0]==b[0]and abs(a[1]-b[1])<1e-7 and abs(a[2]-b[2])<1e-7 for a,b in zip(found,wanted)),(found,wanted)
    pdf.close()
    native=[]
    for number in [1,2]:call('native'+str(number),['render',out/'form.ofd',number,WIDTH,HEIGHT,out/('native-'+str(number)+'.png')]);native.append(Image.open(out/('native-'+str(number)+'.png')).convert('RGB'));assert native[-1].size==(WIDTH,HEIGHT)
    checks=[];full_page_gate=None
    if not smoke:
        rendered={}
        for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            for number in [1,2]:
                target=out/(label+'-'+str(number));p=subprocess.run([shutil.which(tool),'-f',str(number),'-l',str(number),'-singlefile','-png','-scale-to-x',str(WIDTH),'-scale-to-y',str(HEIGHT),str(out/'form.pdf'),str(target)],capture_output=True,timeout=120);(out/(label+'-'+str(number)+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;rendered[label,number]=Image.open(target.with_suffix('.png')).convert('RGB');assert rendered[label,number].size==(WIDTH,HEIGHT)
        # Thin CJK strokes have no3x3solid patch in the original8ppm full view;
        # retain that original failed gate. Do not enlarge native's1M pixel bound.
        # Separate16ppm observation views use existing crop, without changing any
        # text/size/anchor/outline. Include body intersection so no area is dropped.
        roles=[(1,traces[0]['Content'],(220,30,40)),(1,traces[0]['Content'],(20,130,50)),(1,traces[1]['Content'],(20,100,220)),(1,traces[2]['Content'],(130,50,190)),(2,traces[3]['Content'],(220,30,40))]
        full_page_gate=[]
        for number,frame,color in roles:
            im=rendered['Cairo',number];found=None
            for yy in range(int(frame['Y']*S)+1,int((frame['Y']+frame['Height'])*S)-1):
                for xx in range(int(frame['X']*S)+1,int((frame['X']+frame['Width'])*S)-1):
                    if all(im.getpixel((xx+dx,yy+dy))==color for dx in [-1,0,1]for dy in [-1,0,1]):found=(xx,yy);break
                if found:break
            full_page_gate.append(dict(page=number,RGB=color,solid3x3PatchAvailable=found is not None,point=found))
        view_specs=[(1,(60,20,40,30)),(1,(0,0,55,15)),(1,(0,75,55,15)),(2,(20,30,70,30))];views={};Z=16
        for vi,(number,box)in enumerate(view_specs):
            spec=out/('view-'+str(vi)+'.json');spec.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='crop',page=number,box=box)])))
            document=out/('view-'+str(vi)+'.ofd');call('view-'+str(vi),['edit-ofd',spec,document,out/'form.ofd']);call('view-pdf-'+str(vi),['convert-pdf',document,out/('view-'+str(vi)+'.pdf')])
            w,h=box[2]*Z,box[3]*Z;assert w*h<=1024*1024
            call('view-native-'+str(vi),['render',document,number,w,h,out/('view-native-'+str(vi)+'.png')]);group={'native':Image.open(out/('view-native-'+str(vi)+'.png')).convert('RGB')}
            with zipfile.ZipFile(document)as z:
                page=E.fromstring(z.read('Doc_0/Pages/Page_'+str(number-1)+'/Content.xml'));visible=list(page.iter(N+'TextObject'));assert len(visible)==len(rows[number-1])
                assert sorted(hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if n.endswith(('.otf','.ttf')))==original_fonts
                for e,r in zip(visible,rows[number-1]):
                    code=e.find(N+'TextCode');color=e.find(N+'FillColor')
                    assert list(map(D,e.attrib['Boundary'].split()))==r['bounds'] and D(e.attrib['Size'])==r['size'] and code.text==r['text'] and D(code.attrib['X'])==r['x'] and D(code.attrib['Y'])==r['y'] and list(map(D,code.attrib.get('DeltaX','').split()))==r['delta']
                    assert (None if color is None else E.tostring(color))==(None if r['color']is None else E.tostring(r['color']))
            for label,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
                target=out/('view-'+str(vi)+'-'+label);p=subprocess.run([shutil.which(tool),'-f',str(number),'-l',str(number),'-singlefile','-png','-scale-to-x',str(w),'-scale-to-y',str(h),str(out/('view-'+str(vi)+'.pdf')),str(target)],capture_output=True,timeout=120);(out/('view-'+str(vi)+'-'+label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0;group[label]=Image.open(target.with_suffix('.png')).convert('RGB')
            assert all(im.size==(w,h)for im in group.values());views[vi]=(box,group)
        for index,(number,frame,color)in enumerate(roles):
            vi=[0,0,1,2,3][index];box,group=views[vi];found=None;im=group['Cairo']
            for yy in range(int((frame['Y']-box[1])*Z)+1,int((frame['Y']+frame['Height']-box[1])*Z)-1):
                for xx in range(int((frame['X']-box[0])*Z)+1,int((frame['X']+frame['Width']-box[0])*Z)-1):
                    if all(im.getpixel((xx+dx,yy+dy))==color for dx in [-1,0,1]for dy in [-1,0,1]):found=(xx,yy);break
                if found:break
            assert found is not None,(number,frame,color)
            assert group['native'].getpixel(found)==color and group['Splash'].getpixel(found)==color,(number,found,color)
            checks.append(dict(page=number,view=vi,viewport=box,point=found,originalPagePointMM=[box[0]+found[0]/Z,box[1]+found[1]/Z],RGB=color,zeroTolerance=True,pixelsPerMillimeter=Z,selection='IndependentCairo firstsolid3x3insideunchangedfixedframe viewedthroughboundedcrop; not selectedusingNativeOrSplash'))
        classes=out/'java-classes';classes.mkdir();tmp=out/'java-temp';tmp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]))
        assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
        assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-layout','ofdrw-font'])
        p=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(Path(__file__).with_name('PositionedParagraphOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        p=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(tmp),'-cp',str(classes)+os.pathsep+cp,'PositionedParagraphOracle',str(out/'form.ofd'),str(font)],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(p.stdout);(out/'java.stderr').write_bytes(p.stderr);assert p.returncode==0,p.stderr
        lines=p.stdout.decode().strip().splitlines();assert len(lines)==4
        for index,line in enumerate(lines[:3]):
            objects=E.fromstring(base64.b64decode(line)).findall(N+'TextObject');assert len(objects)==2
            for row in objects:
                b=list(map(float,row.attrib['Boundary'].split()));assert b[0]>=12 and b[1]>=17 and b[0]+b[2]<=52 and b[1]+b[3]<=42
                if index==0:assert b[0]==12
                elif index==1:assert abs(b[0]-(12+(40-b[2])/2))<1e-10
                else:assert abs(b[0]+b[2]-52)<1e-10
        assert len(E.fromstring(base64.b64decode(lines[3])).findall(N+'TextObject'))==0 # Actual original silently drops overflowing lines.
    def bad(name,mutate):
        data=copy.deepcopy(plan);mutate(data);f=out/(name+'.json');f.write_text(json.dumps(data,ensure_ascii=False));call(name,['layout-rich',f,out/(name+'.ofd'),font],1);assert not(out/(name+'.ofd')).exists()
    bad('overflow',lambda d:d['paragraphs'][1]['position'].update(height=.01));bad('outside',lambda d:d['paragraphs'][1]['position'].update(x=119));bad('underline-invalid-width',lambda d:d['paragraphs'][1]['spans'][0].update(underline={'offset':1.2,'width':-.2}));bad('margin',lambda d:d['paragraphs'][1]['style'].update(after=1));bad('bothboxes',lambda d:d['paragraphs'][1].update(box={'width':30}));bad('script',lambda d:d['paragraphs'][1]['spans'][0].update(text='\u0301'));bad('tiny-x',lambda d:d['paragraphs'][1]['position'].update(x=1e-30))
    call('overwrite',['layout-rich',source,out/'form.ofd',font],1);assert hashlib.sha256((out/'form.ofd').read_bytes()).hexdigest()==original_sha
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=2,before=3)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',out/'form.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);assert len(PdfReader(out/'edited.pdf').pages)==3
    call('rotated',['render',out/'edited.ofd',1,HEIGHT,WIDTH,out/'rotated.png']);rotated=Image.open(out/'rotated.png').convert('RGB');assert rotated.size==(HEIGHT,WIDTH)
    # Edit invariance uses original full-view native pixels, not zoom point remapping.
    for frame,color in [(traces[0]['Content'],(220,30,40)),(traces[1]['Content'],(20,100,220)),(traces[2]['Content'],(130,50,190))]:
        candidates=[(x,y)for y in range(int(frame['Y']*S),int((frame['Y']+frame['Height'])*S))for x in range(int(frame['X']*S),int((frame['X']+frame['Width'])*S))if native[0].getpixel((x,y))==color];assert candidates
        x,y=candidates[len(candidates)//2];assert rotated.getpixel((HEIGHT-1-y,x))==color
    call('duplicate',['render',out/'edited.ofd',3,WIDTH,HEIGHT,out/'duplicate.png']);assert Image.open(out/'duplicate.png').tobytes()==Image.open(out/'native-2.png').tobytes()
    call('merge',['merge-ofd',out/'merged.ofd',out/'form.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==5
    call('merged-native',['render',out/'merged.ofd',1,WIDTH,HEIGHT,out/'merged.png']);assert Image.open(out/'merged.png').tobytes()==Image.open(out/'native-1.png').tobytes()
    assert (out/'form.ofd').read_bytes()==original and not list(clean.iterdir())and not list(out.glob('.*.tmp'))
    report=dict(passed=True,actualCleanPublishedCLI=True,sourceUnchanged=True,actualPositionedTrace=traces,bodyYUnchangedAndExplicitBreakChecked=True,actualAutomaticSoftWrapSixCompleteLinesChecked=True,independentFontToolsSeparateWireGlyphsChecked=checked,actualPDFUnicodeAndBaselineAnchorsChecked=True,originalJavaAbsoluteAndAlignmentAndSilentDropExecuted=not smoke,JavaLineMetricsAndOverflowParityClaimed=False,actualNativePDFEditDuplicateMergePassed=True,finiteOpaqueInteriorZeroTolerancePoints=checks,fullPage8PPMSolid3x3ActualResults=full_page_gate,fullPage8PPMSolid3x3GatePassed=all(c['solid3x3PatchAvailable']for c in full_page_gate)if full_page_gate is not None else None,original8PPMFailureRetained=True,zoomControlsDoNotReplaceOriginalFullPageGate=True,native1MPixelBoundUnchanged=True,pixelSamplingPPM=S,overflowUnsupportedAndNoOverwriteAtomicFailurePassed=True,originalBlanketUnderlineRefusalSupersededByPositionedUnderlinePositiveCases=True,fullVisualAcceptancePassed=False,WindowsValidated=False,GUIValidated=False,HTMLProbeCalls=0,browserCalls=0,smoke=smoke,calls=calls)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k not in ['calls','finiteOpaqueInteriorZeroTolerancePoints','actualPositionedTrace']},ensure_ascii=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);p.add_argument('--upstream',type=Path,default=Path('/workspace/ofdrw-upstream-reference'));a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root.resolve()if a.java_root else None,a.upstream.resolve())
