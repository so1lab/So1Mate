"""Local-only hand inference. No video frames or landmarks cross stdout."""
import base64
import json
import math
import os
import sys
import threading
import time
from pathlib import Path


def send(**event):
    print(json.dumps(event, separators=(',', ':')), flush=True)


def geometry(points, width, height):
    def d(i, j):
        return math.hypot((points[i].x-points[j].x)*width,
                          (points[i].y-points[j].y)*height)
    span = (d(5, 17) + d(0, 9)) * .5
    if span < min(width, height)*.065 or d(5,17) < span*.42:
        return dict(state="none")
    def straight(t):
        return (d(t,0)>1.20*d(t-2,0) and d(t,t-2)>.30*span and
                d(t,t-3)>.91*(d(t,t-2)+d(t-2,t-3)))
    def folded(t):
        return d(t,0)<1.12*d(t-2,0)
    extended=sum(straight(t) for t in (8,12,16,20))
    def center(axis, ids):
        return sum(getattr(points[i],axis) for i in ids)/len(ids)
    # Central MCPs and wrist are less sensitive to side-on rotation than
    # thumb and pinky. Do not include any fingertip in this pointer.
    palm=(0,0,5,9,9,13,13,17)
    # Pointing is a separate channel from the pinch midpoint and palm center.
    pointing=(straight(8) and all(folded(i) for i in (12,16,20)) and d(4,8)>.55*span)
    victory=(straight(8) and straight(12) and folded(16) and folded(20) and
             d(8,12)>.43*span and d(8,12)>1.45*d(5,9) and
             max(points[8].y,points[12].y)<min(points[5].y,points[9].y) and
             all(.01<points[i].x<.99 and .01<points[i].y<.99 for i in (5,8,9,12,16,20)))
    # A loaded middle finger must be bent against the thumb. Use depth as a
    # veto when fingertips merely overlap in the camera projection.
    middle_gap=d(4,12)/span
    index_gap=d(4,8)/span
    # Reject ambiguous three-finger pinches. A grab and a flick cannot win
    # the same frame, including when the apparent hand size changes.
    index_clear=index_gap>.37 and index_gap>middle_gap+.09
    tucked=folded(16) or folded(20)
    checks=(middle_gap<.37,abs(getattr(points[4],"z",0)-getattr(points[12],"z",0))*width<.53*span,
            index_clear,d(12,0)<1.18*d(10,0),tucked)
    cocked=all(checks)
    snapped=(middle_gap>.57 and index_gap>.36 and tucked and
             d(12,0)>1.12*d(10,0) and d(12,10)>.245*span)
    # Veto poor observations on acquisition only. A partly occluded hand
    # must not drop a pet that is already being carried.
    def visible(*ids):
        return all(.008<points[i].x<.992 and .008<points[i].y<.992 for i in ids)
    def depth(i,j):
        return abs(getattr(points[i],"z",0)-getattr(points[j],"z",0))*width/span
    pinch_blocked=not visible(4,8) or (index_gap<.36 and depth(4,8)>.49)
    cocked=cocked and visible(4,8,12)
    pointing=pointing and visible(5,8)
    # Enrollment can observe a pose before the normal detector would fire.
    # Require the relevant fingertips, not the wrist or an exact pinky pose.
    flick_probe=(visible(4,8,12) and depth(4,12)<.61 and
                 index_gap>.37 and index_gap>middle_gap+.075 and
                 (checks[3] or tucked) and extended<4)
    # Independent of spread: keep the original grab/flick vetoes unchanged.
    open_palm=(extended==4 and visible(4,5,8,12,16,17,20) and index_gap>.72
               and d(4,9)>.60*span and d(4,5)>.36*span and d(8,20)>.83*span
               and d(5,17)>.55*span and not cocked)
    return dict(state="hand",openPalm=open_palm,_checks=checks,x=1-center("x",(4,8)),y=center("y",(4,8)),
                flickProbe=flick_probe,
                pinchBlocked=pinch_blocked,
                middlePose=all(checks[1:]) and visible(4,8,12),
                mx=1-points[12].x,my=points[12].y,middleGap=middle_gap,cocked=cocked,
                fired=snapped,ambiguous=index_gap<.31 and middle_gap<=index_gap+.065,
                fx=1-points[8].x,fy=points[8].y,pointing=pointing,victory=victory,
                px=1-center("x",palm),py=center("y",palm),
                gap=index_gap,spread=extended==4 and index_gap>.68)


class PalmOwner:
    """Follow the elected palm, independent of detector order and finger pose."""
    def __init__(self):
        self.last=None
        self.since=self.seen=-10.
        self.locked=False
        self.multi_until=-10.

    def choose(self,result,width,height,now):
        hands=result.hand_landmarks
        if len(hands)>1:
            self.multi_until=now+.72
        if now-self.seen>(.78 if self.locked else .18):
            self.locked=False
            self.last=None
        candidates=[]
        for i,pts in enumerate(hands):
            event=geometry(pts,width,height)
            if event['state']!='hand':
                continue
            labels=result.handedness[i] if i<len(result.handedness) else []
            side=labels[0].category_name if labels and labels[0].score>=.78 else None
            # Wrist and knuckles move much less than fingertips during a flick.
            base=tuple((pts[j].x*width,pts[j].y*height) for j in (0,5,9,13,17))
            candidates.append((pts,event,side,base))

        def match(c):
            if self.last is None:
                return float('inf')
            side,base=self.last
            if side and c[2] and side!=c[2]:
                return float('inf')
            return sum(math.dist(p,q) for p,q in zip(base,c[3]))/5/width

        def wait(message):
            return None,dict(state='none',selectionHint=message)

        if self.locked:
            ranked=sorted((match(c),i) for i,c in enumerate(candidates))
            limit=min(.24,.12+max(0,now-self.seen)*.64)
            if not ranked or ranked[0][0]>limit or (len(ranked)>1 and ranked[1][0]-ranked[0][0]<.042):
                return wait('等待刚才那只手，收手片刻后可重新张掌')
            chosen=candidates[ranked[0][1]]
        else:
            palms=[c for c in candidates if c[1]['openPalm']]
            if len(palms)==1:
                chosen=palms[0]
                if match(chosen)>.10:
                    self.since=now
                self.locked=now-self.since>=.30
            else:
                self.last=None
                if now<self.multi_until and hands:
                    return wait('请只张开一只手的五指，另一只手放松')
                if not candidates:
                    return None,dict(state='none')
                return candidates[0][:2]
        self.last=(chosen[2] or (self.last[0] if self.last else None),chosen[3])
        self.seen=now
        return chosen[:2]


reset_owner=threading.Event()
preview=False
overlay={}
imitating=False
title="So1Mate  |  Hand Camera"


def watch():
    global preview,overlay,imitating
    try:
        for line in sys.stdin.buffer:
            msg=line.strip().lstrip(b'\xef\xbb\xbf')
            if msg==b'release-hand':
                reset_owner.set()
            elif msg==b'imitate':
                imitating=True
                preview=True
            elif msg==b'gestures':
                imitating=False
            elif msg==b'show':
                preview=True
            elif msg==b'hide':
                preview=False
            elif msg.startswith(b'frame '):
                try:
                    overlay=json.loads(base64.b64decode(msg[6:]))
                except (ValueError,TypeError):
                    pass
    finally:
        os._exit(0)


def place_preview():
    # Match the explicitly requested Windows virtual desktop during a directed launch.
    target=os.environ.get('SO1MATE_HAND_DESKTOP')
    if not target:
        return
    import ctypes as ct
    import uuid
    def guid(value):
        return ct.create_string_buffer(uuid.UUID(value).bytes_le)
    hwnd=ct.windll.user32.FindWindowW
    hwnd.restype=ct.c_void_p
    window=hwnd(None,title)
    pid=ct.c_ulong()
    ct.windll.user32.GetWindowThreadProcessId(ct.c_void_p(window),ct.byref(pid))
    if pid.value!=os.getpid():
        return
    ole=ct.windll.ole32
    init=ole.CoInitialize(None)
    obj=ct.c_void_p()
    try:
        if ole.CoCreateInstance(guid('AA509086-5CA9-4C25-8F95-589D3C07B48A'),None,1,
                                guid('A5CD92FF-29BE-454C-8D04-D82879FB3F1B'),ct.byref(obj))!=0:
            return
        table=ct.cast(obj,ct.POINTER(ct.POINTER(ct.c_void_p))).contents
        try:
            move=ct.WINFUNCTYPE(ct.c_long,ct.c_void_p,ct.c_void_p,ct.c_void_p)(table[5])
            for _ in range(6):
                if move(obj,window,guid(target))==0:
                    break
                time.sleep(.03)
        finally:
            ct.WINFUNCTYPE(ct.c_ulong,ct.c_void_p)(table[2])(obj)
    finally:
        if init>=0:
            ole.CoUninitialize()


def upper_body(points,w,h):
    # All vectors are in the mirrored preview, positive Y up. Send no face image.
    result=dict(state='none',mirror=True)
    if not points:
        return result
    def p(i):
        a=points[i]
        return ((1-a.x)*w,(1-a.y)*h)
    def good(*ids):
        return all(points[i].visibility>=.57 and -.05<points[i].x<1.05
                   and -.08<points[i].y<1.08 for i in ids)
    def delta(i,j):
        a,b=p(i),p(j)
        return b[0]-a[0],b[1]-a[1]
    if good(2,5,0):
        dx,dy=delta(2,5)
        if abs(dx)>w*.025:
            result.update(headOK=True,roll=max(-32,min(32,math.degrees(math.atan(dy/dx)))))
    if not good(11,12):
        return result
    span=math.hypot(*delta(11,12))
    if span<w*.105:
        return result
    for shoulder in (11,12):
        elbow,wrist=shoulder+2,shoulder+4
        if not good(wrist):
            continue
        side=-1 if p(shoulder)[0]<p(23-shoulder)[0] else 1
        dx,dy=delta(shoulder,wrist)
        if good(elbow):
            ux,uy=delta(shoulder,elbow)
            fx,fy=delta(elbow,wrist)
            if min(math.hypot(ux,uy),math.hypot(fx,fy))<span*.10:
                continue
        elif dy>-.65*span:
            # At a desk the elbow can be below the camera crop.
            ux,uy=side*span*.34,-span*.32
            fx,fy=dx-ux,dy-uy
        else:
            continue
        if math.hypot(dx,dy)>2.55*span:
            continue
        prefix='l' if side<0 else 'r'
        def angle(x,y):
            return math.degrees(math.atan2(y,x*side))
        # Shoulder-centred targets in units of shoulder width. Do not discard
        # low wrists: forearms often fold inward below the shoulder line.
        mid=(p(11)[0]+p(12)[0])*.5
        index=wrist+4
        tip=(p(index)[0]-mid)*side/span if good(index) else (p(wrist)[0]-mid)*side/span
        result[prefix+'Reach']=[(p(wrist)[0]-mid)*side/span,dy/span,ux*side/span,uy/span,tip]
        result[prefix+'Arm']=True
        result[prefix+'Upper']=max(-73,min(74,angle(ux,uy)))
        result[prefix+'Lower']=max(-86,min(143,angle(fx,fy)))
    return result


def finger_shape(points):
    # Measure flexion along each chain in metric hand coordinates.
    def sub(a,b):
        return (points[a].x-points[b].x,points[a].y-points[b].y,points[a].z-points[b].z)
    def angle(a,b,c):
        u,v=sub(b,a),sub(c,b)
        cos=sum(x*y for x,y in zip(u,v))/max(1e-10,math.hypot(*u)*math.hypot(*v))
        return math.degrees(math.acos(max(-1,min(1,cos))))
    def unit(x):
        return max(0.,min(1.,x))
    span=math.hypot(*sub(5,17))
    thumb=unit((angle(1,2,3)+angle(2,3,4)-15)/83)
    thumb=max(thumb,unit((.98-math.hypot(*sub(4,13))/max(span,.0001))/.66))
    values=[thumb]
    for j in (5,9,13,17):
        bend=angle(0,j,j+1)+angle(j,j+1,j+2)+angle(j+1,j+2,j+3)
        values.append(unit((bend-29)/138))
    # Separate index/middle fingers for V, independent from curl.
    values.append(unit((math.hypot(*sub(8,12))/max(span,.0001)-.31)/.47))
    return values


def match_hands(event,pose,hands,w,h):
    if not pose or not hands.hand_landmarks:
        return []
    # Match wrist positions to shoulders via pose, even across the centre.
    pairs=[]
    for shoulder in (11,12):
        key='l' if pose[shoulder].x>pose[23-shoulder].x else 'r'
        if not event.get(key+'Arm'):
            continue
        target=pose[shoulder+4]
        for j,pts in enumerate(hands.hand_landmarks):
            distance=math.hypot((pts[0].x-target.x)*w,(pts[0].y-target.y)*h)
            span=math.hypot((pts[0].x-pts[9].x)*w,(pts[0].y-pts[9].y)*h)
            # A single unambiguous raised hand permits more pose-wrist drift.
            single=len(hands.hand_landmarks)==1 and bool(event.get('lArm'))!=bool(event.get('rArm'))
            radius=max(64,min(100,span*1.55)) if single else max(38,min(100,span*.95))
            if span>18 and distance<radius:
                pairs.append((distance,key,j))
    used=set()
    for _,key,j in sorted(pairs):
        if j in used or key+'Digits' in event:
            continue
        pts=hands.hand_landmarks[j]
        if j>=len(hands.hand_world_landmarks) or not all(-.04<p.x<1.04 and -.04<p.y<1.04 for p in pts):
            continue
        values=finger_shape(hands.hand_world_landmarks[j])
        dx=(pts[0].x-pts[9].x)*w
        dy=(pts[0].y-pts[9].y)*h
        values.append(math.degrees(math.atan2(dy,dx)))
        event[key+'Digits']=values
        used.add(j)
    return [hands.hand_landmarks[j] for j in used]


class MirrorTorso:
    """Session-local neutral pose, using only landmarks already in the preview."""
    def __init__(self):
        self.base={}
        self.width=0

    def sample(self,key,values):
        n,avg=self.base.get(key,(0,values))
        if n<6:
            avg=[a+(v-a)/(n+1) for a,v in zip(avg,values)]
            self.base[key]=(n+1,avg)
            return None
        return [v-a for v,a in zip(values,avg)]

    def update(self,e,pts,w,h):
        if not pts:
            return
        def xy(i):
            return (1-pts[i].x)*w,pts[i].y*h
        def visible(*ids):
            return all(pts[i].visibility>=.54 and -.04<pts[i].x<1.04 and -.05<pts[i].y<1.05 for i in ids)
        def limit(x,cap,dead=0):
            return math.copysign(min(cap,max(0,abs(x)-dead)),x)
        if e.get('headOK') and visible(7,8):
            ax,ay=xy(7)
            bx,by=xy(8)
            nx,ny=xy(0)
            width=math.hypot(bx-ax,by-ay)
            if width>w*.055:
                angle=math.radians(e['roll'])
                x,y=(nx-(ax+bx)/2)/width,(ny-(ay+by)/2)/width
                head=self.sample('face',[x*math.cos(angle)-y*math.sin(angle),y*math.cos(angle)+x*math.sin(angle)])
                if head is not None:
                    e.update(faceAxes=True,faceYaw=limit(head[0]*88,37,2),facePitch=limit(head[1]*102,24,2))
                else:
                    e['centering']=True
        if not visible(11,12):
            return
        i,j=sorted((11,12),key=lambda k:xy(k)[0])
        x,y=xy(i)
        a,b=xy(j)
        span=math.hypot(a-x,b-y)
        if a-x<w*.105:
            return
        if self.width and span<self.width*.53:
            for key in ('l','r'):
                e.pop(key+'Arm',None)
                e.pop(key+'Reach',None)
            return
        self.width=span if not self.width else .94*self.width+.06*span
        turn=math.degrees(math.atan2((pts[j].z-pts[i].z)*w,span))
        body=self.sample('body',[(a+x)/2,span,math.degrees(math.atan2(y-b,a-x)),turn])
        if body is None:
            e['centering']=True
            return
        size=self.base['body'][1][1]
        tilt=body[2]-.45*math.degrees(math.atan2(body[0],size))
        e.update(bodyOK=True,bodyRoll=limit(tilt,21,1.6),bodyYaw=limit(body[3]*.78,26,3),
                 bodyPitch=limit(72*body[1]/size,16,2.5))

class Mirror:
    def __init__(self,cv):
        from PIL import ImageFont
        self.cv=cv
        path=Path(os.environ['WINDIR'])/'Fonts'/'msyh.ttc'
        self.font=ImageFont.truetype(str(path),17)
        self.small=ImageFont.truetype(str(path),14)
        self.open=False
        self.draw_time=0
        self.last_points=None
        self.last_rect=None
        self.panel_key=None

    def close(self):
        if self.open:
            self.open=False
            try:
                self.cv.destroyWindow(title)
                self.cv.waitKey(1)
            except self.cv.error:
                pass

    def draw(self,frame,points,event,checks,pose=None,tracked=()):
        from PIL import Image,ImageDraw
        import numpy as np
        global preview
        cv=self.cv
        if self.open and cv.getWindowProperty(title,cv.WND_PROP_VISIBLE)<1:
            preview=False
            self.close()
            return
        if not self.open:
            cv.namedWindow(title,cv.WINDOW_NORMAL|cv.WINDOW_KEEPRATIO)
            self.open=True
            cv.resizeWindow(title,512,480)
            cv.moveWindow(title,36,80)
            place_preview()
            cv.setWindowProperty(title,cv.WND_PROP_TOPMOST,1)
        view=cv.resize(cv.flip(frame,1),(640,480))
        info=overlay
        now=time.monotonic()
        dt=now-self.draw_time
        self.draw_time=now
        # Filter the visual overlay only. Raw fingertip samples drive the latch.
        def smooth(prev,raw):
            if prev is None or dt>.15:
                return raw
            delta=raw-prev
            dist=np.max(np.abs(delta),axis=-1,keepdims=True)
            rate=11+np.minimum(dist*dist*.48,120)
            return prev+delta*(1-np.exp(-rate*dt))
        if points:
            raw=np.array([((1-p.x)*639,p.y*479) for p in points])
            self.last_points=smooth(self.last_points,raw)
            pixels=np.rint(self.last_points).astype(int)
        else:
            self.last_points=None
        def dot(i):
            return tuple(pixels[i])
        if pose:
            for i,j in ((2,5),(7,0),(8,0),(11,12),(11,13),(13,15),(12,14),(14,16)):
                if min(pose[i].visibility,pose[j].visibility)<.57:
                    continue
                def px(k):
                    return round((1-pose[k].x)*639),round(pose[k].y*479)
                cv.line(view,px(i),px(j),(175,244,108),3,cv.LINE_AA)
                for k in (i,j):
                    cv.circle(view,px(k),5,(66,195,254),-1,cv.LINE_AA)
        for fingers in tracked:
            def pixel(i):
                return round((1-fingers[i].x)*639),round(fingers[i].y*479)
            for base in (1,5,9,13,17):
                for j in range(base,base+4):
                    cv.line(view,pixel(j-1 if j>base else 0),pixel(j),(246,211,104),2,cv.LINE_AA)
                    cv.circle(view,pixel(j),3,(255,249,227),-1,cv.LINE_AA)
        if not event.get('mirror') and info.get("awake") and not info.get("learning"):
            x,y=info['x']*640,info['y']*480
            raw=np.array([x-max(5,info['rx']*640),y-max(5,info['ry']*480),
                          x+max(5,info['rx']*640),info['end']*480])
            self.last_rect=smooth(self.last_rect,raw)
            a,b,c,d=np.rint(self.last_rect*16).astype(int)
            cv.rectangle(view,(a,b),(c,d),(255,174,215),2,cv.LINE_AA,4)
        else:
            self.last_rect=None
        if points:
            for chain in ((0,1,2,3,4),(0,5,6,7,8),(5,9,10,11,12),(9,13,14,15,16),(13,17,18,19,20),(17,0)):
                for a,b in zip(chain,chain[1:]):
                    cv.line(view,dot(a),dot(b),(173,248,98),2,cv.LINE_AA)
            for i in range(21):
                color={4:(45,193,255),12:(255,91,212),8:(88,255,114)}.get(i,(255,255,255))
                radius=7 if i in (4,8,12) else 3
                cv.circle(view,dot(i),radius+1,(45,31,22),-1,cv.LINE_AA)
                cv.circle(view,dot(i),radius,color,-1,cv.LINE_AA)
        if points and info.get('cursor') and info.get('awake') and not event.get('mirror') and not info.get('learning'):
            center=(round(info['cursorX']*640),round(info['cursorY']*480))
            cv.circle(view,center,13,(40,55,72),4,cv.LINE_AA)
            ring=(43,199,255) if info.get('locked') else (255,110,202) if info.get('loading') else (77,125,255) if info.get('gripReady') else (245,218,82)
            cv.circle(view,center,13,ring,2,cv.LINE_AA)
        if event.get('mirror'):
            hint='正对镜头稍停' if event.get('centering') else '双肩和双手保持入镜 · 试试侧倾、合掌或向上举手'
        elif info.get("learning"):
            hint=info.get('hint','')
        elif event.get('selectionHint'):
            hint=event['selectionHint']
        elif not points:
            hint='没有看到手，请把整只手放在镜头里'
        elif not checks:
            hint='手太小或侧得太多，靠近一点，掌心朝向镜头'
        elif not info.get('awake'):
            hint='一只手张开五指，掌心朝向镜头，保持约 0.35 秒'
        else:
            # Only the host knows which intent actually won arbitration.
            hint=info.get('hint') or '粉框是角色位置  ·  食指捏合抓取，中指抵住拇指再弹开'
        status=info.get('status','正在同步桌伴状态…')
        if self.panel_key!=(status,hint):
            panel=Image.new('RGB',(640,120),'#152639')
            pen=ImageDraw.Draw(panel)
            pen.text((14,7),status,font=self.font,fill='#ffffff')
            pen.text((14,35),hint,font=self.font,fill='#94efd1')
            if event.get('mirror'):
                pen.text((14,64),'镜像模仿   ·   抓取与弹指已暂停',font=self.small,fill='#ffc12d')
            target='无需对准角色' if info.get('learning') else '□ 角色范围'
            for x,color,label in () if event.get("mirror") else ((14,'#ffc12d','● 拇指'),(100,'#d45bff','● 中指'),(187,'#58ff72','● 食指'),(275,'#ffbcde',target)):
                pen.text((x,64),label,font=self.small,fill=color)
            pen.text((434,64),'镜像预览   ·   Esc 关闭预览',font=self.small,fill='#c5d5ec')
            pen.rounded_rectangle((14,94,626,102),4,fill='#394f67')
            self.panel_pixels=cv.cvtColor(np.asarray(panel),cv.COLOR_RGB2BGR)
            self.panel_key=(status,hint)
        n=int(612*info.get('charge',0))
        display=np.vstack((view,self.panel_pixels))
        if n>0:
            cv.line(display,(15,578),(14+n,578),(82,207,255) if n>=612 else (77,125,255) if info.get('gripReady') else (255,154,214),7,cv.LINE_AA)
        cv.imshow(title,display)
        if cv.waitKey(1)==27:
            preview=False
            self.close()


def main():
    global preview,imitating
    mirror=None
    pose_detector=digits_detector=torso=None
    preview_error=False
    import cv2
    from cv2_enumerate_cameras import enumerate_cameras
    if sys.argv[1]=="check-gpu":
        import numpy as np
        from gpu_tracker import Tracker
        probe=Tracker(Path(sys.executable if getattr(sys,"frozen",False) else __file__).parent)
        for kind,size in [('palm_scores',192),('hand',224),('pose',256)]:
            probe.run(kind,np.zeros((1,3,size,size),dtype=np.float32))
        send(state="verified",backend=probe.status(True))
        return
    cams=list(enumerate_cameras(cv2.CAP_DSHOW))
    if sys.argv[1]=="list":
        send(state="devices",devices=[c.name for c in cams])
        return
    threading.Thread(target=watch,daemon=True).start()
    name=base64.b64decode(sys.argv[1]).decode()
    selected=[c for c in cams if c.name==name]
    if len(selected)!=1:
        send(state="missing")
        return
    os.environ["MPLBACKEND"]="Agg"
    import mediapipe as mp
    from mediapipe.tasks.python import vision, BaseOptions
    path=Path(sys.executable if getattr(sys,"frozen",False) else __file__).parent
    tracker=None
    requested=os.environ.get("SO1MATE_HAND_BACKEND")=="gpu"
    if requested:
        try:
            from gpu_tracker import Tracker
            tracker=Tracker(path)
        except Exception:
            tracker=None
    options=vision.HandLandmarkerOptions(
        base_options=BaseOptions(model_asset_buffer=(path/"hand_landmarker.task").read_bytes()),
        running_mode=vision.RunningMode.VIDEO,num_hands=2,
        min_hand_detection_confidence=.65,min_hand_presence_confidence=.60,
        min_tracking_confidence=.55)
    with vision.HandLandmarker.create_from_options(options) as detector:
        cap=cv2.VideoCapture(selected[0].index,cv2.CAP_DSHOW)
        try:
            if not cap.isOpened():
                send(state="blocked")
                return
            cap.set(cv2.CAP_PROP_FRAME_WIDTH,640)
            cap.set(cv2.CAP_PROP_FRAME_HEIGHT,480)
            last=0
            owner=PalmOwner()
            mode=False
            while True:
                start=time.monotonic()
                ok,frame=cap.read()
                if not ok:
                    send(state="blocked")
                    return
                stamp=max(last+1,int(time.monotonic()*1000))
                last=stamp
                image=mp.Image(image_format=mp.ImageFormat.SRGB,data=cv2.cvtColor(frame,cv2.COLOR_BGR2RGB))
                tracked=[]
                pose=points=checks=None
                if mode!=imitating:
                    mode=imitating
                    if tracker:
                        tracker.reset()
                if mode:
                    try:
                        if pose_detector is None:
                            opts=vision.PoseLandmarkerOptions(
                                base_options=BaseOptions(model_asset_buffer=(path/'pose_landmarker_lite.task').read_bytes()),
                                running_mode=vision.RunningMode.VIDEO,num_poses=1)
                            pose_detector=vision.PoseLandmarker.create_from_options(opts)
                        if digits_detector is None:
                            digits_detector=vision.HandLandmarker.create_from_options(vision.HandLandmarkerOptions(
                                base_options=BaseOptions(model_asset_buffer=(path/'hand_landmarker.task').read_bytes()),
                                running_mode=vision.RunningMode.VIDEO,num_hands=2,
                                min_hand_detection_confidence=.55,min_hand_presence_confidence=.5))
                        if tracker:
                            pose=tracker.pose(pose_detector,image,stamp)
                        else:
                            body=pose_detector.detect_for_video(image,stamp)
                            pose=body.pose_landmarks[0] if body.pose_landmarks else None
                        event=upper_body(pose,image.width,image.height)
                        if torso is None:
                            torso=MirrorTorso()
                        torso.update(event,pose,image.width,image.height)
                        if event.get('lArm') or event.get('rArm'):
                            hands=tracker.hands(digits_detector,image,stamp,.50) if tracker else digits_detector.detect_for_video(image,stamp)
                            tracked=match_hands(event,pose,hands,image.width,image.height)
                    except Exception:
                        imitating=False
                        event=dict(state='none',mirrorError=True)
                else:
                    if digits_detector is not None:
                        digits_detector.close()
                        digits_detector=None
                    if pose_detector is not None:
                        torso=None
                        pose_detector.close()
                        pose_detector=None
                    result=tracker.hands(detector,image,stamp,.60) if tracker else detector.detect_for_video(image,stamp)
                    if reset_owner.is_set():
                        reset_owner.clear()
                        owner=PalmOwner()
                    points,event=owner.choose(result,image.width,image.height,start)
                    checks=event.pop('_checks',None)
                if preview:
                    try:
                        if mirror is None:
                            mirror=Mirror(cv2)
                        mirror.draw(frame,points,event,checks,pose,tracked)
                        preview_error=False
                    except Exception:
                        preview=False
                        preview_error=True
                        if os.environ.get("SO1MATE_HAND_DIAGNOSTICS")=="1":
                            import traceback
                            traceback.print_exc()
                if not preview and mirror:
                    mirror.close()
                if not preview:
                    imitating=False
                backend=tracker.status(mode) if tracker else "cpu"
                send(**event,preview=bool(mirror and mirror.open),previewError=preview_error,backend=backend)
                time.sleep(max(0,1/30-(time.monotonic()-start)))
        finally:
            cap.release()


if __name__=='__main__':
    try:
        main()
    except Exception as exc:
        send(state="error",reason=type(exc).__name__)
        if os.environ.get("SO1MATE_HAND_DIAGNOSTICS")=="1":
            raise
