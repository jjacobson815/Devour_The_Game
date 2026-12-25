# Reads the game's .glb models and packs them small enough to sit inside one web page.
import json,struct,base64,io,sys,numpy as np
from PIL import Image,ImageFilter
import os
HERE=os.path.dirname(os.path.abspath(__file__))+'/'
R=HERE+'../Game/assets/'
def load(f):
    b=open(f,'rb').read();l=struct.unpack('<I',b[12:16])[0];j=json.loads(b[20:20+l]);B=b[28+l:];out=[]
    def acc(i):
        a=j['accessors'][i];v=j['bufferViews'][a['bufferView']];T={5126:'<f4',5123:'<u2',5121:'u1',5125:'<u4'}[a['componentType']];n={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}[a['type']]
        o=v.get('byteOffset',0)+a.get('byteOffset',0);z=np.dtype(T).itemsize;s=v.get('byteStride',n*z)
        q=np.lib.stride_tricks.as_strided(np.frombuffer(B,'u1')[o:],(a['count'],n*z),(s,1)).copy().view(T).astype(float)
        if a.get('normalized'):q/=65535 if T=='<u2' else 255
        return q
    for n in j['nodes']:
        if 'mesh' not in n:continue
        for p in j['meshes'][n['mesh']]['primitives']:
            A=p['attributes'];c=acc(A['COLOR_0']);c=c if c.shape[1]==4 else np.c_[c,np.zeros(len(c))]
            out.append((n['name'],np.array(n.get('translation',[0,0,0])),acc(A['POSITION']),acc(A['NORMAL']),c,acc(A['TEXCOORD_0']),acc(A['TEXCOORD_1']),acc(p['indices']).astype('u4')[:,0]))
    return out
def pack(parts,turn=False,fit=True,scale=1,centre=True):
    P=np.vstack([q[2]+q[1] for q in parts]);N=np.vstack([q[3] for q in parts]);C=np.vstack([q[4] for q in parts]);U=np.vstack([q[5] for q in parts]);W=np.vstack([q[6] for q in parts])
    I=[];o=0
    for q in parts:I.append(q[7]+o);o+=len(q[2])
    I=np.concatenate(I)
    if turn:P=P[:,[2,1,0]]*[1,1,-1];N=N[:,[2,1,0]]*[1,1,-1]
    lo,hi=P.min(0),P.max(0);c=np.array([(lo[0]+hi[0])/2,lo[1],(lo[2]+hi[2])/2]) if centre else np.zeros(3)
    if fit:scale=1/(max(hi[0]-lo[0],hi[2]-lo[2])/2)
    P=(P-c)*scale;m=float(np.abs(P).max())
    e=lambda a:base64.b64encode(a.tobytes()).decode()
    return dict(m=round(m,5),c=[round(float(x*scale),4) for x in c],p=e(np.round(P/m*32767).astype('<i2')),n=e(np.round(np.clip(N,-1,1)*127).astype('i1')),k=e(np.round(np.clip(C,0,1)*255).astype('u1')),u=e(np.round(np.clip(np.c_[U,W],0,1)*255).astype('u1')),i=e(I.astype('<u2')))
