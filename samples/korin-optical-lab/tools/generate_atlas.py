"""Rebuild the bundled fictional eye atlas with Python, Pillow and NumPy."""
from pathlib import Path
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SIZE = 768
ROOT = Path(__file__).resolve().parents[1] / "Korin/Assets/Atlas"
Y, X = np.mgrid[-1:1:complex(SIZE), -1:1:complex(SIZE)]
R = np.hypot(X, Y)


def noise(rng, cells):
    grid = np.uint8(np.clip(rng.normal(128, 38, (cells, cells)), 0, 255))
    return (np.asarray(Image.fromarray(grid).resize((SIZE, SIZE), Image.Resampling.BICUBIC)).astype(float) - 128) / 38


def photograph(rgb):
    return Image.fromarray(np.uint8(np.clip(rgb, 0, 255)))


def retina(patient, eye):
    rng = np.random.default_rng(1674 + patient * 151 + eye * 31)
    dx, dy = rng.uniform(-.46, -.32), rng.uniform(-.09, .06)
    mx, my = dx + rng.uniform(.56, .66), dy + .065
    fuzz = noise(rng, 30)
    tissue = noise(rng, 8)*.47 + fuzz*.30 + noise(rng, 72)*.15 + noise(rng, 250)*.08
    grain = rng.normal(0, 1, X.shape)
    angle = np.arctan2(Y-dy, X-dx)
    dist = np.hypot(X-dx, Y-dy)
    fibers = np.sin(147*angle + 14*np.sin(3*angle) + 19*dist + 2*fuzz)*np.exp(-dist*1.9)
    macula = np.exp(-((X-mx)**2/.074 + (Y-my)**2/.080))
    fovea = np.exp(-((X-mx)**2 + (Y-my)**2)/.003)
    illum = 1.10 - .31*R**2.1 - .31*macula - .085*fovea
    disc = np.hypot((X-dx)/.119, (Y-dy)/.157) + fuzz*.032
    halo = np.exp(-disc**2*.43)
    nerve = 1/(1+np.exp(np.clip((disc-1)*14,-80,80)))
    cup = np.exp(-(((X-dx+.014)/.076)**2+((Y-dy)/.105)**2)*1.25)
    texture = tissue*11.5 + grain*1.9 + fibers*4 + noise(rng, 18)*5
    background = np.stack([198*illum + texture + halo*25 + nerve*19 + cup*7,
                           (65+rng.uniform(-4,12))*illum + texture*.87 + halo*31 + nerve*77 + cup*48,
                           28*illum + texture*.53 + halo*20 + nerve*34 + cup*57], axis=-1)
    # Tapered vascular arcades branch away from the optic nerve. Each fork inherits its tangent.
    masks = [Image.new("L",(SIZE,SIZE)) for _ in range(2)]
    draws = [ImageDraw.Draw(m) for m in masks]

    def trace(pos, heading, curvature, length, width, level, kind):
        count = max(14, int(length*72))
        step = length/count
        phase = rng.uniform(0, math.tau)
        pts = [pos]
        tangent = []
        for j in range(count):
            t = j/count
            heading += curvature*step*np.exp(-t*1.5) + .020*math.sin(phase+t*9) + rng.normal(0,.019)
            pos = pos + step*np.array([math.cos(heading), math.sin(heading)])
            pts.append(pos)
            tangent.append(heading)
        for j in range(count):
            frac = (1-j/count)**.68
            weight = width*(.18+.82*frac)
            coords = [tuple((p+1)*(SIZE-1)/2) for p in pts[j:j+2]]
            draws[kind].line(coords, fill=min(224, int(68+weight*30)), width=max(1, round(weight)))
        if level:
            for t in np.linspace(.14,.85, 4 if level>1 else 2) + rng.uniform(-.04,.04):
                j = int(count*t)
                sign = rng.choice([-1,1])
                trace(pts[j], tangent[j]+sign*rng.uniform(.32,.97), rng.uniform(-.75,.75),
                      length*rng.uniform(.30,.51)*(1-t*.37),width*rng.uniform(.31,.52),level-1,kind)

    def arcade(sign, kind):
        # Paired temporal trunks leave the disc vertically, then arch around the fovea.
        margin = .13 * kind
        pts = np.array([[dx+.009*kind,dy], [dx-.10+margin*.6,dy+sign*(.69-margin)],
                        [.17,dy+sign*(.90-margin)], [1.10,dy+sign*(.43-margin)]])
        pts[1:3] += rng.uniform(-.055,.055,(2,2))
        t=np.linspace(0,1,185)[:,None]
        center=(1-t)**3*pts[0]+3*(1-t)**2*t*pts[1]+3*(1-t)*t**2*pts[2]+t**3*pts[3]
        center[:,1]+= .014*np.sin(14*t[:,0]+kind)*np.sin(t[:,0]*np.pi)
        center[:,0]+= .012*np.sin(20*t[:,0]+sign)*np.sin(t[:,0]*np.pi)
        width=7.0 if kind==0 else 5.1
        for j in range(len(center)-1):
            w=width*(1-.93*j/(len(center)-1))**.78
            coords=[tuple((p+1)*(SIZE-1)/2) for p in center[j:j+2]]
            draws[kind].line(coords,fill=min(220,int(115+w*17)),width=max(1,round(w)))
        for j in range(10,168,16):
            delta=center[j+1]-center[j]
            a=math.atan2(delta[1],delta[0])
            outward=(j//16+kind)%3!=1
            a+=sign*(rng.uniform(.46,.85) if outward else -rng.uniform(.43,.76))
            trace(center[j],a,sign*rng.uniform(-.5,.2),rng.uniform(.22,.49) if outward else rng.uniform(.12,.30),
                  width*(1-j/200)*rng.uniform(.41,.68),2,kind)
    for sign in (-1,1):
        for kind in (0,1):
            arcade(sign,kind)
        for a,l,w,kind in [(1.84,1.22,4.5,0),(2.24,1.12,4.2,1),(2.76,.86,3.8,0),
                           (3.02,.78,2.8,1),(.69,.43,2.4,1)]:
            trace(np.array([dx+rng.uniform(-.023,.023),dy+rng.uniform(-.023,.023)]),
                  sign*(a+rng.uniform(-.095,.095)),sign*rng.uniform(-.33,.33),l,w,2,kind)
    for k,m in enumerate(masks):
        opacity = np.asarray(m.filter(ImageFilter.GaussianBlur(.58))).astype(float)/255
        shadow = np.asarray(m.filter(ImageFilter.GaussianBlur(2.4))).astype(float)/255
        background *= 1 - shadow[...,None]*.22
        color = np.array([82,19,22]) if k==0 else np.array([131,37,21])
        background = background*(1-opacity[...,None]*.86) + color*opacity[...,None]*.86
    image = photograph(background)
    return image.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if eye else image


def iris(patient,eye):
    rng=np.random.default_rng(8221+patient*91+eye*17)
    angle=np.arctan2(Y+.02,X)
    r=np.hypot(X,Y+.02)
    base=np.array([(98,117,99),(121,86,49),(93,112,131),(117,121,74)][patient%4])
    strands=np.zeros_like(r)
    for freq in (29,51,79,99,163,219,311):
        phase=rng.uniform(0,6.28)
        strands+=np.sin(angle*freq+phase+np.sin(r*11+phase)*1.9+.8*np.sin(angle*9+phase))/np.sqrt(freq/30)
    collarette=.348+.025*np.sin(11*angle)+.014*np.sin(23*angle)
    fibers=strands*11+noise(rng,98)*4+np.cos((r-collarette)*123)*3
    ir=base[None,None,:]*(.9+.22*np.exp(-((r-.4)/.12)**2))[...,None]+fibers[...,None]
    ir+=np.exp(-((r-collarette)/.030)**2)[...,None]*np.array([36,22,8])
    ir*=np.clip((.62-r)/.075,.22,1)[...,None]
    skin=noise(rng,55)*4+rng.normal(0,2,X.shape)
    sclera=np.stack([208+skin,194+skin,182+skin],axis=-1)*(1-.26*abs(X)**1.6)[...,None]
    inside=np.clip((.62-r)*180,0,1)[...,None]
    img=sclera*(1-inside)+ir*inside
    pupil=np.clip((.238-r)*200,0,1)[...,None]
    img=img*(1-pupil)+np.array([11,16,18])*pupil
    top=-.57+.55*X**2+.09*X
    bottom=.53-.42*X**2+.095*X
    lids=np.maximum(top-Y,Y-bottom)
    flesh=np.stack([158+skin,112+skin,94+skin],axis=-1)
    flesh*= (1-.26*np.exp(-((lids-.11)/.026)**2)-.43*np.exp(-(lids/.027)**2))[...,None]
    mask=np.clip(lids*180+.5,0,1)[...,None]
    img=img*(1-mask)+flesh*mask
    shine=np.exp(-(((X+.21)/.066)**2+((Y+.27)/.029)**2)**3)*.68
    shine+=np.exp(-(((X+.10)/.023)**2+((Y+.24)/.02)**2))*.6
    image=photograph(img*(1-shine[...,None])+244*shine[...,None])
    # A sparse limbal network and fine lashes give the corneal surface a surrounding scale.
    vascular=Image.new("RGBA",image.size)
    pen=ImageDraw.Draw(vascular)
    unit=lambda x: int((x+1)*SIZE/2)
    for side in (-1,1):
        for _ in range(26):
            x=side*rng.uniform(.91,1.08)
            y=rng.uniform(-.27,.28)
            pts=[(unit(x),unit(y))]
            for n in range(rng.integers(4,12)):
                x-=side*rng.uniform(.019,.036);y+=rng.normal(0,.017)
                if x*x+y*y<.63**2 or y<-.57+.55*x*x+.09*x or y>.53-.42*x*x+.095*x:break
                pts.append((unit(x),unit(y)))
            if len(pts)>1:pen.line(pts,fill=(145,52,52,59),width=1)
    for x in np.linspace(-.93,.94,102)+rng.uniform(-.007,.007,102):
        y=-.57+.55*x*x+.09*x
        bend=x*.05+rng.normal(0,.009);length=rng.uniform(.035,.095)
        pen.line([(unit(x),unit(y)),(unit(x+bend*.4),unit(y-length*.6)),(unit(x+bend),unit(y-length))],fill=(57,44,39,139),width=2)
    return Image.alpha_composite(image.convert("RGBA"),vascular).convert("RGB")

if __name__ == "__main__":
    ROOT.mkdir(parents=True,exist_ok=True)
    for p in range(16):
        for e in range(2):
            retina(p,e).save(ROOT/f"fundus-{p:02}-{e}.jpg", quality=91)
            iris(p,e).save(ROOT/f"iris-{p:02}-{e}.jpg", quality=87)
