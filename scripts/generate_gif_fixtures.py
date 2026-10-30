#!/usr/bin/env python3
"""Recreate owned GIF test patterns with Pillow as an independent pixel decoder.

Validation tool only; no third-party decoder source is copied into the product.
Requires an exclusive new output directory. The stored fixture provenance records
the actual Pillow version; different encoders may change compressed bytes.
"""
from pathlib import Path
import argparse,hashlib,json,struct
from PIL import Image,__version__
if not __debug__:raise RuntimeError('Do not disable acceptance assertions with python -O')
p=argparse.ArgumentParser();p.add_argument('--output',required=True,type=Path);a=p.parse_args();out=a.output;out.mkdir(parents=True,exist_ok=False)
palette=bytes([20,130,220,220,60,30,30,190,70,240,200,20])
def codes(indices):
    size=3;next_code=6;rows=[(4,size)];prior=False
    for index in indices:
        rows.append((index,size))
        if prior and next_code<4096:
            next_code+=1
            if next_code==1<<size and size<12:size+=1
        prior=True
    return rows+[(5,size)]
def pack(values):
    bits=[(n>>bit)&1 for n,size in values for bit in range(size)]
    return bytes(sum(v<<bit for bit,v in enumerate(bits[start:start+8]))for start in range(0,len(bits),8))
def gif(w,h,values,modern=False,alpha=False,local=False,interlace=False,lzw=None):
    data=pack(codes(values)if lzw is None else lzw);b=bytearray(b'GIF89a'if modern else b'GIF87a');b+=struct.pack('<HHBBB',w,h,0 if local else 0x81,255 if local else 0,0)
    if not local:b+=palette
    if alpha:b+=bytes([0x21,0xf9,4,1,0,0,0,0])
    b+=b','+struct.pack('<HHHHB',0,0,w,h,(0x81 if local else 0)|(0x40 if interlace else 0))
    if local:b+=palette
    b.append(2)
    for start in range(0,len(data),233):b.append(len(data[start:start+233]));b+=data[start:start+233]
    return bytes(b+b'\x00;')
rows=[]
for name,w,h,modern,alpha,local,interlace in [('palette87',4,3,False,False,False,False),('transparent89',4,3,True,True,False,False),('local89',7,9,True,True,True,False),('interlaced89',9,19,True,True,False,True),('deferred-clear',64,97,False,False,False,False)]:
    pixels=[(x*3+y)%4 for y in range(h)for x in range(w)];stream=pixels
    if interlace:
        order=[y for start,step in[(0,8),(4,8),(2,4),(1,2)]for y in range(start,h,step)];stream=[pixels[y*w+x]for y in order for x in range(w)]
    data=gif(w,h,stream,modern,alpha,local,interlace);f=out/(name+'.gif');f.write_bytes(data);im=Image.open(f).convert('RGBA');expected=bytes(v for i in pixels for v in[*palette[i*3:i*3+3],0 if alpha and i==0 else 255]);assert im.tobytes()==expected;im.save(out/(name+'.png'));rows.append(dict(name=name,width=w,height=h,gifSHA256=hashlib.sha256(data).hexdigest(),rgbaSHA256=hashlib.sha256(expected).hexdigest()))
f=out/'kwkwk.gif';f.write_bytes(gif(3,1,[0,0,0],lzw=[(4,3),(0,3),(6,3),(5,3)]));assert Image.open(f).convert('RGB').tobytes()==palette[:3]*3
w,h=129,131;im=Image.new('P',(w,h));im.putpalette(bytes(v for i in range(256)for v in[i,(i*73)%256,(i*131)%256]));im.putdata([(x*37+y*13+(x*y)%251)%256 for y in range(h)for x in range(w)]);im.save(out/'dictionary89.gif',optimize=False);im.convert('RGBA').save(out/'dictionary89.png');rows.append(dict(name='dictionary89',width=w,height=h,gifSHA256=hashlib.sha256((out/'dictionary89.gif').read_bytes()).hexdigest(),rgbaSHA256=hashlib.sha256(im.convert('RGBA').tobytes()).hexdigest()))
(out/'provenance.json').write_text(json.dumps(dict(license='project MIT; all image pixel patterns self-generated',sourceCodeCopied=False,manualLiteralStreamsIndependentlyDecodedBy='Pillow '+__version__,files=rows),indent=2)+'\n')
print(json.dumps(dict(patterns=7,independentPixelReference='Pillow '+__version__)))
