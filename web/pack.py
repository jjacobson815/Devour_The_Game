# Builds web/index.html from web/src.html plus the game's own models and floor. Needs numpy and pillow.
# Usage: python web/pack.py
from modelpack import *
M={}
for k,t,f,turn in [('vesicle',1,'nutrient_vesicle',0),('atp',1,'prop_atp_cluster',0),('swim',1,'flagellate_swimmer_b',1),('lyso',1,'lysosome',0),('mite',1,'crawling_mite_a',1),('mite2',1,'crawling_mite_b',1),('mito',1,'mitochondrion',0),('anemone',1,'prop_stalked_anemone',0),('arch',1,'prop_bone_lattice_arch',0),('pod',1,'prop_spore_pod',0),('cilia',1,'prop_cilia_tuft',0),('gate',1,'prop_pore_gate',0),('husk',1,'prop_broken_cell_husk',0),('virus',1,'viral_capsid',0),('bundle',1,'prop_collagen_bundle',0),('isopod',2,'armored_isopod',1)]:
    M[k]=pack(load(f'{R}tier{t}/models/{f}.glb'),turn)
b=load(R+'tier2/models/abyssal_behemoth.glb');base=min((q[2]+q[1])[:,1].min() for q in b)
sh=lambda qs:[(q[0],q[1]-np.array([0,base,0]),*q[2:]) for q in qs]
M['boss']=pack(sh([q for q in b if q[0]=='body' or q[0].startswith('jaw')]),fit=False,centre=False)
M['arm']=pack(sh([q for q in b if q[0]=='tent_0']),fit=False,centre=False)
# --- Deep sea ---
paint=lambda qs,f:[(*q[:4],np.c_[np.clip(f(q[4][:,:3]),0,1),q[4][:,3:]],*q[5:]) for q in qs]
# Red is kept for hazards and the water is blue, so the krill are warm and the siphonophore's red bell is violet.
lum=lambda c:c.max(1,keepdims=True)
warm=lambda t:lambda c:np.array(t)*(.62+.5*lum(c)/lum(c).max())
def violet(c):
    red=(c[:,0]>c[:,2]*1.25)&(c[:,0]>c[:,1]*1.6);o=c.copy();o[red]=np.c_[c[red,0]*.66,c[red,1]*.9+c[red,0]*.10,c[red,0]*1.02];return o
T2=lambda f:load(R+'tier2/models/'+f+'.glb')
for k,f,t in [('krill1','schooling_krill_a',(1,.66,.40)),('krill2','schooling_krill_b',(1,.84,.48)),('krill3','schooling_krill_c',(1,.74,.66))]:M[k]=pack(paint(T2(f),warm(t)))
for k,f in [('pyrite','vent_pyrite'),('coral1','coral_membrane_a'),('coral2','coral_membrane_b'),('coral3','coral_membrane_c'),('smoker','vent_smoker'),('whale','prop_whale_bone_arch'),('crinoid','prop_crinoid_garden'),('barnacle','prop_barnacle_cluster'),('ammonite','prop_ammonite_steps'),('probe','prop_sunken_probe')]:M[k]=pack(T2(f))
M['siphon']=pack(paint(T2('stinging_siphonophore'),violet))
# The whole Capillary Reef as one crumb: its slab, with a few of its own models standing on it.
def slab(n=10,d=.24):
    P=[];N=[];C=[];I=[];q=np.random.default_rng(4)
    def face(o,u,v,nrm,col,m):
        b=len(P)
        for i in range(m+1):
            for j in range(m+1):P.append(o+u*i/m+v*j/m);N.append(nrm);C.append([*(np.array(col)*(.8+.4*q.random())),.05])
        for i in range(m):
            for j in range(m):a=b+i*(m+1)+j;I.extend([a,a+1,a+m+1,a+1,a+m+2,a+m+1])
    A=np.array;face(A([-1.,0,-1]),A([2.,0,0]),A([0,0,2.]),[0,1,0],(.74,.36,.50),n)
    for o,u,w in [([-1.,-d,1],[2.,0,0],[0,0,1]),([1.,-d,-1],[0,0,2.],[1,0,0])]:face(A(o),A(u),A([0,d,0]),w,(.42,.17,.27),4)
    k=len(P);return ('slab',np.zeros(3),A(P),A(N,float),np.clip(A(C),0,1),np.tile([.1,0],(k,1)),np.tile([.5,0],(k,1)),A(I,'u4'))
def mini(f,x,z,s):
    qs=load(f'{R}tier1/models/{f}.glb');P=np.vstack([q[2]+q[1] for q in qs]);lo,hi=P.min(0),P.max(0);c=np.array([(lo[0]+hi[0])/2,lo[1],(lo[2]+hi[2])/2]);w=max(hi[0]-lo[0],hi[2]-lo[2])/2
    return [(q[0],np.array([x,0,z]),(q[2]+q[1]-c)/w*s,q[3],q[4],q[5],np.c_[np.full(len(q[6]),.5),q[6][:,1]],q[7]) for q in qs]
M['reef']=pack([slab()]+[q for a in [('prop_broken_cell_husk',-.5,-.45,.42),('prop_pore_gate',.45,-.5,.42),('prop_stalked_anemone',-.55,.5,.36),('prop_spore_pod',.5,.45,.36),('nutrient_vesicle',0,.05,.2)] for q in mini(*a)],fit=False,centre=False)
im=np.asarray(Image.open(R+'tier1/terrain/trabecular_iridescent_albedo.png').convert('RGB').filter(ImageFilter.GaussianBlur(1.2)),float)/255
g=im.mean(2,keepdims=True);lo,hi=np.array([.40,.165,.285]),np.array([.66,.32,.46]);f=(lo+(hi-lo)*np.clip(g*1.35,0,1)**.8)*.76+(.30+.42*im)*.24
B=io.BytesIO();Image.fromarray((np.clip(f,0,1)*255).astype('uint8')).save(B,'JPEG',quality=74)
lo,hi=np.array([.150,.262,.318]),np.array([.33,.48,.53]);f=lo+(hi-lo)*np.clip((g-g.mean())*1.25+.42,0,1)
D=io.BytesIO();Image.fromarray((np.clip(f,0,1)*255).astype('uint8')).save(D,'JPEG',quality=70)
js='const ART='+json.dumps(M,separators=(',',':'))+',FLOOR="data:image/jpeg;base64,'+base64.b64encode(B.getvalue()).decode()+'",FLOOR_DEEP="data:image/jpeg;base64,'+base64.b64encode(D.getvalue()).decode()+'";'
s=open(HERE+'src.html',encoding='utf-8').read();assert '/*ART*/' in s;open(HERE+'index.html','w',encoding='utf-8',newline='\n').write(s.replace('/*ART*/',js));print(len(js))
