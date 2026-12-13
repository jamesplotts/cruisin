import sys, json, math, UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
import numpy as np
env = UnityPy.load(sys.argv[1])
objs = {o.path_id: o for o in env.objects}
def rd(ptr):
    try: return ptr.read()
    except Exception: return None
def trs(t):
    p=t.m_LocalPosition; q=t.m_LocalRotation; s=t.m_LocalScale
    x,y,z,w=q.x,q.y,q.z,q.w
    R=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
    M=np.eye(4); M[:3,:3]=R*np.array([s.x,s.y,s.z]); M[:3,3]=[p.x,p.y,p.z]; return M
gos={}
for o in env.objects:
    if o.type.name=='GameObject':
        g=o.read(); gos[o.path_id]=g
def comps(g):
    out={}
    for c in g.m_Component:
        ptr = c.component if hasattr(c,'component') else c[1] if isinstance(c,tuple) else c
        ob=rd(ptr)
        if ob is not None: out[type(ob).__name__]=ob
    return out
# roots: GameObjects whose Transform has no father
result={}
for pid,g in gos.items():
    cs=comps(g); t=cs.get('Transform')
    if t is None: continue
    if t.m_Father and t.m_Father.path_id: continue
    name=g.m_Name
    lamps={}
    def walk(tr, M):
        go=rd(tr.m_GameObject); c=comps(go)
        mf=c.get('MeshFilter')
        if mf and mf.m_Mesh and mf.m_Mesh.path_id:
            mesh=rd(mf.m_Mesh)
            if mesh and mesh.m_Name.startswith('Lights_') and 'LOD0' in mesh.m_Name:
                h=MeshHandler(mesh); h.process()
                v=np.array(h.m_Vertices,dtype=float).reshape(-1,3)
                v=np.c_[v,np.ones(len(v))]@M.T
                lamps.setdefault(mesh.m_Name.split('_LOD')[0],[]).append(v[:,:3])
        for ch in tr.m_Children:
            ct=rd(ch)
            if ct: walk(ct, M@trs(ct))
    walk(t, np.eye(4))   # root-local: ignore the root's own transform
    out={}
    for k,lst in lamps.items():
        P=np.vstack(lst)
        # cluster: single linkage, 0.12 m
        n=len(P); lab=-np.ones(n,int); cur=0
        for i in range(n):
            if lab[i]>=0: continue
            stack=[i]; lab[i]=cur
            while stack:
                j=stack.pop()
                d=np.linalg.norm(P-P[j],axis=1)
                for m in np.where((d<0.12)&(lab<0))[0]:
                    lab[m]=cur; stack.append(m)
            cur+=1
        cl=[]
        for c in range(cur):
            Q=P[lab==c]
            cl.append({'c':[round(float(x),3) for x in Q.mean(0)], 'min':[round(float(x),3) for x in Q.min(0)], 'max':[round(float(x),3) for x in Q.max(0)], 'n':int(len(Q))})
        out[k]=sorted(cl,key=lambda a:(a['c'][2],a['c'][0]))
    if out: result[name]=out
json.dump(result,open(sys.argv[2],'w'),indent=1)
for n,o in sorted(result.items()):
    print(n, {k:len(v) for k,v in o.items()})
