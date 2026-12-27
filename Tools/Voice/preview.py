"""Export the two fixed preview greetings from the real end-to-end check."""
from pathlib import Path
import sys,wave,array
tests,pack,folder=map(Path,sys.argv[1:])
out=pack/'Preview'
out.mkdir(exist_ok=True)
folder.mkdir(exist_ok=True,parents=True)
def collect(name,n):
    return b''.join((tests/f'{name}{i}.pcm').read_bytes() for i in range(1,n+1))
def export(file,data):
    samples=array.array('f',data)
    assert 44100 < len(samples) < 44100*45 and max(map(abs,samples)) < 1
    with wave.open(str(folder/file),'wb') as w:
        w.setparams((1,2,44100,0,'NONE','not compressed'))
        w.writeframes(array.array('h',(round(32767*f) for f in samples)).tobytes())
d,c,demo=collect('D',2),collect('C',2),collect('Demo',3)
(out/'D.pcm').write_bytes(d)
(out/'C.pcm').write_bytes(c)
export('轻柔.wav',d+bytes(4*17640)+demo)
export('活泼.wav',c)
export('两种语气.wav',d+bytes(4*28665)+c+bytes(4*30870)+demo+bytes(4*6615))
