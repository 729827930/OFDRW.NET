"""MIT own diagnostic state machine, not JDK implementation code or runtime.

The alternative consumes a byte after 0x80. It is a measured black-box behavior
hypothesis, never the expected image or a replacement for a reference output.
"""
import struct

def strips(data):
    assert len(data)<=262144 and data[:2] in [b'II',b'MM']
    endian='<' if data[:2]==b'II' else '>'
    u32=lambda at:struct.unpack_from(endian+'I',data,at)[0]
    start=u32(4);count=struct.unpack_from(endian+'H',data,start)[0];tags={}
    assert count<=128
    for i in range(count):
        at=start+2+12*i;tag,kind,n=struct.unpack_from(endian+'HHI',data,at)
        if kind not in [3,4]:continue
        assert n<=4096
        unit=2 if kind==3 else 4;pos=at+8 if n*unit<=4 else u32(at+8)
        tags[tag]=list(struct.unpack_from(endian+('H' if kind==3 else 'I')*n,data,pos))
    return [data[p:p+n] for p,n in zip(tags[273],tags[279])],tags

def packets(data,skip_after_noop=False):
    output=bytearray();at=0;events=[]
    while at<len(data):
        token=data[at];start=at;at+=1
        if token==128:
            extra=data[at] if skip_after_noop and at<len(data) else None
            if extra is not None:at+=1
            events.append(dict(offset=start,token=token,extraConsumed=extra));continue
        count=token+1 if token<128 else 257-token
        if token<128:output.extend(data[at:at+count]);at+=count
        else:
            if at==len(data):break
            output.extend(data[at:at+1]*count);at+=1
        assert len(output)<=2097152
    return bytes(output),events

def raw_model(data,skip_after_noop=False):
    parts,tags=strips(data);width=tags[256][0];height=tags[257][0]
    samples=tags.get(277,[1])[0];rows=tags.get(278,[height])[0];out=[];events=[]
    for i,part in enumerate(parts):
        decoded,trace=packets(part,skip_after_noop);size=width*samples*min(rows,height-i*rows)
        out.append(decoded[:size].ljust(size,b'\0'));events.append(trace)
    output=b''.join(out)
    if tags[262][0]==0:output=bytes(255-v for v in output)
    return output,events
