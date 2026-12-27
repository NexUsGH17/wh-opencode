import os,sys,pathlib,argparse
from pathlib import Path
sys.path[:0]=[os.getcwd(),os.path.join(os.getcwd(),'deps'),os.path.join(os.getcwd(),'RVC')]
import numpy as np,torch,faiss
from torch.nn import functional as F
torch.set_num_threads(4)
faiss.omp_set_num_threads(4)
from infer.module.models import SynthesizerTrnMs768NSFsid

from scipy import signal
from scipy.io import wavfile
from scipy.ndimage import uniform_filter1d
import warnings,time
warnings.filterwarnings('ignore', category=FutureWarning)
dev='cuda' if os.environ.get('WHALE_VOICE_CPU') != '1' and torch.cuda.is_available() else 'cpu'
class Meta:pass
with torch.serialization.safe_globals([(Meta,'fairseq.data.dictionary.Dictionary')]):
    d=torch.load("hubert_base.pt",map_location='cpu',weights_only=True)['model']
w={k:v.float().to(dev) for k,v in d.items() if not k.startswith(('encoder.layers_1','final_proj','label_embs'))}
del d
def lin(x,s):return F.linear(x,w[s+'.weight'],w[s+'.bias'])
def norm(x,s):return F.layer_norm(x,(x.size(-1),),w[s+'.weight'],w[s+'.bias'])
pos='encoder.pos_conv.0.'
pos_w=torch._weight_norm(w[pos+'weight_v'],w[pos+'weight_g'],2)
def features(audio):
    x=audio[None,None,:]
    for i,stride in enumerate((5,2,2,2,2,2,2)):
        p=f'feature_extractor.conv_layers.{i}.'
        x=F.conv1d(x,w[p+'0.weight'],stride=stride)
        if i==0:x=F.group_norm(x,x.size(1),w[p+'2.weight'],w[p+'2.bias'])
        x=F.gelu(x)
    x=lin(norm(x.transpose(1,2),'layer_norm'),'post_extract_proj')
    z=F.conv1d(x.transpose(1,2),pos_w,w[pos+'bias'],padding=64,groups=16)[:,:,:-1]
    x=norm(x+F.gelu(z).transpose(1,2),'encoder.layer_norm')
    for i in range(12):
        p=f'encoder.layers.{i}.'
        q,k,v=[lin(x,p+'self_attn.'+a+'_proj').reshape(1,-1,12,64).transpose(1,2) for a in 'qkv']
        attn=F.scaled_dot_product_attention(q,k,v).transpose(1,2).reshape(1,-1,768)
        x=norm(x+lin(attn,p+'self_attn.out_proj'),p+'self_attn_layer_norm')
        x=norm(x+lin(F.gelu(lin(x,p+'fc1')),p+'fc2'),p+'final_layer_norm')
    return x

from rmvpe_net import E2E
def load(name):return torch.load(name,map_location='cpu',weights_only=True)
pitch_net=E2E(4,1,(2,2))
pitch_net.load_state_dict(load('rmvpe.pt'))
pitch_net.eval().to(dev)
edges=700*(np.exp(np.linspace(np.log1p(30/700),np.log1p(8000/700),130))-1)
fft=np.fft.rfftfreq(1024,1/16000)
a=(fft[None,:]-edges[:-1,None])/np.diff(edges)[:,None]
basis=torch.as_tensor(np.maximum(0,np.minimum(a[:-1],1-a[1:]))*2/(edges[2:,None]-edges[:-2,None]),device=dev,dtype=torch.float32)
hann=torch.hann_window(1024,device=dev)
def pitch(audio):
    spec=torch.stft(audio[None,:],1024,160,1024,window=hann,center=True,return_complex=True).abs()
    mel=(basis@spec).clamp_min(1e-5).log()
    t=mel.size(-1)
    h=pitch_net(F.pad(mel,(0,(-t)%32)))[0,:t].float().cpu().numpy()
    m=h.argmax(1)[:,None]+np.arange(-4,5)
    prob=np.pad(h,((0,0),(4,4)))[np.arange(t)[:,None],m+4]
    cents=(prob*(20*m+1997.3794084376191)).sum(1)/np.maximum(prob.sum(1),1e-7)
    return np.where(h.max(1)>.03,10*2**(cents/1200),0).astype('f')
ck=load('yu01.pth')
cfg=ck['config']
cfg[-3]=ck['weight']['emb_g.weight'].size(0)
net=SynthesizerTrnMs768NSFsid(*cfg,is_half=False)
del net.enc_q
print(net.load_state_dict(ck['weight'],strict=False))
net=net.eval().float().to(dev)
net.remove_weight_norm()
del ck
idx=faiss.read_index(str(next(Path('.').glob('*.index'))))
idx.nprobe=4
vectors=idx.reconstruct_n(0,idx.ntotal)
print('Ready',idx.ntotal,idx.nprobe)
