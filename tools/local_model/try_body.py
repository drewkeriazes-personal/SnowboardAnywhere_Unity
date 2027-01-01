import os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, head_shape as H
import body_pose as B, flesh as F, skin as K, look as L, sdf, kit_bake as T, cloth_cut as C, drape as D
args=sys.argv[sys.argv.index('--')+1:]; pose=B.SCENES[args[1]]()
t=time.time(); L.clear(); sk=L.material('s',.5,.1)
v,q,w=C.manikin_mesh(); L.add('m',D.moved(v,w,pose.skins()),q,(.25,.3,.35),L.material('c',.8))
lo,hi=(-.11,-.135,1.44),(.11,.13,1.85); v,q=sdf.surface_nets(H.near(H.head,lo,hi),lo,hi,.003); c,_,_=K.head(v); L.add('h',pose.carry('Head',v),q,c,sk)
for s in ('Left','Right'):
    f=F.arm(pose,s); pts=np.array([pose.P[n] for n in pose.P if n.startswith(s) and ('Hand' in n or 'Fore' in n or n[-1] in '1234')]+[pose.P[s+'Arm']]); lo,hi=pts.min(0)-.06,pts.max(0)+.06
    v,q=sdf.surface_nets(H.near(f,lo,hi),lo,hi,.0016,relax=2); c,_,_=F.paint(pose,s)(v); L.add(s,v,q,c,sk); print(s,len(v),time.time()-t)
L.studio()
h=pose.P['LeftHand']; g=pose.P['RightHand']
L.shoot(args[0]+'.a.png',[(0,4,2.6),(-50,12,2.6),(90,5,2.6)],at=(0,-.15,1.15),high=1.5)
L.shoot(args[0]+'.b.png',[(25,15,.8),(-70,10,.8)],at=tuple(h),high=.28)
L.shoot(args[0]+'.c.png',[(-25,25,.8),(70,10,.8)],at=tuple(g),high=.28)
from PIL_free import join
