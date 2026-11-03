#!/usr/bin/env python3
"""Source-owned exact boundary checks; all original frozen gates stay separate.
No browser/network, adjusted lattice, epsilon or substituted reference image.
"""
import argparse,json,os,subprocess,hashlib,zipfile
from pathlib import Path
from fractions import Fraction as F
import xml.etree.ElementTree as E
from PIL import Image
from visual_precision_probe import diff,inside,pen_polygons,fraction75

def run(pub,out,smoke):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir()
    root=Path(__file__).resolve().parents[2];fixtures=root/'tests/Ofdrw.Tests/Fixtures/StrokePrecision'
    for name in ['original-reference-manifest.json','boundary-reference-manifest.json']:
        for row in json.loads((fixtures/name).read_text())['files']:
            raw=(fixtures/row['path']).read_bytes();assert len(raw)==row['bytes']and hashlib.sha256(raw).hexdigest()==row['sha256']
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');calls=[]
    def call(label,args,expected=0,source=True):
        if source and args[0]=='render':args=[*args,'--stroke-boundaries','source']
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr)
        calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
    def im(path):return Image.open(path).convert('RGB')
    call('original',['render',fixtures/'pen-original.ofd',1,900,720,out/'original.png'])
    current={0:im(out/'original.png')};previous0=im(fixtures/'pen-native-137.png');previous90=im(fixtures/'pen-rotated-137.png')
    old0=im(fixtures/'pen-native-before.png');old90=im(fixtures/'pen-rotated-before.png')
    assert current[0].tobytes()==previous0.tobytes();rotations={}
    transforms={90:Image.Transpose.ROTATE_270,180:Image.Transpose.ROTATE_180,270:Image.Transpose.ROTATE_90}
    for degree,transpose in transforms.items():
        plan=out/(str(degree)+'.json');plan.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=degree),dict(action='duplicate',page=1,before=3)])))
        target=out/(str(degree)+'.ofd');call('edit'+str(degree),['edit-ofd',plan,target,fixtures/'pen-original.ofd'])
        w,h=(900,720)if degree==180 else(720,900)
        for page in[1,3]:call(f'render{degree}-{page}',['render',target,page,w,h,out/f'{degree}-{page}.png'])
        current[degree]=im(out/f'{degree}-1.png');assert current[degree].tobytes()==im(out/f'{degree}-3.png').tobytes()
        a,_=diff(current[0].transpose(transpose),current[degree]);b,_=diff(old0.transpose(transpose),current[degree]);assert a['pixels']==0
        rotations[str(degree)]=dict(currentSelf=a,againstOriginalFrozenR0=b,originalFrozenGatePassed=b['pixels']==0)
    call('default0',['render',fixtures/'pen-original.ofd',1,900,720,out/'default0.png'],source=False)
    call('default90',['render',out/'90.ofd',1,720,900,out/'default90.png'],source=False)
    call('explicit-device90',['render',out/'90.ofd',1,720,900,out/'explicit-device90.png','--stroke-boundaries','device'],source=False)
    assert im(out/'default0.png').tobytes()==previous0.tobytes()and im(out/'default90.png').tobytes()==previous90.tobytes()and im(out/'explicit-device90.png').tobytes()==previous90.tobytes()
    default_frozen,_=diff(old0.transpose(Image.Transpose.ROTATE_270),previous90);default_self,_=diff(previous0.transpose(Image.Transpose.ROTATE_270),previous90)
    # Preserve and re-evaluate the old device-axis oracle against its frozen137
    # output. Its 36 disagreements with the new convention are recorded, not
    # renamed as a pass or silently removed from the original evidence.
    old_policy=fraction75(old0,old90,previous0,previous90);old_policy_mismatches=0
    polygons,caps,centres=pen_polygons();colors=dict(red=(220,30,40),green=(20,160,70),blue=(30,70,220),purple=(130,50,190));source_rows=[]
    for row in old_policy['records']:
        px,py=row['sourcePixel'];name=row['color'];count=0
        for sy in range(8):
            for sx in range(8):
                point=(F(2*(8*px+sx)+1,96)-10,F(2*(8*py+sy)+1,96)-15)
                if name=='green':assert sum((v-c)**2 for v,c in zip(point,centres[name]))>9
                count+=any(inside(poly,point)for poly in polygons[name])
        expected=tuple((255*(64-count)+c*count+32)//64 for c in colors[name])
        for degree in[0,90,180,270]:
            position={0:(px,py),90:(719-py,px),180:(899-px,719-py),270:(py,899-px)}[degree]
            assert current[degree].getpixel(position)==expected
        x,y=row['rotatedPixel'];old_policy_mismatches+=current[90].getpixel((x,y))!=tuple(row['expectedR90'])
        source_rows.append(dict(sourcePixel=[px,py],coverage64=count,expectedRGB=expected))
    assert len(source_rows)==75 and old_policy_mismatches==36
    (out/'source75.json').write_text(json.dumps(dict(passed=True,sourceHalfOpenPoints=75,directions=4,rows=source_rows),indent=2)+'\n')
    (out/'previous-device-policy.json').write_text(json.dumps(dict(previous137FractionProof=old_policy,currentMismatchPixels=old_policy_mismatches,currentEquivalencePassed=False,scope='Retained old device-space boundary policy, deliberately different at exact ties after138; not a substituted original frozen gate.'),indent=2)+'\n')
    for label,name,w,h in [('minimal0','minimal-original.ofd',900,720),('minimal90','minimal-rotated-original.ofd',720,900)]:call(label,['render',fixtures/name,1,w,h,out/(label+'.png')])
    m0=im(out/'minimal0.png');m90=im(out/'minimal90.png');assert m0.transpose(Image.Transpose.ROTATE_270).tobytes()==m90.tobytes()
    for row in json.loads((fixtures/'fraction-caps.json').read_text())['rows']:
        x,y=row['x'],row['y'];assert m0.getpixel((x,y))==tuple(row['RGB'])and m90.getpixel((719-y,x))==tuple(row['RGB'])
    minimum,_=diff(im(fixtures/'minimal-native-before.png').transpose(Image.Transpose.ROTATE_270),m90)
    # Two exactly equivalent continuous rectangles, with rotation either retained
    # in CTM or baked into source coordinates, expose representation dependence.
    # Both are real OFD files, built from the same bounded self-generated input.
    ns={'o':'http://www.ofdspec.org/2016'};q=lambda n:'{'+ns['o']+'}'+n
    with zipfile.ZipFile(fixtures/'minimal-original.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
    document_name=next(n for n in parts if n.endswith('/Document.xml'));page_name=next(n for n in parts if n.endswith('/Content.xml'))
    for label,path,ctm in [('source-ctm','M 1.0625 3.0625 L 5.0625 3.0625','0 1 -1 0 8 0'),('baked','M 4.9375 1.0625 L 4.9375 5.0625','1 0 0 1 0 0')]:
        values=dict(parts);doc=E.fromstring(values[document_name]);doc.find('o:CommonData/o:PageArea/o:PhysicalBox',ns).text='0 0 8 8';values[document_name]=E.tostring(doc,encoding='utf-8',xml_declaration=True)
        page=E.fromstring(values[page_name]);area=page.find('o:Area/o:PhysicalBox',ns)
        if area is not None:area.text='0 0 8 8'
        path_obj=next(page.iter(q('PathObject')));path_obj.set('Boundary','0 0 8 8');path_obj.set('CTM',ctm);path_obj.set('LineWidth','1');path_obj.set('Alpha','128');path_obj.set('Cap','Butt');path_obj.set('Join','Bevel');path_obj.find('o:AbbreviatedData',ns).text=path;values[page_name]=E.tostring(page,encoding='utf-8',xml_declaration=True)
        ofd=out/(label+'.ofd')
        with zipfile.ZipFile(ofd,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
        call(label,['render',ofd,1,8,8,out/(label+'.png')])
        call('default-'+label,['render',ofd,1,8,8,out/('default-'+label+'.png')],source=False)
    representation,_=diff(im(out/'source-ctm.png'),im(out/'baked.png'));assert representation['pixels']>0
    default_representation,_=diff(im(out/'default-source-ctm.png'),im(out/'default-baked.png'));assert default_representation['pixels']==0
    call('pdf',['convert-pdf',out/'90.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',fixtures/'pen-original.ofd',out/'90.ofd']);call('merged-native',['render',out/'merged.ofd',1,900,720,out/'merged.png']);assert im(out/'merged.png').tobytes()==current[0].tobytes()
    if not smoke:
        from pypdf import PdfReader
        assert len(PdfReader(out/'edited.pdf').pages)==3
        from stroke_boundary_rule_oracle import verify
        (out/'independent-rule-oracle.json').write_text(json.dumps(verify(),indent=2)+'\n')
    call('oversize',['render',fixtures/'pen-original.ofd',1,2048,2048,out/'oversize.png'],1);assert not(out/'oversize.png').exists()
    call('bad-mode',['render',fixtures/'pen-original.ofd',1,8,8,out/'bad-mode.png','--stroke-boundaries','unexpected'],1,source=False);assert not(out/'bad-mode.png').exists()
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,scope='Explicit opt-in managed source-owned boundary convention; original default unchanged. Not normative OFD/Java pixel equivalence.',sourceModeExplicit=True,defaultDeviceModeActuallyReplayed=True,defaultFrozen=default_frozen,defaultSelf=default_self,defaultOriginalFrozenGatePassed=False,defaultRepresentationControl=default_representation,identityPixelsUnchangedFrom137=True,originalFrozenReferencesUnchanged=True,sourceRotations=rotations,sourceMinimalSelfPixels=0,sourceMinimalAgainstOriginalFrozen=minimum,sourceMinimalOriginalFrozenGatePassed=minimum['pixels']==0,independentSourceFractionPixels=75,independentDirections=4,independentMinimalCapPixels=882,sourceVsPreviousDevicePolicyMismatchPixels=36,sourceVsPreviousDevicePolicyEquivalencePassed=False,sourceRepresentationBakedVsCTMDifference=representation,sourceRepresentationEquivalencePassed=False,original8ppmFullGatePassed=False,original8ppmEvidenceInheritedFrom137=True,originalRoundAndJavaFailuresRecordedByCanvasPenProbe=True,fullVisualAcceptancePassed=False,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke)
