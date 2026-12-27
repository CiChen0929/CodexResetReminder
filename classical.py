"""Alarm excerpts. Pachelbel, Archiv fuer Musikwissenschaft I (1919);
Beethoven, Nohl, Neue Briefe Beethovens (1867). No samples."""
import numpy as np, wave
R=24000
pi=np.pi
rng=np.random.default_rng(73)
def start(length):
    global y
    y=np.zeros(round(length*R))
def add(s,z):
    j=round(R*s)
    if j<len(y):y[j:j+len(z)]+=z[:len(y)-j]
def note(s,m,d,v,voice='keys'):
    t=np.arange(round((d+.55)*R))/R
    f=440*2**((m-69)/12)
    p=2*pi*f*t
    off=np.exp(-np.maximum(0,t-d)*10)
    if voice=='keys':
        z=sum(w*np.sin(p*k*(1+.00005*k*k))*np.exp(-t*(1.55+.8*k)) for k,w in enumerate([0,1,.39,.22,.085,.05]))
        z=(z+.54*np.sin(p*1.0017)*np.exp(-2.4*t))*(1-np.exp(-t*230))*off
    elif voice=='lead':
        p=p+.22*np.sin(2*pi*t*5.1)*np.minimum(1,t*4)-.9*np.exp(-75*t)
        z=np.tanh(1.85*(np.sin(p)+.35*np.sin(p*2+.2)+.16*np.sin(3*p)))*(1-np.exp(-t*95))*np.exp(-.52*t)*off**3
    elif voice=='drive':
        z=np.tanh(1.65*(np.sin(p)+.58*np.sin(1.5*p)+.4*np.sin(2.007*p)))*(1-np.exp(-t*110))*np.exp(-3*t)*off**5
    else:
        z=(np.sin(p)+.25*np.sin(2*p))*(1-np.exp(-t*80))*np.exp(-1.7*t)*off**2
    add(s,v*z)
def kit(s,k,v):
    t=np.arange(int(.42*R))/R
    noise=rng.standard_normal(len(t))
    if k=='kick':z=np.sin(2*pi*(63*t-1.9*np.exp(-45*t)))*np.exp(-t*15)
    if k=='snare':z=(.34*noise+.55*np.sin(2*pi*189*t))*np.exp(-t*18)
    if k=='hat':z=np.diff(noise,prepend=0)*np.exp(-t*43)*.28
    add(s,v*z)
def finish(name):
    for delay,w in [(.061,.087),(.094,.07),(.175,.052),(.231,.045),(.32,.04)]:
        n=int(R*delay);y[n:]+=w*y[:-n].copy()
    t=np.arange(len(y))/R
    a=np.tanh(.24*y/np.std(y))
    a*=np.minimum(1,.48+t/10)*np.minimum(1,(len(y)/R-t)*2.4)
    with wave.open(name+'.wav','wb') as w:
        w.setparams((1,2,R,0,'NONE','NONE'))
        w.writeframes((a*29000).astype('<i2').tobytes())
for rock in [False,True]:
    b=60/(116 if rock else 82)
    start(32*b)
    bass=[50,45,47,42,43,38,43,45]
    first=[78,76,74,73,71,69,71,73,74,73,71,69,67,66,67,64]
    var=[62,66,69,67,66,62,66,64,62,59,62,69,67,71,69,67,66,62,64,73,74,78,81,69,71,67,69,66,62,74,74,73]
    for j in range(32):
        r=bass[j%8];s=j*b
        note(s,r-12 if rock else r,.94*b,.56,'bass')
        if rock:
            note(s,r,.36*b,.38,'drive')
            note(s+.55*b,r,.14*b,.22,'drive')
            kit(s,'kick' if j%2==0 else 'snare',.85)
            if j%4==2:kit(s+.5*b,'kick',.52)
            for h in [0,.5]:kit(s+h*b,'hat',.16 if h else .25)
        else:
            note(s,r+12,b,.21)
            note(s+b*.5,r+19,b,.18)
        if j>=8:note(s,first[(j-8)%16],b*.84,.18 if rock else .26)
        if j<16:note(s,first[j]-(12 if rock else 0),.92*b,.64,'lead' if rock else 'keys')
        else:
            for k in range(2):note(s+k*b/2,var[2*(j-16)+k]+(0 if rock else 12),b*.46,.55,'lead' if rock else 'keys')
    finish('CanonRock' if rock else 'Canon')
u=.215
phrase=[76,75,76,75,76,71,74,72,69,None,None,60,64,69,71,None,None,64,68,71,72,None,None,64,76,75,76,75,76,71,74,72,69,None,None,60,64,69,71,None,None,64,72,71,69,None,None,None,None,None]
start(len(phrase)*u+.55)
for i,m in enumerate(phrase):
    if m:note(i*u,m,u*1.8,.63 if m>=69 else .48)
for j,seq in [(8,[45,52,57]),(14,[40,52,56]),(20,[45,52,57]),(32,[45,52,57]),(38,[40,52,56]),(44,[45,52,57])]:
    for k,m in enumerate(seq):note((j+k)*u,m,u*3,.42)
finish('Elise')
