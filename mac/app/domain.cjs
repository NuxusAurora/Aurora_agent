'use strict';
const sizes = { lyrics: [360, 194], clock: [288, 156], cat: [178, 188] };
const layout=require('./layout.cjs');
const kinds = ['set_lyrics_count','set_cat_count','set_clock_count','set_appearance','move_widget','set_font','set_color','remove_widget','open_website','open_app','media_control','undo','import_lrc','quit','arrange_icons','restore_icons','set_icons_visible','configure_dock','apply_template','save_template','open_dock_item','create_widget','update_widget','arrange_widgets'];
const fields = ['kind','target','count','anchor','reference','x','y','font_size','color','enabled','url','app','lrc_path','items','document','avoid_areas'];
const initial = () => ({ version: 1, revision: 0, widgets: [] });
const dockInitial = () => ({ enabled: false, style: 'light', icon_size: 44, items: ['vscode','word','cloudmusic'] });
function fail(message) { throw Error(message); }
function clamp(w, s) { const [width, height] = layout.dimensions(w); return { ...w, x: Math.max(s.x, Math.min(w.x, s.x + Math.max(0,s.width-width))), y: Math.max(s.y,Math.min(w.y,s.y+Math.max(0,s.height-height))) }; }
function validateState(state, s) {
  if (!state || state.version !== 1 || !Number.isSafeInteger(state.revision) || state.revision < 0 || !Array.isArray(state.widgets) || state.widgets.length > 12 || new Set(state.widgets.map(w => w.id)).size !== state.widgets.length) fail('组件配置无效');
  for (const w of state.widgets) { if ((!sizes[w.kind] && w.kind!=='custom') || !new RegExp('^'+w.kind+'-[1-9][0-9]*$').test(w.id) || ![w.x,w.y,w.font_size].every(Number.isFinite) || w.font_size < 12 || w.font_size > (w.kind === 'clock' ? 56 : 38) || !/^#[0-9a-f]{6}$/i.test(w.color) || !['light','dark'].includes(w.appearance)) fail('组件记录无效'); if(w.kind==='custom')layout.documentValid(w.document);else if(w.document!=null)fail('内置组件不接受代码'); }
  if(state.widgets.filter(w=>w.kind==='custom').length>6)fail('最多6个自编组件');
  for (const [kind,max] of [['lyrics',4],['cat',3],['clock',1]]) if (state.widgets.filter(w => w.kind === kind).length > max) fail('组件数量超出范围');
  return { ...state, widgets: state.widgets.map(w => clamp(w,s)) };
}
function validateDock(d, entries) { if (typeof d.enabled !== 'boolean' || !['light','dark'].includes(d.style) || !Number.isFinite(d.icon_size) || d.icon_size < 32 || d.icon_size > 64 || !Array.isArray(d.items) || d.items.length > 12 || new Set(d.items).size !== d.items.length || d.items.some(id => !entries.includes(id)) || d.enabled && !d.items.length) fail('底栏配置无效'); return d; }
function targets(widgets, id) {
  const found = id === 'all_widgets' ? widgets : id === 'all_lyrics' ? widgets.filter(w => w.kind === 'lyrics') : id === 'all_cats' ? widgets.filter(w => w.kind === 'cat') : id === 'last_created' ? widgets.slice(-1) : widgets.filter(w => w.id === id);
  if (!found.length) fail('没有找到目标组件，请先添加'); return found;
}
function nameValid(v) { if (typeof v !== 'string' || !v.trim() || v !== v.trim() || v.length > 32 || /[\x00-\x1f/\\:]/.test(v)) fail('模板名称无效'); }
function validatePlan(plan, state, s, look, templates, entries, reserved=[],density) {
  if (!plan || typeof plan.reply !== 'string' || !Array.isArray(plan.actions) || plan.actions.length > 12) fail('AI 没有返回受约束计划');
  if (plan.actions.some(a => ['undo','quit'].includes(a?.kind)) && plan.actions.length !== 1) fail('退出或撤销必须单独执行');
  const projected = structuredClone(state), nextLook = structuredClone(look), external = [];
  for (const a of plan.actions) {
    if (!a || !kinds.includes(a.kind) || Object.keys(a).some(k => !fields.includes(k))) fail('不支持的操作或参数');
    if(a.document!=null&&!['create_widget','update_widget'].includes(a.kind))fail('代码只能用于自编组件');
    if(a.avoid_areas!=null){if(!['create_widget','update_widget','arrange_widgets'].includes(a.kind))fail('操作不接受避让区域');layout.avoidValid(a.avoid_areas,s);}
    if(['create_widget','update_widget','arrange_widgets'].includes(a.kind)){
      if(a.kind!=='arrange_widgets')layout.documentValid(a.document);
      if(a.kind==='create_widget'){
        if(projected.widgets.length>=12||projected.widgets.filter(w=>w.kind==='custom').length>=6)fail('组件数量超出范围');
        let n=1;while(projected.widgets.some(w=>w.id==='custom-'+n))n++;
        const id=a.target||'custom-'+n;if(!/^custom-[1-9][0-9]*$/.test(id)||projected.widgets.some(w=>w.id===id))fail('自编组件身份无效或已存在');
        projected.widgets.push({id,kind:'custom',x:s.x,y:s.y,font_size:20,color:'#243443',appearance:'light',pinned:false,document:structuredClone(a.document)});
      }else if(a.kind==='update_widget'){const w=projected.widgets.find(w=>w.id===a.target&&w.kind==='custom');if(!w)fail('没有找到自编组件');w.document=structuredClone(a.document);}
      else if(a.target!=null&&a.target!=='all_widgets')fail('排列适用于所有组件');
      projected.widgets=layout.arrange(projected.widgets,s,[...reserved,...(a.avoid_areas||[])],a.anchor,density);
    }else if (a.kind.startsWith('set_') && a.kind.endsWith('_count')) {
      const kind = a.kind.slice(4,-6), max = { lyrics:4, cat:3, clock:1 }[kind];
      if (!Number.isInteger(a.count) || a.count < 0 || a.count > max) fail('组件数量无效');
      while (projected.widgets.filter(w => w.kind === kind).length > a.count) { const last = projected.widgets.filter(w => w.kind === kind).at(-1); projected.widgets.splice(projected.widgets.indexOf(last),1); }
      while (projected.widgets.filter(w => w.kind === kind).length < a.count) { let n = 1; while (projected.widgets.some(w => w.id === `${kind}-${n}`)) n++;
        projected.widgets.push(clamp({ id:`${kind}-${n}`,kind,x:s.x+36+(n-1)*190,y:s.y+36,font_size:kind==='clock'?44:20,color:'#243443',pinned:false,appearance:'light' },s)); }
    } else if (['set_font','set_color','set_appearance','move_widget','remove_widget'].includes(a.kind)) {
      const selected = targets(projected.widgets,a.target);
      for (const w of selected) {
        if (a.kind === 'remove_widget') projected.widgets.splice(projected.widgets.indexOf(w),1);
        if (a.kind === 'set_color') { if (!/^#[0-9a-f]{6}$/i.test(a.color)) fail('颜色需要 #RRGGBB'); w.color = a.color; }
        if (a.kind === 'set_appearance') { if (!['light','dark'].includes(a.anchor)) fail('组件外观无效'); w.appearance = a.anchor; }
        if (a.kind === 'set_font') { if (w.kind==='cat' || !Number.isFinite(a.font_size) || a.font_size < 12 || a.font_size > (w.kind==='clock'?56:38)) fail('组件字号超出范围'); w.font_size=a.font_size; }
        if (a.kind === 'move_widget') {
          const [width,height] = layout.dimensions(w); const positions = { top_left:[s.x+28,s.y+28], top_right:[s.x+s.width-width-28,s.y+28], bottom_left:[s.x+28,s.y+s.height-height-28], bottom_right:[s.x+s.width-width-28,s.y+s.height-height-28], center:[s.x+(s.width-width)/2,s.y+(s.height-height)/2] };
          let p = positions[a.anchor];
          if (['absolute','offset'].includes(a.anchor)) { if (![a.x,a.y].every(Number.isFinite)) fail('位置无效'); p = a.anchor==='offset'?[w.x+a.x,w.y+a.y]:[a.x,a.y]; }
          if (['left_of','right_of','above','below'].includes(a.anchor)) { const r = projected.widgets.find(v => v.id===a.reference); if (!r || r.id===w.id) fail('相邻组件无效'); const [rw,rh]=layout.dimensions(r); p = ({left_of:[r.x-width-16,r.y],right_of:[r.x+rw+16,r.y],above:[r.x,r.y-height-16],below:[r.x,r.y+rh+16]})[a.anchor]; }
          if (!p) fail('没有说清楚组件位置'); Object.assign(w,clamp({...w,x:p[0],y:p[1]},s));
        }
      }
    } else if (a.kind==='configure_dock') {
      Object.assign(nextLook.dock, { enabled:a.enabled??nextLook.dock.enabled, style:a.anchor??nextLook.dock.style, icon_size:a.font_size??nextLook.dock.icon_size, items:a.items??nextLook.dock.items }); validateDock(nextLook.dock,entries);
    } else if (a.kind==='apply_template') {
      const t=templates.find(t=>t.id===a.target||t.name===a.target); if(!t) fail('模板不存在');
      nextLook.dock = validateDock(structuredClone(t.dock),entries); const counts={};
      projected.widgets=(t.widgets||[]).map(w=>{counts[w.kind]=(counts[w.kind]||0)+1; const [width,height]=layout.dimensions(w); return {...w,id:`${w.kind}-${counts[w.kind]}`,x:s.x+w.x*Math.max(0,s.width-width),y:s.y+w.y*Math.max(0,s.height-height),pinned:false};});
    } else if (a.kind==='save_template') { nameValid(a.target); external.push(a); }
    else if (a.kind==='open_website') { const u = new URL(a.url); if (u.protocol!=='https:' || u.username || u.password || u.port || !['www.bilibili.com','bilibili.com','music.163.com','github.com','chatgpt.com','www.bing.com','www.google.com'].includes(u.hostname)) fail('网页不在允许列表'); external.push(a); }
    else if (a.kind==='open_app') { if(!['cloudmusic','vscode','word','codex'].includes(a.app)) fail('软件尚未接入'); external.push(a); }
    else if (a.kind==='media_control') { if(!['play_pause','next','previous'].includes(a.target)) fail('音乐操作无效'); external.push(a); }
    else if (a.kind==='set_icons_visible') { if(typeof a.enabled!=='boolean') fail('请明确显示或隐藏图标'); external.push(a); }
    else if (a.kind==='arrange_icons') { if(!['left','right'].includes(a.target)|| a.anchor && !['normal','compact','spacious'].includes(a.anchor)) fail('图标布局无效'); external.push(a); }
    else if (a.kind==='import_lrc') { if(typeof a.lrc_path!=='string'||!a.lrc_path.startsWith('/')||!/\.lrc$/i.test(a.lrc_path)) fail('请提供完整本地 LRC 路径'); external.push(a); }
    else if (a.kind==='open_dock_item') { if(!entries.includes(a.target)) fail('底栏入口不存在'); external.push(a); }
    else external.push(a);
  }
  const changed=JSON.stringify(projected.widgets)!==JSON.stringify(state.widgets)||JSON.stringify(nextLook)!==JSON.stringify(look);
  if(changed) { if(reserved.length||projected.widgets.some(w=>w.kind==='custom'))layout.verify(projected.widgets,s,reserved);projected.revision++; }
  return { state:validateState(projected,s), look:nextLook, external, changed };
}
function parseLrc(text) { const rows=[]; for(const line of text.split(/\r?\n/)) { const matches=[...line.matchAll(/\[(\d{1,3}):(\d{2})(?:\.(\d{1,3}))?\]/g)]; const content=line.replace(/\[[^\]]*\]/g,'').trim(); for(const m of matches) if(Number(m[2])<60 && content) rows.push({time:Number(m[1])*60+Number(m[2])+Number('0.'+(m[3]||'0')),text:content}); } return rows.sort((a,b)=>a.time-b.time); }
module.exports = { sizes,kinds,initial,dockInitial,validateState,validatePlan,validateDock,parseLrc };
