"""Build GTA GFx art packs and matching previews from Kenney CC0 PNGs.

No game assets are read. Runtime packs contain only bounded coloured rectangles.
Python/Pillow are build tools; neither is needed by the installer.
"""
from __future__ import annotations
import argparse, collections, hashlib, io, json, struct, zipfile
from pathlib import Path
from PIL import Image

ROOT=Path(__file__).resolve().parent
NUMBERS=list(range(4,40))+[58,59]
KEYS={4:'arrow_up',5:'arrow_down',6:'arrow_left',7:'arrow_right',8:'arrows_all',9:'arrows_all',10:'arrows_vertical',11:'arrows_horizontal',
12:'w',13:'s',14:'a',15:'d',16:'f',17:'wasd',18:'ws',19:'ad',20:'wasd',21:'i',22:'k',23:'j',24:'l',25:'h',26:'ijkl',27:'ik',28:'jl',29:'ijkl',
30:'enter',31:'backspace',32:'x',33:'y',34:'q',35:'z',36:'e',37:'c',38:'escape',39:'tab',58:'wasd',59:'ijkl'}
PACKS=[('xbox-white','Xbox','White'),('xbox-outline','Xbox','Outline'),('xbox-color','Xbox','Color'),('xbox-ring','Xbox','Color ring'),
('ps-white','PlayStation','White'),('ps-outline','PlayStation','Outline'),('ps-color','PlayStation','PS color'),('ps-classic','PlayStation','Classic'),
('switch-solid','Switch','Solid'),('switch-outline','Switch','Outline'),('keyboard-white','Keyboard','Kenney')]

def collect(gamepad:Path,keyboard:Path):
    dest=ROOT/'assets'/'kenney-input-prompts.zip';dest.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(dest,'w',zipfile.ZIP_DEFLATED) as out:
        for path,group in ((gamepad,'pad'),(keyboard,'key')):
            with zipfile.ZipFile(path) as src:
                for name in src.namelist():
                    # The reference ZIP also contains EA PS4 art; exclude it.
                    if '/' not in name and name.endswith('.png') and name.startswith(('xbox_','playstation','switch_','keyboard_','mouse_')):
                        out.writestr(group+'/'+name,src.read(name))
    return dest

def crop(image):
    image=image.convert('RGBA');box=image.getchannel('A').getbbox()
    return image.crop(box) if box else image

def fit(image,size=64,pad=None):
    if pad is None:pad=max(2,round(size*2/64))
    image=crop(image);image.thumbnail((size-pad*2,size-pad*2),Image.Resampling.LANCZOS)
    out=Image.new('RGBA',(size,size));out.alpha_composite(image,((size-image.width)//2,(size-image.height)//2));return out

def icon(src,pack,n,size=64):
    family,variant=pack.split('-',1);prefix='playstation' if family=='ps' else family
    outline=variant in ('outline','ring');suffix='_outline' if outline else ''
    def get(name):return crop(Image.open(io.BytesIO(src.read(name))))
    if family=='keyboard':
        key=KEYS[n];name='key/keyboard_'+key+'.png'
        if name in src.namelist():return fit(get(name),size)
        # Multi-key stick direction prompts: real I/J/K/L or W/A/S/D, not arrows.
        letters=list(key);canvas=Image.new('RGBA',(size*2,size*2))
        for i,k in enumerate(letters):
            im=fit(get('key/keyboard_'+k+'.png'),size);canvas.alpha_composite(im,((i%2)*size,(i//2)*size))
        return fit(canvas,size)
    if 4<=n<=11:
        tail={4:'up',5:'down',6:'left',7:'right',8:'all',9:'all',10:'vertical',11:'horizontal'}[n]
        name=f'{prefix}_dpad_{tail}'+(suffix if tail not in ('all',) else '')+'.png'
    elif 12<=n<=29 or n in (58,59):
        side='l' if 12<=n<=20 or n==58 else 'r'
        tail={12:'up',13:'down',14:'left',15:'right',16:'press',17:'',18:'vertical',19:'horizontal',20:'',21:'up',22:'down',23:'left',24:'right',25:'press',26:'',27:'vertical',28:'horizontal',29:'',58:'',59:''}[n]
        name=f'{prefix}_stick_{side}'+('_'+tail if tail else '')+'.png'
    else:
        if family=='xbox':
            letter={30:'a',31:'b',32:'x',33:'y'}.get(n)
            name=f'xbox_button_{"color_" if variant in ("color","ring") else ""}{letter}{suffix}.png' if letter else {34:'xbox_lb',35:'xbox_lt',36:'xbox_rb',37:'xbox_rt',38:'xbox_button_menu',39:'xbox_button_view'}[n]+suffix+'.png'
        elif family=='ps':
            letter={30:'cross',31:'circle',32:'square',33:'triangle'}.get(n)
            if variant=='classic' and letter:
                im=fit(get(f'pad/playstation_button_color_{letter}.png'),size)
                sym={30:(104,168,255),31:(245,104,104),32:(245,136,212),33:(72,228,176)}[n]
                bg=Image.new('RGBA',(size,size),(0,0,0,0))
                bpx=bg.load();ipx=im.load();cx=cy=(size-1)/2;r2=(size*0.34)**2
                for y in range(size):
                    for x in range(size):
                        if (x-cx)**2+(y-cy)**2<=r2:bpx[x,y]=(*sym,255)
                        a=ipx[x,y][3]
                        if a>=16:ipx[x,y]=(44,44,50,a)
                bg.alpha_composite(im)
                return bg
            name=f'playstation_button_{"color_" if variant=="color" else ""}{letter}{suffix}.png' if letter else {34:'playstation_trigger_l1',35:'playstation_trigger_l2',36:'playstation_trigger_r1',37:'playstation_trigger_r2',38:'playstation4_button_options',39:'playstation4_touchpad'}[n]+suffix+'.png'
        else:
            name={30:'switch_button_b',31:'switch_button_a',32:'switch_button_y',33:'switch_button_x',34:'switch_button_l',35:'switch_button_zl',36:'switch_button_r',37:'switch_button_zr',38:'switch_button_plus',39:'switch_button_minus'}[n]+suffix+'.png'
    pad=max(2,round(size*11/64)) if n in (35,37) else max(2,round(size*9.5/64)) if n in (34,36) else None
    return fit(get('pad/'+name),size,pad)

def rectangles(image):
    pix=list(image.get_flattened_data());opaque=[p for p in pix if p[3]>=128]
    hist=collections.Counter(tuple((v//32)*32 for v in p[:3]) for p in opaque)
    # Two fills fit every supported icon sprite, including the two-shape ones.
    colors=[rgb for rgb,_ in hist.most_common(2)]
    if len(colors)==1:colors.append((0,0,0) if sum(colors[0])>380 else (255,255,255))
    colors=[tuple(min(255,v+15) for v in rgb) for rgb in colors]
    colors=[(255,255,255) if min(c)>220 else (0,0,0) if max(c)<35 else c for c in colors]
    indices=[-1 if p[3]<128 else min(range(2),key=lambda j:sum((p[k]-colors[j][k])**2 for k in range(3))) for p in pix]
    result=[];rendered=Image.new('RGBA',image.size);rp=rendered.load()
    for layer,color in enumerate(colors):
        done=[];active={}
        for y in range(64):
            spans=[];x=0
            while x<64:
                if indices[y*64+x]!=layer:x+=1;continue
                left=x
                while x<64 and indices[y*64+x]==layer:rp[x,y]=(*color,255);x+=1
                spans.append((left,x))
            current={}
            for span in spans:current[span]=active.pop(span,(span[0],y,span[1],y))[0:3]+(y+1,)
            done.extend(active.values());active=current
        done.extend(active.values());result.append(((*color,255),[(l*20,t*20,r*20,b*20) for l,t,r,b in done]))
    return result,rendered

def build(source):
    out=ROOT/'assets';out.mkdir(exist_ok=True);catalog=[]
    with zipfile.ZipFile(source) as src,zipfile.ZipFile(out/'art-packs.zip','w',zipfile.ZIP_DEFLATED) as bundle:
        for pack,family,label in PACKS:
            body=bytearray(b'GTAICN03'+struct.pack('<I',len(NUMBERS)));previews={}
            for n in NUMBERS:
                layers,_=rectangles(icon(src,pack,n,64));body+=struct.pack('<HH',n,len(layers))
                previews[n]=icon(src,pack,n,128)
                for rgba,rects in layers:
                    body+=bytes(rgba)+struct.pack('<I',len(rects))
                    for rect in rects:body+=struct.pack('<4H',*rect)
            bundle.writestr(pack+'.bin',body)
            grid=Image.new('RGBA',(1152,800))
            for i,n in enumerate(NUMBERS):grid.alpha_composite(previews[n],((i%8)*144+8,(i//8)*160+16))
            buf=io.BytesIO();grid.save(buf,format='PNG');bundle.writestr(pack+'-all.png',buf.getvalue())
            for name,ids in [('face',[30,31,32,33,34,36]),('controls',[35,37,16,25,38,39])]:
                strip=Image.new('RGBA',(576,96))
                for i,n in enumerate(ids):
                    im=previews[n].resize((84,84),Image.Resampling.LANCZOS);strip.alpha_composite(im,(i*96+6,6))
                buf=io.BytesIO();strip.save(buf,format='PNG');bundle.writestr(pack+'-'+name+'.png',buf.getvalue())
            catalog.append(dict(id=pack,family=family,label=label,sha256=hashlib.sha256(body).hexdigest(),iconCount=len(NUMBERS)))
        bundle.writestr('catalog.json',json.dumps(catalog,indent=2))
    (out/'art-catalog.json').write_text(json.dumps(catalog,indent=2),encoding='utf-8')
    with zipfile.ZipFile(out/'art-packs.zip') as z:(ROOT/'tests'/'pack-fixture.bin').write_bytes(z.read('switch-solid.bin'))
    print(f'Generated {len(catalog)} packs; {len(NUMBERS)} real GTA icon mappings each.')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--gamepad',type=Path);p.add_argument('--keyboard',type=Path);a=p.parse_args()
    source=collect(a.gamepad,a.keyboard) if a.gamepad and a.keyboard else ROOT/'assets'/'kenney-input-prompts.zip'
    build(source)
