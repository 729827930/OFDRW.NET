#!/usr/bin/env python3
"""Independent reviewer Fraction proof, not a product raster or normative OFD rule.
Formal polynomial-sign order only: no numeric epsilon or changed sample points.
"""
from fractions import Fraction as F
from itertools import product

def sign(x):return(x>0)-(x<0)
def lex(*xs):return next((sign(x)for x in xs if x),0)
def cross(a,b):return a[0]*b[1]-a[1]*b[0]
def sub(a,b):return(a[0]-b[0],a[1]-b[1])
def transform(m,p):
    a,b,c,d,e,f=m;return(a*p[0]+c*p[1]+e,b*p[0]+d*p[1]+f)
def inverse(m,p):
    a,b,c,d,e,f=m;x,y=p[0]-e,p[1]-f;det=a*d-b*c
    return((d*x-c*y)/det,(-b*x+a*y)/det)
def source_oracle(polygons,p):
    winding=0
    for poly in polygons:
        for a,b in zip(poly,poly[1:]+poly[:1]):
            ya=lex(p[1]-a[1],0,1);yb=lex(p[1]-b[1],0,1);v=sub(b,a)
            z=lex(cross(v,sub(p,a)),-v[1],v[0])
            if ya>0 and yb<0 and z>0:winding+=1
            elif ya<0 and yb>0 and z<0:winding-=1
    return winding!=0
def device_rule(polygons,m,p):
    a,b,c,d,e,f=m;primary=(a,b);secondary=(c,d);row_direction=lex(b,d);assert row_direction!=0;winding=0
    for poly in polygons:
        poly=[transform(m,q)for q in poly]
        for lo,hi in zip(poly,poly[1:]+poly[:1]):
            if lo[1]==hi[1]:continue
            direction=1 if hi[1]>lo[1]else-1
            if direction<0:lo,hi=hi,lo
            if not((p[1]>lo[1]or p[1]==lo[1]and row_direction>0)and(p[1]<hi[1]or p[1]==hi[1]and row_direction<0)):continue
            edge=sub(hi,lo);hit=lo[0]+(p[1]-lo[1])*edge[0]/edge[1]
            after=lex(cross(edge,primary),cross(edge,secondary))>0
            if hit<p[0]or hit==p[0]and not after:winding+=direction
    return winding!=0
def verify():
    rect=[(F(0),F(0)),(F(2),F(0)),(F(2),F(2)),(F(0),F(2))]
    tri=[(F(0),F(0)),(F(2),F(0)),(F(1),F(2))]
    right=[(F(2),F(0)),(F(4),F(0)),(F(4),F(2)),(F(2),F(2))]
    up=[(F(0),F(2)),(F(2),F(2)),(F(2),F(4)),(F(0),F(4))];shift=[(x+1,y+1)for x,y in rect]
    scenes=[[rect],[tri],[rect,right],[rect,up],[rect,shift]]
    matrices=[(1,0,0,1,0,0),(0,1,-1,0,0,0),(-1,0,0,-1,0,0),(0,-1,1,0,0,0),(-1,0,0,1,0,0),(1,0,0,-1,0,0),(2,1,1,1,F(1,3),F(-2,3)),(1,F(1,2),F(-1,3),2,-1,2)];checked=0
    for matrix in matrices:
        matrix=tuple(map(F,matrix));assert matrix[0]*matrix[3]-matrix[1]*matrix[2]!=0
        for scene in scenes:
            points={(F(x,2),F(y,2))for x,y in product(range(-8,13),repeat=2)}
            for poly in scene:
                for a,b in zip(poly,poly[1:]+poly[:1]):points.add(transform(matrix,a));points.add(transform(matrix,((a[0]+b[0])/2,(a[1]+b[1])/2)))
            for p in points:
                assert device_rule(scene,matrix,p)==source_oracle(scene,inverse(matrix,p)),(matrix,scene,p);checked+=1
    assert checked==17731
    return dict(passed=True,pointClassifications=checked,matrices=8,scenes=5,productRenderingClaimed=False)
if __name__=='__main__':
    import json
    print(json.dumps(verify()))
