import os,sys
sys.path.insert(0,os.getcwd())
from network import *
import json
def prepare(src,padding='constant'):
    y=signal.resample_poly(src,160,441)
    y=signal.filtfilt(*signal.butter(5,48,fs=16000,btype='high'),y).astype('f')
    x=torch.as_tensor(np.pad(y,16000,mode=padding),device=dev)
    f0=pitch(x)
    base=features(x)
    xx=base[0].cpu().numpy().astype('float32')
    dist,nn=idx.search(xx,8)
    assert nn.min()>=0
    score=np.maximum(dist,1e-6)**-2
    score/=score.sum(axis=1,keepdims=True)
    target=(vectors[nn]*score[...,None]).sum(axis=1)
    alt=torch.as_tensor(target,device=dev).unsqueeze(0)
    return base,alt,f0
def env(x,n):
    return np.sqrt(np.maximum(1e-11,uniform_filter1d(x.astype('d')**2,n)))
def convert(src,prepared,steps=0,rate=.75,protect=.33,seed=10):
    base,alt,f0=prepared
    torch.manual_seed(seed)
    n=min(2*base.size(1),len(f0))
    freq=f0[:n]*np.float32(2**(steps/12))
    coarse=np.round(np.clip(1+254*(np.log1p(freq/700)-np.log1p(50/700))/(np.log1p(1100/700)-np.log1p(50/700)),1,255)).astype('int64')
    frequency=torch.as_tensor(freq,device=dev).unsqueeze(0)
    tones=torch.as_tensor(coarse,device=dev).unsqueeze(0)
    m=torch.where(frequency>0,1.,protect).unsqueeze(-1) if protect<.5 else 1.
    feat=base.repeat_interleave(2,1)[:,:n]+(alt-base).repeat_interleave(2,1)[:,:n]*rate*m
    out=net.infer(feat,torch.tensor([n],device=dev),tones,frequency,torch.tensor([0],device=dev))[0][0,0]
    out=out[40000:40000+round(len(src)*40000/44100)].cpu().numpy()
    y=signal.resample_poly(out,441,400)[:len(src)]
    if len(y)<len(src):y=np.pad(y,(0,len(src)-len(y)))
    y*=np.clip((env(src,26460)/(env(y,26460)+.00001))**.75,.18,5.0)
    y*=np.clip(env(src,2646)/.002,0,1)
    y*=.92/max(.92,np.max(np.abs(y)))
    return y.astype('f')
