#!/usr/bin/env python3
"""Original immutable134/136 visual gates plus limited independent Fraction proofs.
No changed thresholds/reference outputs, coordinate snapping, browser or network.
"""
import argparse,copy,hashlib,json,math,os,subprocess,zipfile,shutil,collections
from pathlib import Path
from fractions import Fraction as F
from PIL import Image

def data(im):
    return getattr(im,'get_flattened_data',im.getdata)()

def diff(a,b):
    assert a.size==b.size
    pixels=channels=maximum=0;positions=set()
    for i,(x,y)in enumerate(zip(data(a),data(b))):
        d=[abs(c-e)for c,e in zip(x,y)]
        if any(d):pixels+=1;positions.add(i);channels+=sum(v!=0 for v in d);maximum=max(maximum,max(d))
    return dict(pixels=pixels,channels=channels,max=maximum),positions

def squares(im,color,box):
    x0,y0,x1,y1=box;previous=[0]*(x1-x0+1);count=largest=0
    for y in range(y0,y1):
        row=[0]*len(previous)
        for x in range(x0,x1):
            j=x-x0+1
            if im.getpixel((x,y))==color:count+=1;row[j]=1+min(row[j-1],previous[j],previous[j-1]);largest=max(largest,row[j])
        previous=row
    return dict(exactRGBPixels=count,maxSolidSquareSide=largest)

def inside(poly,p):
    def cross(a,b):return a[0]*b[1]-a[1]*b[0]
    winding=0
    for a,b in zip(poly,poly[1:]+poly[:1]):
        z=cross((b[0]-a[0],b[1]-a[1]),(p[0]-a[0],p[1]-a[1]))
        if a[1]<=p[1]<b[1]and z>0:winding+=1
        elif b[1]<=p[1]<a[1]and z<0:winding-=1
    return winding!=0

def pen_polygons():
    def add(a,b):return(a[0]+b[0],a[1]+b[1])
    def sub(a,b):return(a[0]-b[0],a[1]-b[1])
    def mul(a,n):return(a[0]*n,a[1]*n)
    def cross(a,b):return a[0]*b[1]-a[1]*b[0]
    result={};caps={};centres={}
    for name,start in [('red',(55.,15.)),('green',(55.,35.)),('blue',(55.,55.)),('purple',(85.,15.))]:
        points=[start,(start[0]+10,start[1]-10),(start[0]+20,start[1])];shapes=[];units=[];normals=[]
        for a,b in zip(points,points[1:]):
            dx,dy=sub(b,a);length=math.sqrt(dx*dx+dy*dy);u=(dx/length,dy/length);n=(-u[1]*2,u[0]*2);units.append(u);normals.append(n);shapes.append([add(a,n),add(b,n),sub(b,n),sub(a,n)])
        caps[name]=[tuple(map(F,shapes[-1][i]))for i in [1,2]];centres[name]=tuple(map(F,points[1]))
        if name!='green':
            u,v=units;p=points[1];turn=cross(u,v);side=-1 if turn>0 else 1;a=add(p,mul(normals[0],side));b=add(p,mul(normals[1],side))
            if name=='red':distance=cross(sub(b,a),v)/turn;shapes.append([p,a,add(a,mul(u,distance)),b])
            else:shapes.append([p,a,b])
        result[name]=[[tuple(map(F,p))for p in shape]for shape in shapes]
    return result,caps,centres

def fraction75(old0,old1,new0,new1):
    colors=dict(red=(220,30,40),green=(20,160,70),blue=(30,70,220),purple=(130,50,190));polygons,caps,centres=pen_polygons()
    original={name:[[(48*(x+10),48*(y+15))for x,y in p]for p in ps]for name,ps in polygons.items()};rotated={name:[[(48*(105-y),48*(10+x))for x,y in p]for p in ps]for name,ps in polygons.items()}
    rgb=lambda k,color:tuple((255*(64-k)+v*k+32)//64 for v in color)
    oldR=old0.transpose(Image.Transpose.ROTATE_270);checked=collections.Counter();old_errors=collections.Counter();records=[];ties=0
    for i,(old_expected,old_actual)in enumerate(zip(data(oldR),data(old1))):
        if old_expected==old_actual:continue
        candidates=[name for name,color in colors.items()if any(rgb(k,color)==old_expected for k in range(65))and any(rgb(k,color)==old_actual for k in range(65))];assert len(candidates)==1
        name=candidates[0];color=colors[name];dx,dy=i%720,i//720;px,py=dy,719-dx;k0=k1=0;changed=0
        for sy in range(8):
            for sx in range(8):
                p=(F(2*(8*px+sx)+1,2),F(2*(8*py+sy)+1,2));q=(5760-p[1],p[0]);a=any(inside(poly,p)for poly in original[name]);b=any(inside(poly,q)for poly in rotated[name]);k0+=a;k1+=b
                local=(p[0]/48-10,p[1]/48-15)
                if name=='green':assert sum((v-c)**2 for v,c in zip(local,centres[name]))>9 # omitted radius2 circle cannot reach these points
                if a!=b:
                    assert name in['green','blue'];u,v=caps[name];cross=(v[0]-u[0])*(local[1]-u[1])-(v[1]-u[1])*(local[0]-u[0]);assert cross==0 and all(min(a,b)<=x<=max(a,b)for x,a,b in zip(local,u,v));changed+=1;ties+=1
        expected0,expected1=rgb(k0,color),rgb(k1,color);assert new0.getpixel((px,py))==expected0 and new1.getpixel((dx,dy))==expected1
        checked[name]+=1;old_errors['R0']+=old_expected!=expected0;old_errors['R90']+=old_actual!=expected1
        records.append(dict(rotatedPixel=[dx,dy],sourcePixel=[px,py],color=name,coverage64=[k0,k1],expectedR0=expected0,expectedR90=expected1,exactFiniteCapTies=changed))
    assert sum(checked.values())==75 and ties==272
    return dict(passed=True,scope='Only original75 differing pixels; binary64 pen expansion then independent Fraction placement/ray/coverage. Not a general stroke oracle.',checked=dict(checked),oldPixelsNotMatchingFraction=dict(old_errors),exactCapTies=ties,records=records)

def run(pub,out,smoke):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];fixtures=root/'tests/Ofdrw.Tests/Fixtures/StrokePrecision';calls=[]
    for row in json.loads((fixtures/'original-reference-manifest.json').read_text())['files']:
        b=(fixtures/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p
    for label,name,w,h in [('minimal0','minimal-original.ofd',900,720),('minimal90','minimal-rotated-original.ofd',720,900),('pen0','pen-original.ofd',900,720)]:call(label,['render',fixtures/name,1,w,h,out/(label+'.png')])
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',fixtures/'pen-original.ofd'])
    for page in[1,3]:call('pen90-'+str(page),['render',out/'edited.ofd',page,720,900,out/('pen90-'+str(page)+'.png')])
    image=lambda path:Image.open(path).convert('RGB')
    minimal0=image(out/'minimal0.png');minimal90=image(out/'minimal90.png');assert minimal0.transpose(Image.Transpose.ROTATE_270).tobytes()==minimal90.tobytes()
    minimal_before=image(fixtures/'minimal-native-before.png').transpose(Image.Transpose.ROTATE_270);minimal_before90=image(fixtures/'minimal-rotated-before.png')
    minimal_original_stats,minimal_original_positions=diff(minimal_before,minimal_before90);minimal_frozen_stats,minimal_frozen_positions=diff(minimal_before,minimal90)
    assert minimal_original_stats==dict(pixels=17,channels=51,max=29)
    minimal_metrics=dict(newSelfRotationGatePassed=True,originalFrozenGatePassed=minimal_frozen_stats['pixels']==0,originalFrozenBefore=minimal_original_stats,againstFrozenOriginalAfter=minimal_frozen_stats,original17PositionsNowMatchingFrozen=len(minimal_original_positions-minimal_frozen_positions),newFrozenDifferencePositions=len(minimal_frozen_positions-minimal_original_positions))
    (out/'minimal-gates.json').write_text(json.dumps(minimal_metrics,indent=2)+'\n')
    gold=json.loads((fixtures/'fraction-caps.json').read_text());assert len(gold['rows'])==882
    for row in gold['rows']:
        x,y=row['x'],row['y'];assert minimal0.getpixel((x,y))==tuple(row['RGB'])and minimal90.getpixel((719-y,x))==tuple(row['RGB'])
    current0=image(out/'pen0.png');current1=image(out/'pen90-1.png');old0=image(fixtures/'pen-native-before.png');old1=image(fixtures/'pen-rotated-before.png');assert current1.tobytes()==image(out/'pen90-3.png').tobytes()
    fraction=fraction75(old0,old1,current0,current1);(out/'fraction75.json').write_text(json.dumps(fraction,indent=2)+'\n')
    frozen0=old0.transpose(Image.Transpose.ROTATE_270);old_stats,old_positions=diff(frozen0,old1);self_stats,self_positions=diff(current0.transpose(Image.Transpose.ROTATE_270),current1);frozen_stats,frozen_positions=diff(frozen0,current1)
    assert old_stats==dict(pixels=75,channels=225,max=29)and self_positions<=old_positions and frozen_positions<=old_positions
    metrics=dict(originalFrozenGatePassed=frozen_stats['pixels']==0,originalFrozenBefore=old_stats,againstFrozenOriginalAfter=frozen_stats,newSelfRotationGatePassed=self_stats['pixels']==0,newSelfRotationAfter=self_stats,noNewDifferencePositions=True,original75PositionsNowMatchingFrozen=75-len(frozen_positions),original75PositionsNowSelfConsistent=75-len(self_positions))
    (out/'rotation-gates.json').write_text(json.dumps(metrics,indent=2)+'\n')
    roles=[(1,(220,30,40),(60,25,40,25)),(1,(20,130,50),(60,25,40,25)),(1,(20,100,220),(2,1,50,7)),(1,(130,50,190),(3,82,50,6)),(2,(220,30,40),(20,30,70,30))];table=[]
    for page in[1,2]:
        call('text8-'+str(page),['render',fixtures/'text8-original.ofd',page,960,720,out/('text8-'+str(page)+'.png')]);assert image(out/('text8-'+str(page)+'.png')).tobytes()==image(fixtures/('text8-native-'+str(page)+'.png')).tobytes()
    for page,color,frame in roles:
        x,y,w,h=frame;row=dict(page=page,RGB=color,frameMM=frame,backends={})
        for backend in['native','Cairo','Splash']:
            im=image(fixtures/f'text8-{backend}-{page}.png');assert im.size==(960,720);a=squares(im,color,(x*8,y*8,(x+w)*8,(y+h)*8));b=squares(im,color,(0,0,960,720));assert a==b;row['backends'][backend]=dict(**a,frameEqualsFullPage=True)
        table.append(row)
    original8gate=all(row['backends']['Cairo']['maxSolidSquareSide']>=3 for row in table);assert original8gate is False
    (out/'original8ppm-gate.json').write_text(json.dumps(dict(passed=False,sourceSHA256=hashlib.sha256((fixtures/'text8-original.ofd').read_bytes()).hexdigest(),scope='Original full8ppm Cairo3x3 candidate search fails before cross-backend comparison; not proof of Native product mismatch. No zoom controls used.',nativeFullPagesUnchanged=True,rows=table),indent=2)+'\n')
    if not smoke:
        call('text-pdf',['convert-pdf',fixtures/'text8-original.ofd',out/'text8.pdf'])
        for backend,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
            for page in[1,2]:
                target=out/(f'current8-{backend}-{page}');p=subprocess.run([shutil.which(tool),'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','960','-scale-to-y','720',str(out/'text8.pdf'),str(target)],capture_output=True,timeout=120);(out/(f'current8-{backend}-{page}.stderr')).write_bytes(p.stderr);assert p.returncode==0 and image(target.with_suffix('.png')).tobytes()==image(fixtures/f'text8-{backend}-{page}.png').tobytes()
    call('pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',fixtures/'pen-original.ofd',out/'edited.ofd']);call('merged-native',['render',out/'merged.ofd',1,900,720,out/'merged.png']);assert image(out/'merged.png').tobytes()==current0.tobytes()
    call('oversize',['render',fixtures/'pen-original.ofd',1,2048,2048,out/'oversize.png'],1);assert not(out/'oversize.png').exists()
    report=dict(passed=True,actualCleanPublishedCLI=True,scope='Bounded arithmetic correction and independent limited Fraction proof; original visual gates remain false.',smoke=smoke,calls=calls,minimal17SelfRotationGatePassed=True,minimal=minimal_metrics,independentMinimalCapPixels=882,independentOriginal75FractionProof=True,rotation=metrics,original8PPMFullPageGatePassed=original8gate,original8PPMNativeAndCurrentReferencePixelsUnchanged=True,fullVisualAcceptancePassed=False,halfOpenRuleUnchanged=True,sourceReferencesImmutable=True,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke)
