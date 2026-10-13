/* Fixed JXA adapter. Model text is never executed here; arguments arrive as JSON data. */
function run(argv) {
  var arg=JSON.parse(argv[0]),se=Application('System Events');
  function safe(fn,fallback){try{return fn();}catch(_){return fallback;}}
  function text(element,attr){return safe(function(){return String(element.attributes.byName(attr).value());},'');}
  function secure(el){return text(el,'AXRole')==='AXSecureTextField'||text(el,'AXSubrole')==='AXSecureTextField';}
  function row(el,path){var isSecure=secure(el);return {path:path,role:text(el,'AXRole'),subrole:text(el,'AXSubrole'),name:isSecure?'受保护输入':text(el,'AXTitle')||text(el,'AXDescription'),identifier:text(el,'AXIdentifier'),enabled:safe(function(){return !!el.enabled();},false),press:!isSecure&&safe(function(){return el.actions.name().indexOf('AXPress')>=0;},false),writable:!isSecure&&safe(function(){return el.attributes.byName('AXValue').settable();},false)};}
  function fingerprint(r){return JSON.stringify([r.role,r.subrole,r.name,r.identifier]);}
  function windowRef(){var process=se.processes.whose({unixId:arg.window.pid})();if(process.length!==1)throw Error('stale process');var wins=process[0].windows();var w=wins[arg.window.index];if(!w||safe(function(){return w.name();},'')!==arg.window.title)throw Error('stale window');return w;}
  if(arg.action==='windows'){var output=[];var processes=se.applicationProcesses.whose({backgroundOnly:false})();processes.forEach(function(p){var windows=safe(function(){return p.windows();},[]);windows.slice(0,30).forEach(function(w,i){output.push({pid:p.unixId(),index:i,app:p.name(),title:safe(function(){return w.name();},'')});});});return JSON.stringify(output.slice(0,200));}
  if(['inspect','press','set','bounds'].indexOf(arg.action)>=0){var win=windowRef();if(arg.action==='bounds')return JSON.stringify({bounds:win.position().concat(win.size())});
    if(arg.action==='inspect'){var rows=[];function visit(el,p,depth){if(rows.length>=180)return;rows.push(row(el,p));if(depth>=arg.depth||secure(el))return;safe(function(){return el.uiElements();},[]).slice(0,100).forEach(function(child,i){visit(child,p.concat(i),depth+1);});}visit(win,[],0);return JSON.stringify(rows);}
    var el=win;arg.element.path.forEach(function(i){el=el.uiElements()[i];if(!el)throw Error('stale control');});var now=row(el,arg.element.path);if(fingerprint(now)!==fingerprint(arg.element)||!now.enabled||secure(el))throw Error('stale or protected control');
    if(arg.action==='press'){if(!now.press)throw Error('unsupported press');el.actions.byName('AXPress').perform();return JSON.stringify({invoked:true,verified:false});}
    if(!now.writable)throw Error('not writable');el.attributes.byName('AXValue').value=arg.value;var observed=el.attributes.byName('AXValue').value();if(String(observed)!==arg.value)throw Error('readback failed');return JSON.stringify({value:observed,verified:true});
  }
  function player(){var candidates=[];['Music','Spotify'].forEach(function(name){var p=safe(function(){return Application(name);},null);if(p&&p.running()&&safe(function(){return p.currentTrack.name();},'')){var state=safe(function(){return String(p.playerState());},'stopped');if(state!=='stopped')candidates.push({app:p,name:name,playing:state==='playing'});}});return candidates.filter(function(p){return p.playing;})[0]||candidates[0]||null;}
  if(arg.action==='song'||arg.action==='media'){var p=player();if(!p)return JSON.stringify({active:false});if(arg.action==='media'){if(arg.target==='play_pause')p.app.playpause();else if(arg.target==='next')p.app.nextTrack();else p.app.previousTrack();}
    return JSON.stringify({active:true,player:p.name,title:p.app.currentTrack.name(),artist:p.app.currentTrack.artist(),position:p.app.playerPosition(),playing:String(p.app.playerState())==='playing'});}
  var finder=Application('Finder');
  if(arg.action==='icons'||arg.action==='setIcons'){var items=finder.desktop.items();if(arg.action==='setIcons'){arg.positions.forEach(function(p){var matches=items.filter(function(item){return String(item.url())===p.url;});if(matches.length===1)matches[0].desktopPosition=p.position;});}
    return JSON.stringify(items.map(function(item){return {url:String(item.url()),position:item.desktopPosition()};}));}
  throw Error('Unknown native action');
}
