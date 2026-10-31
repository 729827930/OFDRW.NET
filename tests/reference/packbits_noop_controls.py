"""MIT owned minimal position/parity inputs; independent public-API controls."""
import struct

def write(directory):
    directory.mkdir(exist_ok=False);cases=[]
    def tiff(payload):
        tags=[(256,4,4),(257,4,1),(258,3,8),(259,3,32773),(262,3,1),(273,4,134),(277,3,1),(278,4,1),(279,4,len(payload)),(284,3,1)]
        out=bytearray(b'II*\0'+struct.pack('<I',8)+struct.pack('<H',10))
        for tag,kind,value in tags:out.extend(struct.pack('<HHI',tag,kind,1)+(struct.pack('<H',value)+b'\0\0'if kind==3 else struct.pack('<I',value)))
        out.extend(b'\0'*4);assert len(out)==134;return bytes(out)+payload
    payloads=[(f'prefix-{n}',bytes([128])*n+bytes([3,17,51,85,119]))for n in range(5)]
    payloads +=[(f'middle-{n}',bytes([0,17])+bytes([128])*n+bytes([2,51,85,119]))for n in range(1,5)]
    payloads +=[(f'tail-{n}',bytes([3,17,51,85,119])+bytes([128])*n)for n in range(1,4)]
    for name,payload in payloads:
        path=directory/(name+'.tif');path.write_bytes(tiff(payload));cases.append(dict(path=path,expected=bytes([17,51,85,119]),payloadHex=payload.hex()))
    return cases
