"""MIT owned RGB8 component-plane TIFF writer and explicit expected RGB bytes.
Uses the existing independent PackBits encoder, never the product decoder.
"""
from pathlib import Path
import argparse,hashlib,json,struct
from PIL import Image
from make_packbits_fixtures import encode,tiff as chunky_tiff

def tiff(w,h,rgb,*,compression=32773,endian='II',rows=2,reverse=False,gap=0,noops=False,streams=None,predictor=None):
    assert len(rgb)==w*h*3;e='<'if endian=='II'else'>';u16=lambda n:struct.pack(e+'H',n);u32=lambda n:struct.pack(e+'I',n)
    if streams is None:
        streams=[]
        for plane in range(3):
            raw=rgb[plane::3];lines=[raw[y*w:(y+1)*w]for y in range(h)]
            for y in range(0,h,rows):streams.append(b''.join((b'\x80\x80'if noops else b'')+encode(line)+ (b'\x80\x80'if noops else b'')if compression==32773 else line for line in lines[y:y+rows]))
    n=len(streams);fields={256:(4,[w]),257:(4,[h]),258:(3,[8,8,8]),259:(3,[compression]),262:(3,[2]),273:(4,[0]*n),277:(3,[3]),278:(4,[rows]),279:(4,[len(v)for v in streams]),284:(3,[2])}
    if predictor is not None:fields[317]=(3,[predictor])
    metaend=8+2+12*len(fields)+4;extra=bytearray();records=[];offsets=[0]*n
    for tag,(kind,values)in sorted(fields.items()):
        b=b''.join((u16(v)if kind==3 else u32(v))for v in values)
        at=None
        if len(b)>4:
            if len(extra)%2:extra.append(0)
            at=metaend+len(extra);extra.extend(b);stored=u32(at)
        else:stored=b.ljust(4,b'\0')
        records.append((tag,kind,len(values),stored,at))
    pixels=bytearray()
    for i in (range(n-1,-1,-1)if reverse else range(n)):
        pixels.extend(b'\xcc'*gap);offsets[i]=metaend+len(extra)+len(pixels);pixels.extend(streams[i])
    out=bytearray(endian.encode()+u16(42)+u32(8)+u16(len(fields)))
    for tag,kind,count,stored,at in records:
        if tag==273:
            data=b''.join(u32(v)for v in offsets)
            if at is None:stored=data.ljust(4,b'\0')
            else:extra[at-metaend:at-metaend+len(data)]=data
        out.extend(u16(tag)+u16(kind)+u32(count)+stored)
    out.extend(u32(0));out.extend(extra);out.extend(pixels);return bytes(out)

def main():
    p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();o=a.output;o.mkdir(exist_ok=False);cases=[];bad=[]
    def add(name,w,h,rgb,**opts):
        payload=tiff(w,h,rgb,**opts);rgba=bytes(c for i in range(0,len(rgb),3)for c in[*rgb[i:i+3],255]);(o/(name+'.tif')).write_bytes(payload);Image.frombytes('RGBA',(w,h),rgba).save(o/(name+'.png'));cases.append(dict(name=name,width=w,height=h,rgbHex=rgb.hex(),rgbaHex=rgba.hex(),sha256=hashlib.sha256(payload).hexdigest(),options=opts))
    for en in ['II','MM']:
        for c in [1,32773]:add(en.lower()+'-'+str(c),7,5,bytes((i*19+i//5)%256 for i in range(105)),compression=c,endian=en,rows=2,reverse=True,gap=3)
    add('one',1,1,bytes([1,127,254]),compression=1,rows=5)
    add('repeat128',128,2,bytes(v for _ in range(256)for v in[10,100,200]),rows=1)
    add('literal129',129,2,bytes((i*13)%256 for i in range(774)),rows=1,endian='MM')
    add('main',3,2,bytes([20,80,190]*3+[240,60,20]*3),rows=1,noops=True,reverse=True,gap=1)
    def invalid(name,b):
        (o/(name+'.tif')).write_bytes(b);bad.append(dict(file=name+'.tif',sha256=hashlib.sha256(b).hexdigest()))
    base=tiff(2,2,bytes(range(12)),compression=1,rows=1)
    def patch(tag,value,*,count=False,arrayindex=None,source=None):
        b=bytearray(base if source is None else source)
        for i in range(struct.unpack_from('<H',b,8)[0]):
            at=10+i*12
            if struct.unpack_from('<H',b,at)[0]!=tag:continue
            if count:struct.pack_into('<I',b,at+4,value)
            elif arrayindex is not None:ptr=struct.unpack_from('<I',b,at+8)[0];struct.pack_into('<I',b,ptr+4*arrayindex,value)
            else:struct.pack_into('<H'if struct.unpack_from('<H',b,at+2)[0]==3 else'I',b,at+8,value)
            break
        else:raise AssertionError(tag)
        return bytes(b)
    invalid('bad-offset-count',patch(273,5,count=True));invalid('bad-count-count',patch(279,5,count=True));invalid('bad-empty-plane',patch(279,0,arrayindex=5));invalid('bad-outside-plane',patch(273,len(base)+100,arrayindex=5));invalid('bad-short-plane',patch(279,1,arrayindex=4));invalid('bad-planar3',patch(284,3));invalid('bad-gray-planar',patch(284,2,source=chunky_tiff(2,2,1,bytes(range(4)),compression=1)));invalid('bad-shared-plane',patch(273,struct.unpack_from('<I',base,struct.unpack_from('<I',base,10+5*12+8)[0])[0],arrayindex=1))
    invalid('bad-row-cross',tiff(2,2,bytes(range(12)),rows=2,streams=[b'\x03\x00\x01\x02\x03']*3));invalid('bad-predictor',tiff(2,2,bytes(range(12)),predictor=2));invalid('bad-underfilled',tiff(2,2,bytes(range(12)),rows=2,streams=[b'\x00\x01']*3))
    (o/'cases.json').write_text(json.dumps(dict(license='MIT owned RGB samples/TIFF writer; no downloaded image',cases=cases,bad=bad),indent=2)+'\n');print(dict(cases=len(cases),bad=len(bad)))
if __name__=='__main__':main()
