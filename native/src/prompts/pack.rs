//! CC0 input-art packs, converted to bounded solid vector rectangles by the
//! source installer. The original title movie is never distributed.
use std::{collections::{HashMap, HashSet}, sync::OnceLock};
use super::{read_icons, Icons, Refusal};
use crate::gfx::{self,Contour,Edge,Point};

type Layer=([u8;4],Vec<Contour>);
pub struct Pack(HashMap<u16,Vec<Layer>>);
static PACK:OnceLock<Pack>=OnceLock::new();
struct Read<'a>{bytes:&'a[u8],at:usize}
impl Read<'_>{
    fn take(&mut self,n:usize)->Option<&[u8]>{let end=self.at.checked_add(n)?;let b=self.bytes.get(self.at..end)?;self.at=end;Some(b)}
    fn word(&mut self)->Option<u16>{Some(u16::from_le_bytes(self.take(2)?.try_into().ok()?))}
    fn long(&mut self)->Option<u32>{Some(u32::from_le_bytes(self.take(4)?.try_into().ok()?))}
}
impl Pack {
    pub fn parse(bytes:&[u8])->Option<Self>{
        if bytes.len()>4*1024*1024{return None;}
        let mut r=Read{bytes,at:0};if r.take(8)?!=b"GTAICN03"{return None;}
        let count=r.long()?;if !(20..=64).contains(&count){return None;}
        let mut icons=HashMap::new();
        for _ in 0..count{
            let id=r.word()?;let n=r.word()?;if !(1..=3).contains(&n)||super::controls(id as u32).is_none(){return None;}
            let mut layers=Vec::new();
            for _ in 0..n{
                let rgba:[u8;4]=r.take(4)?.try_into().ok()?;let rects=r.long()?;if rects>4096{return None;}
                let mut outlines=Vec::new();
                for _ in 0..rects{
                    let (l,t,rr,b)=(r.word()? as i32,r.word()? as i32,r.word()? as i32,r.word()? as i32);
                    if l>=rr||t>=b||rr>1280||b>1280{return None;}
                    let p=|x,y|Point{x,y};
                    outlines.push(Contour{start:p(l,t),edges:[p(rr,t),p(rr,b),p(l,b),p(l,t)].map(Edge::Line).to_vec()});
                }
                layers.push((rgba,outlines));
            }
            if icons.insert(id,layers).is_some(){return None;}
        }
        if r.at!=bytes.len()||![30,31,32,33].iter().all(|id|icons.contains_key(id)){return None;}
        Some(Self(icons))
    }
}
pub fn set(bytes:&[u8])->bool{Pack::parse(bytes).is_some_and(|p|PACK.set(p).is_ok())}
pub fn redraw(bytes:&[u8])->Result<Vec<u8>,Refusal>{
    let pack=PACK.get().ok_or(Refusal::NothingDrawn)?;
    redraw_with(pack,bytes)
}
/// Redraws controller icon aliases (`200+n`, `400+n`, `500+n`, `600+n`) inside an already-patched
/// `rico::prompts` movie while preserving `100+` key-cap sprites.
pub fn redraw_rico(bytes:&[u8])->Result<Vec<u8>,Refusal>{
    let pack=PACK.get().ok_or(Refusal::NothingDrawn)?;
    redraw_rico_with(pack,bytes)
}
fn redraw_rico_with(pack:&Pack,bytes:&[u8])->Result<Vec<u8>,Refusal>{
    let movie=gfx::Movie::parse(bytes).ok_or(Refusal::NotIconMovie)?;
    let mut wanted:HashMap<u16,u16>=HashMap::new();
    for (sprite,name) in movie.classes().ok_or(Refusal::NotIconMovie)? {
        let Some(number)=super::icon_number(name) else {continue;};
        let base=match number {
            200..300 => number-200,
            400..500 => number-400,
            500..600 => number-500,
            600..700 => number-600,
            _ => continue,
        };
        if let Ok(id)=u16::try_from(base) && pack.0.contains_key(&id) {
            wanted.entry(sprite).or_insert(id);
        }
    }
    if wanted.is_empty(){return Err(Refusal::NotIconMovie);}
    let sprites=movie.sprites().ok_or(Refusal::Unreadable)?;
    let definitions=movie.shape_counts();
    let mut seen_shapes:HashSet<u16>=HashSet::new();
    let mut bodies=Vec::new();
    for sprite in sprites {
        let Some(&base_id)=wanted.get(&sprite.id) else {continue;};
        let Some(shapes)=super::still_shapes(&sprite) else {continue;};
        let Some(layers)=pack.0.get(&base_id) else {continue;};
        if shapes.len()<layers.len() || shapes.iter().any(|s|definitions.get(s)!=Some(&1)||seen_shapes.contains(s)) {
            continue;
        }
        for (i,&shape) in shapes.iter().enumerate() {
            seen_shapes.insert(shape);
            let (color,contours)=layers.get(i).map(|(color,c)|(*color,c.as_slice())).unwrap_or(([0,0,0,0],&[]));
            bodies.push(gfx::shape(shape,color,contours).ok_or(Refusal::Unreadable)?);
        }
    }
    if bodies.is_empty(){return Err(Refusal::NothingDrawn);}
    movie.replace_shapes(&bodies).ok_or(Refusal::Unreadable)
}
fn redraw_with(pack:&Pack,bytes:&[u8])->Result<Vec<u8>,Refusal>{
    let Icons{movie,icons}=read_icons(bytes)?;let mut bodies=Vec::new();
    for (number,shapes) in icons{
        let Some(layers)=pack.0.get(&(number as u16)) else {continue;};
        if shapes.len()<layers.len(){continue;}
        for (i,&shape) in shapes.iter().enumerate(){
            let (color,contours)=layers.get(i).map(|(color,c)|(*color,c.as_slice())).unwrap_or(([0,0,0,0],&[]));
            bodies.push(gfx::shape(shape,color,contours).ok_or(Refusal::Unreadable)?);
        }
    }
    if bodies.is_empty(){return Err(Refusal::NothingDrawn);}
    movie.replace_shapes(&bodies).ok_or(Refusal::Unreadable)
}
#[cfg(test)] mod tests{
    use super::*;
    #[test] fn corrupt_and_trailing_art_packs_are_rejected(){
        assert!(Pack::parse(b"GTAICN03").is_none());assert!(Pack::parse(&vec![0;4*1024*1024+1]).is_none());
    }
    #[test] fn generated_pack_replaces_shapes_in_the_movie(){
        let path=std::env::var("BUTTON_ICONS_PACK_FIXTURE").expect("Build supplies generated art fixture");
        let bytes=std::fs::read(path).unwrap();let pack=Pack::parse(&bytes).unwrap();
        let movie=super::super::fixtures::icon_movie(&super::super::fixtures::known_icons());
        let changed=redraw_with(&pack,&movie).unwrap();assert_ne!(changed,movie);assert!(gfx::Movie::parse(&changed).is_some());
        let mut extra=bytes.clone();extra.push(1);assert!(Pack::parse(&extra).is_none());
        assert!(Pack::parse(&bytes[..bytes.len()-1]).is_none());
    }
    #[test] fn redraw_rico_replaces_controller_aliases_and_keeps_100_key_caps(){
        let path=std::env::var("BUTTON_ICONS_PACK_FIXTURE").expect("Build supplies generated art fixture");
        let bytes=std::fs::read(path).unwrap();let pack=Pack::parse(&bytes).unwrap();
        for base in [200u32, 600u32] {
            let movie=super::super::fixtures::icon_movie(&[(base+30,vec![2300,2301,2302]),(105,vec![1050,1051])]);
            let changed=redraw_rico_with(&pack,&movie).unwrap();
            assert_ne!(changed,movie);
            assert!(gfx::Movie::parse(&changed).is_some());
        }
    }
}
