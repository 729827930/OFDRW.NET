#!/usr/bin/env python3
"""Exact rational geometry controls; no imports from or execution of the product.

These equations test a stated adaptation choice, not OFD viewer semantics.
"""
from fractions import Fraction as F
import json
from pathlib import Path


def matrix(*values):
    return tuple(F(v) for v in values)


IDENTITY = matrix(1, 0, 0, 1, 0, 0)


def apply(m, point):
    a, b, c, d, e, f = m
    x, y = map(F, point)
    return a*x+c*y+e, b*x+d*y+f


def then(m, n):
    a,b,c,d,e,f=m
    A,B,C,D,E,G=n
    return (a*A+b*C, a*B+b*D, c*A+d*C, c*B+d*D,
            e*A+f*C+E, e*B+f*D+G)


def translation(x, y):
    return matrix(1, 0, 0, 1, x, y)


def corners(rect):
    x,y,w,h=map(F,rect)
    return [(x,y),(x+w,y),(x+w,y+h),(x,y+h)]


def envelope(points):
    xs=[x for x,_ in points];ys=[y for _,y in points]
    return min(xs),min(ys),max(xs)-min(xs),max(ys)-min(ys)


def contains(rect, point):
    x,y,w,h=rect;p,q=point
    return x<=p<=x+w and y<=q<=y+h


def encode(value):
    if isinstance(value,F):
        return {"exact":str(value),"decimal":float(value)}
    if isinstance(value,dict):
        return {k:encode(v) for k,v in value.items()}
    if isinstance(value,(tuple,list)):
        return [encode(x) for x in value]
    return value


def main():
    checks=[]
    def check(name, actual, expected):
        assert actual==expected,(name,actual,expected)
        checks.append({"name":name,"passed":True,"actual":actual,"expected":expected})

    # Both frame hypotheses can fit the owner/page: containment cannot decide them.
    raw=tuple(map(F,(45,55,10,5)))
    boundary=tuple(map(F,(40,50,100,100)))
    world=envelope([apply(translation(boundary[0],boundary[1]),p) for p in corners(raw)])
    check("selected local-offset interpretation",world,tuple(map(F,(85,105,10,5))))
    alternative=raw
    check("alternate page-frame box also fits owner",all(contains(boundary,p)for p in corners(alternative)),True)
    check("selected local-frame box also fits owner",all(contains(boundary,p)for p in corners(world)),True)
    check("selected-only test point",(contains(world,(86,106)),contains(alternative,(86,106))),(True,False))
    check("alternate-only test point",(contains(world,(46,56)),contains(alternative,(46,56))),(False,True))

    # Floor intersection is not evidence that either frame is generally correct.
    check("zero Boundary + identity candidate coincidence",envelope([apply(translation(0,0),apply(IDENTITY,p))for p in corners(raw)]),raw)

    # Ordinary local graphical geometry: C then Boundary translation is not B then C.
    c=matrix(2,0,0,3,4,5);p=(F(2),F(3));b=translation(40,50)
    check("ordinary C then B",apply(then(c,b),p),(F(48),F(64)))
    check("different B then C",apply(then(b,c),p),(F(88),F(164)))
    check("C/B ordering noncommutative",apply(then(c,b),p)!=apply(then(b,c),p),True)
    check("applying C twice differs",apply(then(then(c,c),b),p),(F(60),F(97)))

    # Exact world translation leaves raw Region coordinates and new graphic C unchanged.
    t=translation(7,-11);old_b=translation(40,50);new_b=translation(47,39)
    rebased_c=then(then(old_b,t),translation(-47,-39))
    check("composition rebase for pure world translation",rebased_c,IDENTITY)
    moved=envelope([apply(new_b,p)for p in corners(raw)])
    check("translated raw Region unchanged",moved,tuple(map(F,(92,94,10,5))))
    check("translate world equals offset with translated Boundary",moved,envelope([apply(t,p)for p in corners(world)]))
    check("negative translation inverse",envelope([apply(translation(-7,11),p)for p in corners(moved)]),world)

    # Scale would leave nonidentity inner C; it is explicitly outside the chosen scope.
    scale=matrix(2,0,0,3,0,0)
    rebased_scale=then(then(old_b,scale),translation(-80,-150))
    check("scale creates nonidentity graphic C",rebased_scale,matrix(2,0,0,3,0,0))

    # Changing target page geometry is separate from moving a source link.
    # Target page PhysicalBox=(10,20,100,80), clockwise quarterturn preserving top-left.
    target_turn=matrix(0,1,-1,0,110,10)
    check("independent target quarterturn",apply(target_turn,(40,60)),(F(50),F(50)))
    check("target turn does not mutate source box",world,tuple(map(F,(85,105,10,5))))

    # Same source world box, host PhysicalBox=(10,20,210,297), output default PDF points.
    k=F(360,127);x,y,w,h=world
    pdf_rect=((x-10)*k,(20+297-y-h)*k,(x+w-10)*k,(20+297-y)*k)
    check("PDF source rectangle",pdf_rect,(75*k,207*k,85*k,212*k))

    out={"geometryAssertionsPassed":True,"assertionCount":len(checks),
         "equationScope":"Independent exact rational math for explicitly stated object-local adaptation. No production AffineMatrix/Box code used. Not an OFD viewer hit oracle or IEEE754 implementation proof.",
         "selectedInterpretation":{"ownerBoundary":boundary,"RegionLocal":raw,"worldHit":world},
         "unverifiedAlternativePageFrame":{"worldHit":alternative,"distinguishingPoints":[(86,106),(46,56)]},
         "sourceTranslation":{"worldMatrix":t,"translatedBoundaryOrigin":(47,39),"newGraphicCTM":rebased_c,"rawRegionUnchanged":raw,"worldHit":moved},
         "PDFRect":pdf_rect,"checks":checks}
    path=Path(__file__).resolve().parent/"geometry-checks.json"
    path.write_text(json.dumps(encode(out),ensure_ascii=False,indent=2)+"\n")
    print(f"PASS {len(checks)} exact geometry assertions; Region frame choice/viewer compatibility remain unverified.")


if __name__=="__main__":
    main()
