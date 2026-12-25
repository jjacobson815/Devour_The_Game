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
im=np.asarray(Image.open(R+'tier1/terrain/trabecular_iridescent_albedo.png').convert('RGB').filter(ImageFilter.GaussianBlur(1.2)),float)/255
g=im.mean(2,keepdims=True);lo,hi=np.array([.40,.165,.285]),np.array([.66,.32,.46]);f=(lo+(hi-lo)*np.clip(g*1.35,0,1)**.8)*.76+(.30+.42*im)*.24
B=io.BytesIO();Image.fromarray((np.clip(f,0,1)*255).astype('uint8')).save(B,'JPEG',quality=74)
js='const ART='+json.dumps(M,separators=(',',':'))+',FLOOR="data:image/jpeg;base64,'+base64.b64encode(B.getvalue()).decode()+'";'
s=open(HERE+'src.html',encoding='utf-8').read();assert '/*ART*/' in s;open(HERE+'index.html','w',encoding='utf-8',newline='\n').write(s.replace('/*ART*/',js));print(len(js))
