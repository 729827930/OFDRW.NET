"""Owned PNG fixtures from the normative8x8 pass-number pattern, not decoder stencils."""
import argparse,json,struct,zlib,hashlib
from pathlib import Path
PATTERN=[[1,6,4,6,2,6,4,6],[7]*8,[5,6,5,6,5,6,5,6],[7]*8,[3,6,4,6,3,6,4,6],[7]*8,[5,6,5,6,5,6,5,6],[7]*8]
def chunk(tag,b):return struct.pack('>I',len(b))+tag+b+struct.pack('>I',zlib.crc32(tag+b))
def encode(w,h,kind,depth,samples,palette=None,alpha=None,interlace=1,extra=b'',remove=0,bad_filter=False,first_filter=2):
 channels={0:1,2:3,3:1,4:2,6:4}[kind];raw=bytearray();rows=[]
 for p in range(1,8)if interlace==1 else[0]:
  previous=None;index=0
  for y in range(h):
   xs=[x for x in range(w)if p==0 or PATTERN[y%8][x%8]==p]
   if not xs:continue
   values=[samples[(y*w+x)*channels+c]for x in xs for c in range(channels)]
   row=bytearray((len(values)*depth+7)//8)
   for x,v in enumerate(values):
    if depth==8:row[x]=v
    else:row[x*depth//8]|=v<<(8-depth-(x*depth%8))
   if len(values)*depth%8:row[-1]|=(1<<(8-len(values)*depth%8))-1
   # Each pass begins with an up-dependent filter, cycling2/3/4/0/1.
   filt=(index+first_filter)%5;raw.append(5 if bad_filter and not raw else filt);bpp=max(1,(channels*depth+7)//8)
   for x,v in enumerate(row):
    a=row[x-bpp]if x>=bpp else 0;b=previous[x]if previous is not None else 0;c=previous[x-bpp]if previous is not None and x>=bpp else 0
    pp=a+b-c;pa,pb,pc=abs(pp-a),abs(pp-b),abs(pp-c);predict=[0,a,b,(a+b)//2,a if pa<=pb and pa<=pc else b if pb<=pc else c][filt];raw.append((v-predict)&255)
   rows.append(dict(passNumber=p,y=y,x=xs,filter=filt));previous=row;index+=1
 if remove:del raw[-remove:]
 raw+=extra;head=struct.pack('>IIBBBBB',w,h,depth,kind,0,0,interlace);chunks=[chunk(b'IHDR',head)]
 if palette is not None:chunks.append(chunk(b'PLTE',bytes(palette)))
 if alpha is not None:chunks.append(chunk(b'tRNS',bytes(alpha)))
 compressed=zlib.compress(raw);n=len(compressed)//2;chunks.extend([chunk(b'IDAT',compressed[:n]),chunk(b'IDAT',b''),chunk(b'IDAT',compressed[n:]),chunk(b'IEND',b'')])
 return b'\x89PNG\r\n\x1a\n'+b''.join(chunks),rows

def generate(out):
 out.mkdir(parents=True,exist_ok=False);cases=[]
 for kind,depth in [(0,d)for d in[1,2,4,8]]+[(3,d)for d in[1,2,4,8]]+[(2,8),(4,8),(6,8)]:
  w,h=17,9;ch={0:1,2:3,3:1,4:2,6:4}[kind];maximum=(1<<depth)-1;palette=[20,40,60,200,150,100,50,170,230][:min(3,1<<depth)*3]if kind==3 else None;alpha=[0,117]if kind==3 else[0,1]if kind==0 else[0,13,0,57,0,119]if kind==2 else None
  samples=[];rgba=[]
  for y in range(h):
   for x in range(w):
    if kind==3:
     n=(x+2*y)%(len(palette)//3);v=[n];color=palette[n*3:n*3+3]+[alpha[n]if n<len(alpha)else 255]
    elif kind==0:
     n=(x+2*y)%(maximum+1);v=[n];color=[n*255//maximum]*3+[0 if n==1 else 255]
    elif kind==2:
     v=[13,57,119]if x%3==0 else[(x*17+y*13)%256,(x*29+y*11)%256,(x*37+y*7)%256];color=v+[0 if v==[13,57,119]else 255]
    elif kind==4:v=[(x*17+y*7)%256,(x*31+y*19)%256];color=[v[0]]*3+[v[1]]
    else:v=[(x*17+y*13)%256,(x*29+y*11)%256,(x*37+y*7)%256,[0,117,255][(x+y)%3]];color=v
    samples+=v;rgba+=color
  name=f't{kind}-d{depth}';png,rows=encode(w,h,kind,depth,samples,palette,alpha);plain,_=encode(w,h,kind,depth,samples,palette,alpha,0);(out/(name+'.png')).write_bytes(png);(out/(name+'-plain.png')).write_bytes(plain)
  cases.append(dict(name=name,type=kind,depth=depth,width=w,height=h,samples=samples,rgba=rgba,palette=palette,transparency=alpha,sourceSHA256=hashlib.sha256(png).hexdigest(),plainSHA256=hashlib.sha256(plain).hexdigest(),rows=rows))
 # Small dimensions expose absent passes; all data authored here and stored with expected raw RGBA.
 for w,h in[(1,1),(1,2),(2,1),(2,2),(3,7),(7,3),(8,8),(9,9)]:
  samples=[(i*37+13)%256 for i in range(w*h*4)];png,rows=encode(w,h,6,8,samples);name=f'tiny-{w}x{h}';(out/(name+'.png')).write_bytes(png);cases.append(dict(name=name,type=6,depth=8,width=w,height=h,samples=samples,rgba=samples,palette=None,transparency=None,sourceSHA256=hashlib.sha256(png).hexdigest(),rows=rows))
 for first in[3,4]:
  w,h=9,5;samples=[(i*37+13)%256 for i in range(w*h*4)];png,rows=encode(w,h,6,8,samples,first_filter=first);name=f'first-filter-{first}';(out/(name+'.png')).write_bytes(png);cases.append(dict(name=name,type=6,depth=8,width=w,height=h,samples=samples,rgba=samples,palette=None,transparency=None,sourceSHA256=hashlib.sha256(png).hexdigest(),rows=rows))
 (out/'manifest.json').write_text(json.dumps(dict(origin='Original MIT fixtures using PNG3 8x8 pass numbers; no downloaded image data',cases=cases),indent=2)+'\n')
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('output',type=Path);generate(p.parse_args().output)
