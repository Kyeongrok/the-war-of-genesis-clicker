"""Gemini 가 그린 사울 원본 시트 → 고른 칸 시트(stand · walk · slash · hit …)와 30002_사울.obs (ed-14).

쓰기: python build.py <원본 폴더> <낼 폴더>
원본(장당 약 4MB, 모두 41MB)은 저장소에 없다 — 만든 PC 의 .playwright-mcp/saul 에 있다. 원본이 없어도 이 폴더의 시트로 obs 를 다시 만들 수 있다
(칸 240x170 · 원점 120:140 · 키 86, 아래 args 참고).
assets/custom-sprites 에 두면 릴리즈에 실리므로 여기 둔다.
"""
import sys,os,subprocess,numpy as np
from PIL import Image
from scipy import ndimage as nd
D,O=sys.argv[1:3]; CW,CH,OX,OY,H=240,170,120,140,86
def load(p,n,rows=None,join=2):
    im=Image.open(p).convert('RGB')
    if rows: im=im.crop(rows)
    a=np.array(im).astype(int); r,g,b=a[...,0],a[...,1],a[...,2]
    m=~((r>120)&(b>120)&(g<150)&(abs(r-b)<75)&(np.minimum(r,b)-g>70))
    lb,k=nd.label(nd.binary_dilation(m,iterations=join)); sz=nd.sum(m,lb,range(1,k+1)); big=sorted(np.argsort(-sz)[:n]+1,key=lambda i:np.where((lb==i).any(0))[0].mean())
    boxes=nd.find_objects(lb); out=[]
    main=[boxes[i-1] for i in big]
    for i,bx in zip(big,main):
        keep=(lb==i)
        out.append((keep&m,bx))
    return a.astype('uint8'),out,[int(sz[i-1]) for i in big]
def cells(p,n,anchor,rows=None,join=2):
    a,fr,sz=load(p,n,rows,join); foots=[np.where(m.any(1))[0].max() for m,_ in fr]; h0=foots[0]-np.where(fr[0][0].any(1))[0].min()+1
    sc=H/h0; print(os.path.basename(p),n,'scale',round(sc,3),'sizes',sz)
    res=[]
    for (m,_),ft in zip(fr,foots):
        m=nd.binary_erosion(m,iterations=1); ys,xs=np.where(m); y0,y1,x0,x1=ys.min(),ys.max()+1,xs.min(),xs.max()+1; mm=m[y0:y1,x0:x1]
        idx=nd.distance_transform_edt(~nd.binary_erosion(mm,iterations=2),return_distances=False,return_indices=True); col=a[y0:y1,x0:x1]
        edge=mm&~nd.binary_erosion(mm,iterations=2); c2=col.copy(); far=col[idx[0],idx[1]]
        pk=(col[...,0].astype(int)+col[...,2])/2-col[...,1]>45; pk&=edge&(col[...,0]>70)&(col[...,2]>70); c2[pk]=far[pk]; c2[~mm]=far[~mm]
        w,h=max(1,round((x1-x0)*sc)),max(1,round((y1-y0)*sc))
        rgb=Image.fromarray(c2).resize((w,h),Image.LANCZOS); al=Image.fromarray((mm*255).astype('uint8')).resize((w,h),Image.BOX).point(lambda v:255 if v>=118 else 0)
        hh=ft-y0
        if anchor=='head': ax=np.where(mm[:int(h0*.17)].any(0))[0].mean()
        else:
            f=np.where(mm[int(hh-h0*.07):].any(0))[0]; ax=(f.min()+f.max())/2
        cell=Image.new('RGB',(CW,CH),(255,0,255)); cell.paste(rgb,(round(OX-ax*sc),OY-h),al); res.append(cell)
    return res
def sheet(name,rows):
    n=max(map(len,rows)); o=Image.new('RGB',(CW*n,CH*len(rows)),(255,0,255))
    for y,r in enumerate(rows):
        for x,c in enumerate(r): o.paste(c,(x*CW,y*CH))
    o.save(f'{O}/{name}.png')
G=lambda i:f'{D}/g_{i}.png'
pick=lambda c,ix:[c[i-1] for i in ix]
st=Image.open(D+'/stand_tidy.png'); 
stand=[pick(cells(D+'/stand_tidy.png',4,'head',(0,r*666,1784,(r+1)*666),9),[1,2,3,2]) for r in range(3)]
wb,ws,wf=cells(G('4794df2bd1f8a29d'),8,'head'),cells(D+'/walk_side.png',8,'head'),cells(G('8aa7230caaf7df65'),8,'head')
# 뒷모습 공격은 5 · 6 · 7 번째 장의 칼과 칼집이 붙어 있어 사이에 배경 줄을 그어 가른다
im=Image.open(G('69bb8e78de85a6ec')).convert('RGB'); k=im.width/1500
for x in (950,1151): im.paste((255,0,255),(round(x*k)-4,0,round(x*k)+4,im.height))
im.save(O+'/sb_cut.png')
sb,ss,sf=cells(O+'/sb_cut.png',8,'foot'),cells(G('506348b4e2a9006f'),8,'foot'),cells(G('86a968e99299dfad'),8,'foot')
hs,hf=cells(G('2b9c0fd43eb56898'),4,'foot'),cells(G('e447366b0f42bd6f'),4,'foot')
hb=cells(G('77143202ea76ea74'),4,'foot')
# 게임에 넣을 시트 — 줄 뒷 · 옆 · 앞
sheet('stand',stand)
sheet('walk',[pick(wb,[7,3,6,5,2,8,1,8]),ws,pick(wf,[1,2,6,3,7,5,8,4])])
sheet('slash',[pick(sb,[1,2,3,4,5,5,7,8]),pick(ss,[1,4,4,4,5,5,6,8]),sf])
sheet('hit',[hb,hs,hf])
sheet('ready',[pick(sb,[1,2]),pick(ss,[1,4]),pick(sf,[1,2])])
sheet('recover',[pick(sb,[7,8]),pick(ss,[6,8]),pick(sf,[7,8])])
sheet('cast',[pick(sb,[2,3]),pick(ss,[4]),pick(sf,[2,3])])
sheet('release',[pick(sb,[4,5]),pick(ss,[5,6]),pick(sf,[5,6])])
def add(n,act,cols,extra):
    out=[]
    for r,(d,c) in enumerate(zip(('back','side','front'),cols)):
        out+=['--add',f'{O}/{n}.png|{d}:{r*CH}:{(r+1)*CH}@{act}|0|{CW}|{c}|key=ff00ff|tol=30|origin={OX}:{OY}|px={H}|{extra}']
    return out
args=add('stand',0,(4,4,4),'ticks=8')+add('walk',1,(8,8,8),'ticks=3')+add('hit',2,(4,4,4),'ticks=4')+add('ready',5,(2,2,2),'ticks=4')\
 +add('slash',8,(8,8,8),'hit=5|sound=20022@4+20026@5|ticks=4')+add('recover',24,(2,2,2),'ticks=4')+add('cast',6,(2,1,2),'ticks=6')+add('cast',7,(2,1,2),'ticks=10')+add('release',15,(2,2,2),'ticks=5')
subprocess.run([sys.executable,os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','sheet_to_obs.py'),'-','--height',str(H),'--id','30002','--name','사울','--out',O+'/30002_사울.obs','--preview',O+'/preview.png']+args,check=True)
