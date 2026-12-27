"""Offline WH-OP reader. stdin is base64 UTF8, stdout is framed mono PCM.
Run inside the Yu01 folder with the local pack's isolated Python.
"""
import base64
import os
import sys
import struct
import re
import unicodedata
from pathlib import Path

home = Path.cwd()
sys.path[:0] = [str(home), str(home / 'deps'), str(home / 'RVC')]
# Optional CUDA build is shipped in its own tree. Without it, the base
# package is self-contained. Keep the same text and RVC pipeline on CPU.
accelerator = home.parent / 'Accelerator'
if (os.environ.get('WHALE_VOICE_CPU') != '1'
        and (accelerator / 'torch/lib/torch_cuda.dll').is_file()
        and (accelerator / 'torch/__init__.py').is_file()):
    sys.path.insert(0, str(accelerator))
os.environ.update(HF_HUB_OFFLINE='1', TRANSFORMERS_OFFLINE='1',
                  OMP_NUM_THREADS='4', OPENBLAS_NUM_THREADS='1', MKL_NUM_THREADS='4')

K = Path('../Kokoro')
DIGITS = '零一二三四五六七八九'
NAMES = {'ai':'诶爱', 'api':'诶批爱', 'gpt':'吉批踢', 'llm':'艾勒艾勒艾姆',
         'wh-op':'威尔欧批', 'opencode':'open code', 'deepseek':'deep seek',
         'whalefocus':'whale focus', 'astra':'阿斯特拉', 'ok':'欧凯',
         'kimi':'基米', 'gemini':'杰米奈', 'qwen':'千问'}
ABC = '诶 比 西 迪 伊 艾弗 吉 艾尺 爱 杰 开 艾勒 艾姆 恩 欧 批 丘 阿 艾丝 踢 优 维 达布溜 艾克斯 歪 贼'.split()


def numbers(match):
    s = match[0]
    if len(s)>4 or s.startswith('0'):
        return ''.join(DIGITS[int(x)] for x in s)
    out = ''
    for i,digit in enumerate(s):
        pos = len(s)-i-1
        if digit=='0':
            if not out.endswith('零'): out+='零'
            continue
        if not(i==0 and pos==1 and digit=='1'):
            out+=DIGITS[int(digit)]
        out+=' 十百千'[pos].strip()
    return out.rstrip('零')


def normalize(s):
    s = unicodedata.normalize('NFKC',s).lower().strip()
    s = re.sub(r'(?<![0-9])([01]?[0-9]|2[0-3]):([0-5][0-9])(?![0-9])',
               lambda m:str(int(m[1]))+'点'+(m[2]+'分' if m[2]!='00' else '整'),s)
    s = re.sub(r'(\d+(?:\.\d+)?)%',r'百分之\1',s)
    s = re.sub(r'\d{4}(?=年)',lambda m:''.join(DIGITS[int(d)] for d in m[0]),s)
    s = re.sub(r'(?<=\d)\.(\d+)',lambda m:'点'+''.join(DIGITS[int(d)] for d in m[1]),s)
    s = re.sub('[0-9]+',numbers,s)
    s = re.sub(r"wh-op|[a-z]+",lambda m:NAMES.get(m[0],m[0]),s)
    return re.sub(r'[…]{1,}|\.{2,}', '，', s).translate(str.maketrans('，。？！；：、',',.?!;:,'))


def load():
    global np, torch, signal, prepare, convert, tts, style, token, zh, en
    from testb import np, torch, signal, prepare, convert, dev
    import onnxruntime as ort
    torch.set_flush_denormal(True)
    ort.set_default_logger_severity(3)
    options = ort.SessionOptions()
    options.intra_op_num_threads = 4
    options.inter_op_num_threads = 1
    options.log_severity_level = 3
    options.add_session_config_entry('session.set_denormal_as_zero','1')
    providers = ['CPUExecutionProvider']
    if dev=='cuda' and 'CUDAExecutionProvider' in ort.get_available_providers():
        providers.insert(0,('CUDAExecutionProvider',{'device_id':0,
            'cudnn_conv_algo_search':'HEURISTIC','cudnn_conv_use_max_workspace':'0',
            'arena_extend_strategy':'kSameAsRequested','use_tf32':1}))
    tts = ort.InferenceSession(str(K/'model.onnx'),options,providers=providers)
    style = np.memmap(K/'voices.bin',mode='r',dtype='<f4',shape=(103,510,1,256))
    token = {a:int(b) for a,b in (line.rsplit(' ',1) for line in
             (K/'tokens.txt').read_text('utf-8').splitlines())}

    def lexicon(file):
        lex = {}
        for line in (K/file).read_text('utf-8').splitlines():
            word,*phones=line.split()
            seq=[token[p] for p in phones if p in token]
            if seq: lex.setdefault(word,seq)
        return lex
    zh = lexicon('lexicon-zh.txt')
    en = lexicon('lexicon-us-en.txt')


def phones(text):
    result=[]
    for part in re.findall(r"[a-z]+(?:'[a-z]+)?|[\u3400-\u9fff]+|[,.:!?;]",text):
        if part.isascii():
            if part in ',.:!?;':
                if result and result[-1] not in (1,2,3,4,5,6): result.append(token[part])
                continue
            if part in en:
                if result: result.append(token[' '])
                result.extend(en[part])
                result.append(token[' '])
                continue
            part=''.join(ABC[ord(ch)-97] for ch in part[:15] if 'a'<=ch<='z')
        i=0
        while i<len(part):
            for n in range(min(5,len(part)-i),0,-1):
                key = part[i:i+n]
                if key in zh:
                    result.extend(zh[key])
                    break
            i+=n
    if not result or len(result)>505: raise ValueError('no speakable tokens')
    if result[-1] not in (1,2,3,4,5,6):result.append(token['.'])
    return result


def guide(text,bright):
    line=normalize(text)
    ids=phones(line)
    # The two Kokoro speakers supply pacing only. Both use the same yu01 RVC.
    sid=49 if bright else 53
    speed=1.035 if bright else 1.045
    if len(ids)>46: speed+=.025
    if line.endswith('?'): speed-=.025
    feed={'tokens':np.asarray([[0]+ids+[0]],dtype='int64'),
          'style':style[sid,len(ids)-1], 'speed':np.array([speed],dtype='f')}
    pcm = tts.run(['audio'],feed)[0].reshape(-1)
    if len(pcm)>24000*40 or not np.isfinite(pcm).all(): raise ValueError('invalid guide')
    return signal.resample_poly(pcm,147,80).astype('f')


RATE=44100


def render(x,text):
    voiced=np.flatnonzero(abs(x)>.003)
    if not len(voiced): raise ValueError('silent guide')
    x=x[max(0,voiced[0]-3300):voiced[-1]+6000].copy()
    n=len(x)
    x=np.pad(x*(.5/np.max(abs(x))),(0,max(0,22050-n)))
    # Keep the original F0 contour, including the rises of Mandarin questions.
    # No dry high-frequency overlay or global pitch shifting.
    y=convert(x,prepare(x),0,.75,.33,382)[:n]
    active=y[np.abs(y)>.015]
    if not len(active) or not np.isfinite(y).all(): raise ValueError('silent conversion')
    y*=min(.112/np.sqrt(np.mean(active**2)),3.2)
    # Shorten only unusually long breaks within a sentence, after conversion.
    step=441
    env=np.max(abs(y[:n//step*step].reshape(-1,step)),axis=1)
    silence=np.r_[False,env<.004,False].astype('i')
    pieces=[]
    cursor=0
    for start,end in zip(np.flatnonzero(np.diff(silence)==1),np.flatnonzero(np.diff(silence)==-1)):
        if end-start>55:
            pieces.append(y[cursor:(start+20)*step])
            cursor=(end-20)*step
    pieces.append(y[cursor:])
    y=np.concatenate(pieces)
    ramp=np.linspace(0,1,min(220,len(y)//2),dtype='f')
    y[:len(ramp)]*=ramp
    y[-len(ramp):]*=ramp[::-1]
    gap=.10 if text[-1] in '！？?!' else .055 if text[-1] in '。.' else .01
    return np.pad(np.clip(y,-.88,.88),(0,round(RATE*gap))).astype('<f4')


def run():
    # stdout carries only 32-bit lengths and PCM. No transcript or WAV on disk.
    pipe=os.fdopen(os.dup(sys.stdout.fileno()),'wb')
    os.dup2(sys.stderr.fileno(),sys.stdout.fileno())
    sys.stdout=sys.stderr

    def send(count,data=b''):
        pipe.write(struct.pack('<i',count))
        pipe.write(data)
        pipe.flush()

    try:
        load()
        with torch.inference_mode():
            render(guide('嗯，好。',False),'嗯，好。')
    except Exception:
        send(-1)
        return
    send(0)
    for line in sys.stdin.buffer:
        try:
            if len(line)>2048 or line[:1] not in (b'C',b'D'): raise ValueError()
            text=base64.b64decode(line[1:].strip(),validate=True).decode('utf-8').strip()
            if not 0<len(text)<=128: raise ValueError()
            x=guide(text,line[:1]==b'C')
        except Exception:
            send(-2)
            continue
        try:
            with torch.inference_mode():
                y=render(x,text)
        except Exception:
            send(-3)
            continue
        send(len(y),y.tobytes())


if __name__=='__main__':
    try: run()
    except BrokenPipeError: pass
