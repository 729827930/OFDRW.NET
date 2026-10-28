# Original reviewer mathematical design check, repository MIT license.
from pathlib import Path
import random,json,math
work=Path(__file__).resolve().parent;rng=random.Random(130013);I=(1,0,0,1,0,0)
def t(x,y):return(1,0,0,1,x,y)
def then(m,n):
 a,b,c,d,e,f=m;aa,bb,cc,dd,ee,ff=n;return(aa*a+cc*b,bb*a+dd*b,aa*c+cc*d,bb*c+dd*d,aa*e+cc*f+ee,bb*e+dd*f+ff)
def point(m,p):a,b,c,d,e,f=m;x,y=p;return(a*x+c*y+e,b*x+d*y+f)
def world_rotation(box,degrees):
 x,y,w,h=box
 return{90:(0,1,-1,0,x+y+h,y-x),180:(-1,0,0,-1,2*x+w,2*y+h),270:(0,-1,1,0,x-y,x+y+w)}[degrees]
def transformed_box(b,m):
 x,y,w,h=b;ps=[point(m,p)for p in[(x,y),(x+w,y),(x+w,y+h),(x,y+h)]];lo=[min(p[i]for p in ps)for i in range(2)];hi=[max(p[i]for p in ps)for i in range(2)];return(*lo,hi[0]-lo[0],hi[1]-lo[1])
maximum=0;singular=0
for i in range(10000):
 physical=(rng.uniform(-100,100),rng.uniform(-100,100),rng.uniform(.1,100),rng.uniform(.1,100));x,y=physical[:2];box=(x+rng.random()*10,y+rng.random()*10,rng.uniform(.1,30),rng.uniform(.1,30));degree=rng.choice([90,180,270]);W=world_rotation(physical,degree);W=then(W,t(rng.uniform(-5,5),rng.uniform(-5,5)));new=transformed_box(box,W);C=tuple(rng.uniform(-2,2)for _ in range(6));A=tuple(rng.uniform(-2,2)for _ in range(6));P=tuple(rng.uniform(-2,2)for _ in range(6));p=(rng.uniform(-2,2),rng.uniform(-2,2))
 if i%10==0:C=(0,0,0,0,C[4],C[5]);singular+=1
 Cnew=then(then(then(C,t(box[0],box[1])),W),t(-new[0],-new[1]));old_object=point(W,point(t(box[0],box[1]),point(C,p)));new_object=point(t(new[0],new[1]),point(Cnew,p))
 for flag in [False,True]:
  base=C if flag else I;Anew=then(then(then(then(A,base),t(box[0],box[1])),W),t(-new[0],-new[1]));old_clip=point(W,point(t(box[0],box[1]),point(base,point(A,point(P,p)))));new_clip=point(t(new[0],new[1]),point(Anew,point(P,p)));maximum=max(maximum,*(abs(a-b)for a,b in zip(old_clip,new_clip)))
 maximum=max(maximum,*(abs(a-b)for a,b in zip(old_object,new_object)))
assert maximum<1e-9
report={'passed':True,'cases':10000,'clipFlagCases':20000,'singularObjectMatrices':singular,'maximumFloatingError':maximum,'scope':'Independent mathematical property checks only; no product implementation/visual gate claim. Rebase quarter-rotation to retain physical x/y, swap dimensions. Object and clips preserve world geometry under transformation without inversion.','newObjectCTM':'C.Then(Tb).Then(W).Then(TminusNewBoundaryOrigin)','canonicalFalseClipAreaCTM':'A.Then(originalTransFlag ? C : Identity).Then(Tb).Then(W).Then(TminusNewBoundaryOrigin)','retainChildCTMAndPenUnits':True};(work/'affine-plan.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
