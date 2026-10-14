'use strict';
const builtin={lyrics:[360,194],clock:[288,156],cat:[178,188]};
const dimensions=w=>w.kind==='custom'?[w.document.width,w.document.height]:builtin[w.kind];
const intersects=(a,b,gap=12)=>a.x<b.x+b.width+gap&&a.x+a.width+gap>b.x&&a.y<b.y+b.height+gap&&a.y+a.height+gap>b.y;
function documentValid(d){if(!d||typeof d.title!=='string'||!d.title.trim()||d.title.length>60||typeof d.html!=='string'||!d.html.trim()||d.html.length>24000||![d.width,d.height].every(Number.isFinite)||d.width<160||d.width>800||d.height<100||d.height>800||Object.keys(d).some(k=>!['title','html','width','height'].includes(k)))throw Error('自编组件需要标题、完整HTML和有效尺寸');}
function avoidValid(areas,screen){if(!Array.isArray(areas)||areas.length>8||areas.some(a=>!a||![a.x,a.y,a.width,a.height].every(Number.isFinite)||a.width<=0||a.height<=0||a.x<screen.x||a.y<screen.y||a.x+a.width>screen.x+screen.width||a.y+a.height>screen.y+screen.height))throw Error('主体避让区域必须位于屏幕内');}
function arrange(widgets,screen,reserved=[],anchor='wallpaper',density){
  if(!['wallpaper','left','right','grid',null,undefined].includes(anchor))throw Error('组件排列方式无效');
  const occupied=[...reserved], result=[];
  for(const w of widgets){
    const [width,height]=dimensions(w), candidates=[];
    for(let y=screen.y+16;y+height<=screen.y+screen.height-16;y+=20)for(let x=screen.x+16;x+width<=screen.x+screen.width-16;x+=20){
      const area={x,y,width,height};if(occupied.some(r=>intersects(area,r)))continue;
      candidates.push({area,score:(anchor==='right'?screen.x+screen.width-x-width:x-screen.x)+ (y-screen.y)*.3+(density?density(area)*10000:0)});
    }
    candidates.sort((a,b)=>a.score-b.score);if(!candidates.length)throw Error('屏幕空间不足，整批组件未修改；请缩小或减少组件');
    const area=candidates[0].area;occupied.push(area);result.push({...w,x:area.x,y:area.y});
  }
  return result;
}
function verify(widgets,screen,reserved=[]){
  const placed=[];
  for(const w of widgets){const [width,height]=dimensions(w),a={x:w.x,y:w.y,width,height};if(a.x<screen.x||a.y<screen.y||a.x+width>screen.x+screen.width||a.y+height>screen.y+screen.height||[...reserved,...placed].some(r=>intersects(a,r,0)))throw Error('组件重叠或越界，整批计划未应用');placed.push(a);}
}
module.exports={dimensions,documentValid,avoidValid,arrange,verify,intersects};
