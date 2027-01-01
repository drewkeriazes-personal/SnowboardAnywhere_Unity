import os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, head_shape as H, hair as A, skin as K, look as L, sdf, kit_bake as T
args=sys.argv[sys.argv.index('--')+1:]; views=args[1].split(',') if len(args)>1 else ['front','quarter','side','selfie']; what=args[2] if len(args)>2 else 'hair,stache'
t=time.time(); L.clear()
lo,hi=(-.11,-.135,1.50),(.11,.13,1.85)
v,q=sdf.surface_nets(H.near(H.head,lo,hi),lo,hi,.0011,relax=2,lam=.3); f=T.triangles(q); print('head',len(v),time.time()-t)
c,r,h=K.head(v,.85 if 'bald' not in what else .5)
if 'clay' in what: c=np.tile([.45,.45,.45],(len(v),1))
L.add('head',v+T.vertex_normals(v,f)*h[:,None]*0,q,c,L.material('skin',.52,.12))
lo,hi=H.EYE-.016,H.EYE+.016
e,eq=sdf.surface_nets(H.eyes,lo,hi,.0006,relax=2)
for s in (1,-1):
    r=np.hypot(e[:,0]-H.EYE[0],e[:,2]-H.EYE[2]); fr=(e[:,1]<H.EYE[1])[:,None]
    c=np.where((r<.0024)[:,None]&fr,(.004,.004,.004),np.where((r<.0062)[:,None]&fr,np.outer(.5+.5*np.clip((.0066-r)/.003,0,1),(.085,.042,.018)),(.55,.50,.46)))
    L.add('eye',e*[s,1,1],eq if s>0 else eq[:,::-1],c,L.material('eye',.06))
if 'clay' not in what:
    png=os.path.join(os.path.dirname(args[0]),'locks.png'); A.locks_png(png); m=L.material('hair',.42,alpha=png)
    rnd=np.random.default_rng(1); near=H.near(H.head,(-.15,-.18,1.48),(.15,.18,1.92),.004)
    L.add('cap',*[x for x in (v+T.vertex_normals(v,f)*.0006,q[(A.hairline(v)[q]>.001).all(1)&(np.abs(v[q][:,:,0]).max(1)<.0795)])],A.DARK*.8,L.material('cap',.9))
    sets=[]
    if 'hair' in what: sets.append((A.scalp(v,f,rnd),4,3,0.))
    for l in A.brows(rnd): sets.append((l,2,2,0.))
    for l in A.lashes(rnd): sets.append((l,2,2,0.))
    if 'stache' in what:
        for l in A.moustache(rnd): sets.append((l,3,2,.1))
    for l,seg,col,fall in sets:
        V,N,UV,_,C,F,_=l.grow(near,seg,.0006,fall,col); print('locks',len(l.root),'quads',len(F)); L.add('locks',V,F,C*2.2,m,UV,N)
L.studio(); L.shoot(args[0],views); print('done',time.time()-t)
