"""Package and verify a WH-OP ZIP. Optionally reuse identical deflated streams
from an already verified local build, without changing that build."""
from pathlib import Path
import sys,os,hashlib,zipfile,struct,shutil,time,copy
root,output=map(Path,sys.argv[1:3])
old=Path(sys.argv[3]) if len(sys.argv)>3 else None
assert root.name=='WH-OP-v1.0' and not output.exists()
is_gpu=(root/'WhaleVoicePack/Accelerator').is_dir() and not (root/'WhaleFocus.exe').exists()
manifest=root/('WhaleVoicePack/Accelerator/SHA256SUMS.txt' if is_gpu else 'SHA256SUMS.txt')
def digest(p):
    with p.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()
def avoid(n):
    parts=Path(n.lower()).parts
    return any(x in {'.git','__pycache__','.env','logs','appdata','temp','credentials.json','auth.json'} or x.startswith(('whalefocus.keys','whalefocus.save','whale-thread-')) or x.endswith(('.log','.pyc','.lnk','.tmp','.dp','.bak','.pdb','.dmp')) for x in parts)
entries={}
for p in sorted(root.rglob('*'),key=lambda p:p.as_posix().lower()):
    assert not p.is_symlink() and not p.is_junction(),p
    if not p.is_file() or p==manifest: continue
    name=p.relative_to(root).as_posix()
    if avoid(name): raise ValueError(name)
    entries[name]=digest(p)
manifest.write_text(''.join(f'{v}  {k}\n' for k,v in entries.items()),encoding='utf-8')
entries[manifest.relative_to(root).as_posix()]=digest(manifest)
origin=None
if old is not None:
    origin=zipfile.ZipFile(old)
    hashes={k:h for h,k in (l.split('  ',1) for l in origin.read(root.name+'/SHA256SUMS.txt').decode('utf-8').splitlines())}
def reuse(z,oldname,newname):
    ref=origin.getinfo(root.name+'/'+oldname)
    if ref.flag_bits&9 or ref.compress_type!=8:return False
    data=copy.copy(ref)
    f=origin.fp
    f.seek(ref.header_offset+26)
    n,x=struct.unpack('<HH',f.read(4))
    f.seek(n+x,1)
    data.filename=data.orig_filename=newname
    data.header_offset=z.fp.tell()
    z.fp.write(data.FileHeader())
    left=ref.compress_size
    while left>0:
        b=f.read(min(4194304,left))
        if not b:raise EOFError()
        z.fp.write(b)
        left-=len(b)
    z.start_dir=z.fp.tell()
    z.filelist.append(data)
    z.NameToInfo[newname]=data
    return True
start=time.monotonic()
with zipfile.ZipFile(output,'x',compression=zipfile.ZIP_DEFLATED,compresslevel=1) as z:
    for n,h in entries.items():
        n0=n.replace('WhaleVoicePack/Accelerator/','WhaleVoicePack/Python/Lib/site-packages/')
        if origin and hashes.get(n0)==h and reuse(z,n0,root.name+'/'+n):continue
        z.write(root/n,root.name+'/'+n)
if origin:origin.close()
print('compressed',len(entries),output.stat().st_size,round(time.monotonic()-start,1),flush=True)
assert output.stat().st_size<2147483648
with zipfile.ZipFile(output) as z:
    assert len(entries)==len(z.infolist())
    for n,h in entries.items():
        with z.open(root.name+'/'+n) as r:
            assert hashlib.file_digest(r,'sha256').hexdigest()==h,n
h=digest(output)
output.with_suffix('.zip.sha256').write_text(h+'  '+output.name+'\n',encoding='ascii')
print('verified',h,round(time.monotonic()-start,1),flush=True)
