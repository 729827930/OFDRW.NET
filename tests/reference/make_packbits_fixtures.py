#!/usr/bin/env python3
"""MIT, owned TIFF6 PackBits corpus. No downloaded image/font/code asset.
Independent writer/encoder and80-digit transfer reference; original file inputs
and exact sample bytes are retained so .NET decoding cannot define expectations.
"""
from pathlib import Path
import argparse,hashlib,json,struct
from decimal import Decimal,localcontext,ROUND_HALF_UP
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable corpus assertions')
def encode(row,noops=False):
 out=bytearray();i=0
 while i<len(row):
  j=i+1
  while j<len(row)and row[j]==row[i]and j-i<128:j+=1
  if j-i>=3:
   if noops:out.append(128)
   out.extend([257-(j-i),row[i]]);i=j;continue
  start=i;i=j
  while i<len(row)and i-start<128:
   j=i+1
   while j<len(row)and row[j]==row[i]and j-i<128:j+=1
   if j-i>=3:break
   i=min(j,start+128)
  chunk=row[start:i]
  if noops:out.append(128)
  out.append(len(chunk)-1);out.extend(chunk)
 return bytes(out)
def tiff(w,h,photo,raw,*,endian='II',rows=2,compression=32773,strips=None,reverse=False,gap=0,ifdAfter=False,shortCounts=False,omitRows=False,predictor=None):
 samples=3 if photo==2 else 1;assert len(raw)==w*h*samples;e='<'if endian=='II'else'>';u16=lambda n:struct.pack(e+'H',n);u32=lambda n:struct.pack(e+'I',n)
 rawRows=[raw[i*w*samples:(i+1)*w*samples]for i in range(h)];groups=[rawRows[i:i+rows]for i in range(0,h,rows)]
 if strips is None:strips=[b''.join(encode(row,True)for row in group)+b'\x80\x80'if compression==32773 else b''.join(group)for group in groups]
 assert len(strips)==len(groups);n=len(strips);fields={256:(4,[w]),257:(4,[h]),258:(3,[8]*samples),259:(3,[compression]),262:(3,[photo]),273:(4,[0]*n),277:(3,[samples]),279:(3 if shortCounts else 4,list(map(len,strips))),284:(3,[1])}
 if not omitRows:fields[278]=(4,[rows])
 else:assert n==1
 if predictor is not None:fields[317]=(3,[predictor])
 payload=bytearray();offsets=[0]*n
 def pixels(start):
  for i in(range(n-1,-1,-1)if reverse else range(n)):
   payload.extend(b'\xcc'*gap);offsets[i]=start+len(payload);payload.extend(strips[i])
 if ifdAfter:pixels(8);ifd=(8+len(payload)+1)&~1
 else:ifd=8
 metaEnd=ifd+2+len(fields)*12+4;extra=bytearray();entries=[]
 # Slots for offsets are patched after exact extra-field sizes are known.
 for tag,(typ,values)in sorted(fields.items()):
  data=b''.join((u16(v)if typ==3 else u32(v))for v in values)
  if len(data)<=4:location=None;stored=data.ljust(4,b'\0')
  else:
   if len(extra)&1:extra.append(0)
   location=metaEnd+len(extra);stored=u32(location);extra.extend(data)
  entries.append((tag,typ,len(values),stored,location))
 if not ifdAfter:pixels(metaEnd+len(extra))
 out=bytearray(endian.encode()+u16(42)+u32(ifd))
 if ifdAfter:out.extend(payload);out.extend(b'\0'*(ifd-len(out)))
 out.extend(u16(len(fields)))
 for tag,typ,count,stored,location in entries:
  if tag==273:
   data=b''.join(u32(v)for v in offsets)
   if location is None:stored=data.ljust(4,b'\0')
   else:extra[location-metaEnd:location-metaEnd+len(data)]=data
  out.extend(u16(tag)+u16(typ)+u32(count)+stored)
 out.extend(u32(0));out.extend(extra)
 if not ifdAfter:out.extend(payload)
 return bytes(out)
def display(raw,photo):
 if photo==2:return bytes(v for at in range(0,len(raw),3)for v in[*raw[at:at+3],255])
 with localcontext()as c:
  c.prec=80;values=[]
  for v in raw:
   n=Decimal(255-v if photo==0 else v)/255;x=Decimal('12.92')*n if n<=Decimal('0.0031308')else Decimal('1.055')*n**(Decimal(1)/Decimal('2.4'))-Decimal('0.055');q=int((x*255).quantize(Decimal(1),rounding=ROUND_HALF_UP));values.extend([q,q,q,255])
  return bytes(values)
def main():
 p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);a=p.parse_args();o=a.output;o.mkdir(exist_ok=False);cases=[]
 def add(name,w,h,photo,raw,**opts):
  b=tiff(w,h,photo,raw,**opts);control=tiff(w,h,photo,raw,endian=opts.get('endian','II'),rows=opts.get('rows',2),compression=1);rgba=display(raw,photo);(o/(name+'.tif')).write_bytes(b);(o/(name+'-raw.tif')).write_bytes(control);Image.frombytes('RGBA',(w,h),rgba).save(o/(name+'.png'));cases.append(dict(name=name,width=w,height=h,photo=photo,samplesHex=raw.hex(),displayRGBAHex=rgba.hex(),sourceSHA256=hashlib.sha256(b).hexdigest(),controlSHA256=hashlib.sha256(control).hexdigest(),options={k:([v.hex()for v in value]if k=="strips"else value)for k,value in opts.items()}))
 for endian in ['II','MM']:
  for photo in [0,1,2]:
   samples=3 if photo==2 else 1;raw=bytes((i*17+i//7)%256 for i in range(7*5*samples));add(endian.lower()+'-photo'+str(photo),7,5,photo,raw,endian=endian,rows=2,reverse=True,gap=3,shortCounts=True)
 for photo in [0,1]:add('ramp'+str(photo),256,2,photo,bytes(range(256))+bytes(range(255,-1,-1)),rows=1)
 add('literal128',128,1,1,bytes(range(128)),rows=1,omitRows=True)
 add('repeat128',128,1,1,b'\x11'*128,rows=1,strips=[bytes([129,17])])
 add('repeat2',2,1,1,b'\x71'*2,rows=1,strips=[bytes([255,113])])
 add('literal1',1,1,1,b'\x0e',rows=1,strips=[bytes([0,14])])
 add('noop-mix',129,1,1,b'\x07'*128+b'\x08',rows=1,strips=[bytes([128,129,7,128,0,8,128,128])])
 add('noop-flood',1,1,1,b'\x07',rows=1,strips=[b'\x80'*32768+b'\x00\x07\x80'])
 add('rgb-byte-repeat',4,3,2,bytes([20]*12+[0,10,10,10,200,200,200,3,3,3,99,99]+[0,10,20,30,40,50,60,70,80,90,100,110]),rows=2,ifdAfter=True)
 add('rgb-long',87,2,2,bytes((i*13)%256 for i in range(87*2*3)),rows=1,endian='MM')
 add('main',3,2,2,bytes([20,80,190,20,80,190,20,80,190,240,60,20,240,60,20,240,60,20]),rows=1)
 bad=[]
 def invalid(name,data):
  f='bad-'+name+'.tif';(o/f).write_bytes(data);bad.append(dict(file=f,sha256=hashlib.sha256(data).hexdigest()))
 raw=bytes(range(12))
 for name,stream in [('row-cross-literal',bytes([11])+raw),('row-cross-repeat',bytes([245,20])),('truncated-literal',bytes([5,1,2])),('truncated-repeat',bytes([251])),('nops-only',b'\x80'*20),('surplus',bytes([5])+raw[:6]+bytes([0,99]))]:invalid(name,tiff(2,2 if name.startswith('row-cross')else 1,2,raw if name.startswith('row-cross')else raw[:6],rows=2,strips=[stream]))
 invalid('empty',tiff(2,1,2,raw[:6],rows=1,strips=[b'']))
 invalid('predictor',tiff(2,1,2,raw[:6],rows=1,predictor=2))
 for c in [5,8,32946]:invalid('compression'+str(c),tiff(2,1,2,raw[:6],rows=1,compression=c))
 (o/'cases.json').write_text(json.dumps(dict(license='MIT owned corpus and independent encoder; reference standard not redistributed',cases=cases,bad=bad),indent=2)+'\n');print(json.dumps(dict(cases=len(cases),bad=len(bad),output=str(o))))
if __name__=='__main__':main()
