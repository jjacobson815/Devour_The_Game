# Builds web/index.html from web/src.html plus the game's own models and floor. Needs numpy and pillow.
# The first place's floor is web/tissue.jpg: trabecular_iridescent_albedo.png at 768 px, its edges blended so that it repeats without a seam.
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
# The whole Capillary Reef as one crumb: a low round patch of its ground, sinking away at an uneven rim, with a few of its own models standing on it.
def patch(R_=12,A_=40):
    P=[];C=[];I=[];q=np.random.default_rng(4);rim=lambda a:.86+.07*np.sin(3*a+1)+.05*np.sin(5*a+2.2)
    for i in range(R_+1):
        for j in range(A_):
            a=j/A_*2*np.pi;r=i/R_;y=.09*(1-r**3)-.07*r**8;P.append([np.cos(a)*r*rim(a),y,np.sin(a)*r*rim(a)])
            C.append([*(np.array((.70,.35,.48))*(.82+.36*q.random())*(1-.45*r**4)),.05])
            if i<R_:k=i*A_;n=(j+1)%A_;I.extend([k+j,k+n,k+A_+j,k+n,k+A_+n,k+A_+j])
    P=np.array(P);N=np.c_[P[:,0]*.3,np.ones(len(P)),P[:,2]*.3];N/=np.linalg.norm(N,axis=1,keepdims=True);k=len(P)
    return ('patch',np.zeros(3),P,N,np.clip(np.array(C),0,1),np.tile([.1,0],(k,1)),np.tile([.5,0],(k,1)),np.array(I,'u4'))
def mini(f,x,z,s):
    qs=load(f'{R}tier1/models/{f}.glb');P=np.vstack([q[2]+q[1] for q in qs]);lo,hi=P.min(0),P.max(0);c=np.array([(lo[0]+hi[0])/2,lo[1],(lo[2]+hi[2])/2]);w=max(hi[0]-lo[0],hi[2]-lo[2])/2
    return [(q[0],np.array([x,.05,z]),(q[2]+q[1]-c)/w*s,q[3],q[4],q[5],np.c_[np.full(len(q[6]),.5),q[6][:,1]],q[7]) for q in qs]
M['reef']=pack([patch()]+[q for a in [('prop_broken_cell_husk',-.5,-.45,.42),('prop_pore_gate',.45,-.5,.42),('prop_stalked_anemone',-.55,.5,.36),('prop_spore_pod',.5,.45,.36),('nutrient_vesicle',0,.05,.2)] for q in mini(*a)],fit=False,centre=False)
im=np.asarray(Image.open(R+'tier1/terrain/trabecular_iridescent_albedo.png').convert('RGB').filter(ImageFilter.GaussianBlur(1.2)),float)/255
g=im.mean(2,keepdims=True);lo,hi=np.array([.150,.262,.318]),np.array([.33,.48,.53]);f=lo+(hi-lo)*np.clip((g-g.mean())*1.25+.42,0,1)
D=io.BytesIO();Image.fromarray((np.clip(f,0,1)*255).astype('uint8')).save(D,'JPEG',quality=70)
# --- Far out (levels 4 to 6): the Orbital Grid's hulls, scaled and put side by side, so that no size needs a model of its own. (file, x, y, z, size, turn)
def ship(*list_):
    out=[]
    for f,x,y,z,k,turn in list_:
        c,d=np.cos(turn),np.sin(turn);T=np.array([[c,0,d],[0,1,0],[-d,0,c]])
        for q in load(f'{HERE}orbit/{f}.glb'):out.append((q[0],np.zeros(3),(q[2]+q[1])@T.T*k+np.array([x,y,z]),q[3]@T.T,q[4],q[5],q[6],q[7]))
    return out
H=np.pi/2
for k,l in dict(pod_a=[('orbital_satellite_a',0,.3,0,1,0)],pod_b=[('orbital_satellite_b',0,.3,0,1,0)],pod_c=[('orbital_satellite_c',0,.3,0,1,0)],dart=[('fleet_interceptor',0,.3,0,1,H)],
    twintug=[('fleet_interceptor',0,.3,-.34,.8,H),('fleet_interceptor',0,.3,.34,.8,H),('prop_docking_arm',-.05,.2,0,.62,H)],
    carrier=[('fleet_interceptor',.1,.42,0,1.25,H),('fleet_interceptor',-.12,.3,-.42,.72,H),('fleet_interceptor',-.12,.3,.42,.72,H),('prop_control_tower',-.28,.44,0,.42,0),('prop_docking_arm',.05,.26,0,.9,H),('orbital_satellite_b',-.5,.4,0,.5,H)]).items():M[k]=pack(ship(*l))
PIC={}
for k,f,side,q in [('orbit','orbit-backdrop',1024,80),('star','star-backdrop',1024,82),('galaxy','galaxy-backdrop',1280,72)]:
    if os.path.exists(HERE+f'far/{f}.jpg'):PIC[k]='data:image/jpeg;base64,'+base64.b64encode(open(HERE+f'far/{f}.jpg','rb').read()).decode()
for k in ['star','galaxy']:
    if os.path.exists(HERE+f'far/{k}-road.webp'):PIC[k+'Road']='data:image/webp;base64,'+base64.b64encode(open(HERE+f'far/{k}-road.webp','rb').read()).decode()
KIT={**json.load(open(HERE+'kit/parts.json')),**json.load(open(HERE+'kit/moon.json'))} # The Last Tide's parts, made in Blender by kit/parts.py and kit/moon.py
js='const KIT='+json.dumps(KIT,separators=(',',':'))+';const ART='+json.dumps(M,separators=(',',':'))+',FLOOR="data:image/jpeg;base64,'+base64.b64encode(open(HERE+'tissue.jpg','rb').read()).decode()+'",FLOOR_DEEP="data:image/jpeg;base64,'+base64.b64encode(D.getvalue()).decode()+'",FAR_PIC='+json.dumps(PIC)+';'
s=open(HERE+'src.html',encoding='utf-8').read();read=lambda f:open(HERE+'far/'+f,encoding='utf-8').read()
sixth=lambda f:open(HERE+'level6/'+f,encoding='utf-8').read().replace("if (typeof module !== 'undefined') module.exports = Level6;\n",'')
s=s.replace('/*FAR*/','/*FAR*/\n'+sixth('rules.js')+sixth('draw.js')+read('galaxy.js'))
for mark,f in [('/*FAR*/','rules.js'),('/*FAR_LEVELS*/','levels.js'),('/*FAR_MODELS*/','models.js'),('/*FAR_LOOKS*/','looks.js')]:
    assert s.count(mark)==1,mark;s=s.replace(mark,read(f))
assert '/*ART*/' in s;open(HERE+'index.html','w',encoding='utf-8',newline='\n').write(s.replace('/*ART*/',js).replace('/*SCORE*/',open(HERE+'sound/score.js',encoding='utf-8').read()));print(len(js))
