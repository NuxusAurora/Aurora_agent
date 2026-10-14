/* Fixed JXA adapter. Model text is never executed here; arguments arrive as JSON data. */
function run(argv) {
  var arg=JSON.parse(argv[0]),se=Application('System Events');
  function safe(fn,fallback){try{return fn();}catch(_){return fallback;}}
  function text(element,attr){return safe(function(){return String(element.attributes.byName(attr).value());},'');}
  function secure(el){return text(el,'AXRole')==='AXSecureTextField'||text(el,'AXSubrole')==='AXSecureTextField';}
  function row(el,path){var isSecure=secure(el);return {path:path,role:text(el,'AXRole'),subrole:text(el,'AXSubrole'),name:isSecure?'受保护输入':text(el,'AXTitle')||text(el,'AXDescription'),identifier:text(el,'AXIdentifier'),value:isSecure?'':text(el,'AXValue').slice(0,1000),enabled:safe(function(){return !!el.enabled();},false),press:!isSecure&&safe(function(){return el.actions.name().indexOf('AXPress')>=0;},false),writable:!isSecure&&safe(function(){return el.attributes.byName('AXValue').settable();},false)};}
  function fingerprint(r){return JSON.stringify([r.role,r.subrole,r.name,r.identifier]);}
  function windowRef(){var process=se.processes.whose({unixId:arg.window.pid})();if(process.length!==1)throw Error('stale process');var wins=process[0].windows();var w=wins[arg.window.index];if(!w||safe(function(){return w.name();},'')!==arg.window.title)throw Error('stale window');return w;}
  if(['focusBounds','visualInput','releasePointer'].indexOf(arg.action)>=0){
    ObjC.import('Cocoa');ObjC.import('Quartz');
    var a=arg.args||{},bounds=arg.bounds||[0,0,1,1];
    function point(x,y){return $.CGPointMake(bounds[0]+Math.max(0,Math.min(999,x))/1000*bounds[2],bounds[1]+Math.max(0,Math.min(999,y))/1000*bounds[3]);}
    function mouse(type,p,button){var event=$.CGEventCreateMouseEvent(null,type,p,button||$.kCGMouseButtonLeft);if(!event)throw Error('mouse event unavailable');$.CGEventPost($.kCGHIDEventTap,event);$.CFRelease(event);}
    if(arg.action==='releasePointer'){mouse($.kCGEventLeftMouseUp,point(a.to_x||a.x||0,a.to_y||a.y||0));return JSON.stringify({released:true});}
    var win=windowRef(),process=se.processes.whose({unixId:arg.window.pid})()[0];
    process.frontmost=true;win.actions.byName('AXRaise').perform();delay(.15);
    if(!process.frontmost())throw Error('window is not foreground');var actual=win.position().concat(win.size());
    if(arg.action==='focusBounds')return JSON.stringify({bounds:actual});
    if(actual.some(function(v,i){return Math.abs(v-bounds[i])>1;}))throw Error('window geometry changed');
    var focused=null;function visit(el,depth){if(depth>8)return;if(text(el,'AXFocused')==='true'||text(el,'AXFocused')==='1')focused=el;safe(function(){return el.uiElements();},[]).slice(0,100).forEach(function(e){visit(e,depth+1);});}visit(win,0);
    if((arg.input==='type_window'||arg.input==='key_window')&&(!focused||secure(focused)))throw Error('cannot verify non-password focus');
    if(arg.input==='type_window')se.keystroke(a.text);
    else if(arg.input==='key_window'){
      var codes={Enter:36,Tab:48,Escape:53,ArrowDown:125,ArrowUp:126,Home:115,End:119,PageDown:121,PageUp:116,Backspace:51};
      if(a.key==='Control+A')se.keystroke('a',{using:['command down']});else if(codes[a.key]!==undefined)se.keyCode(codes[a.key]);else throw Error('unsupported key');
    }else if(arg.input==='scroll_window'){
      mouse($.kCGEventMouseMoved,point(a.x,a.y));var scroll=$.CGEventCreateScrollWheelEvent(null,1,1,a.notches);if(!scroll)throw Error('scroll unavailable');$.CGEventPost($.kCGHIDEventTap,scroll);$.CFRelease(scroll);
    }else if(arg.input==='click_window'){
      var right=a.button==='right',p=point(a.x,a.y);mouse(right?$.kCGEventRightMouseDown:$.kCGEventLeftMouseDown,p,right?$.kCGMouseButtonRight:$.kCGMouseButtonLeft);mouse(right?$.kCGEventRightMouseUp:$.kCGEventLeftMouseUp,p,right?$.kCGMouseButtonRight:$.kCGMouseButtonLeft);
    }else if(arg.input==='drag_window'){
      mouse($.kCGEventLeftMouseDown,point(a.x,a.y));try{for(var i=1;i<=12;i++){if(!process.frontmost())throw Error('foreground changed');mouse($.kCGEventLeftMouseDragged,point(a.x+(a.to_x-a.x)*i/12,a.y+(a.to_y-a.y)*i/12));delay(.025);}}finally{mouse($.kCGEventLeftMouseUp,point(a.to_x,a.to_y));}
    }else throw Error('unsupported input');
    return JSON.stringify({invoked:true,verified:false});
  }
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
  if(['wallpaperRead','wallpaperSet','wallpaperRestore'].indexOf(arg.action)>=0){
    ObjC.import('AppKit');ObjC.import('Foundation');
    var screens=$.NSScreen.screens,workspace=$.NSWorkspace.sharedWorkspace;
    for(var i=0;i<screens.count;i++){
      var scr=screens.objectAtIndex(i);
      if(arg.action==='wallpaperSet'||arg.action==='wallpaperRestore'){
        var file=arg.action==='wallpaperSet'?arg.file:arg.paths[i];if(!file)continue;
        var options=arg.action==='wallpaperRestore'?arg.options[i]:{};
        if(arg.action==='wallpaperSet'){options[ObjC.unwrap($.NSWorkspaceDesktopImageScalingKey)]=arg.position==='stretch'?1:arg.position==='center'?0:3;options[ObjC.unwrap($.NSWorkspaceDesktopImageAllowClippingKey)]=arg.position!=='fit';}
        if(!workspace.setDesktopImageURLForScreenOptionsError($.NSURL.fileURLWithPath(file),scr,$(options),null))throw Error('wallpaper write failed');
      }
    }
    var paths=[],opts=[];for(var j=0;j<screens.count;j++){var screen=screens.objectAtIndex(j),url=workspace.desktopImageURLForScreen(screen);paths.push(url?ObjC.unwrap(url.path):'');opts.push(ObjC.deepUnwrap(workspace.desktopImageOptionsForScreen(screen))||{});}
    return JSON.stringify({paths:paths,options:opts});
  }
  if(arg.action==='recentApps'){
    ObjC.import('Foundation');var base=arg.home+'/Library/Application Support/com.apple.sharedfilelist/com.apple.LSSharedFileList.RecentApplications',data=null;
    ['.sfl3','.sfl2'].some(function(ext){data=$.NSData.dataWithContentsOfFile(base+ext);return !!data;});
    if(!data)return JSON.stringify({items:[],warning:'没有可读取的系统近期软件记录'});
    var archive=$.NSKeyedUnarchiver.unarchiveTopLevelObjectWithDataError(data,null);if(!archive)return JSON.stringify({items:[],warning:'系统近期软件记录格式不支持'});
    var items=archive.objectForKey('items')||archive.objectForKey('Items'),out=[];if(!items)return JSON.stringify({items:[],warning:'系统近期软件记录缺少条目'});
    for(var k=0;k<items.count&&out.length<8;k++){
      var item=items.objectAtIndex(k),bookmark=item.objectForKey('Bookmark')||item.objectForKey('bookmark');if(!bookmark)continue;
      var resolved=$.NSURL.URLByResolvingBookmarkDataOptionsRelativeToURLBookmarkDataIsStaleError(bookmark,768,null,null,null);if(!resolved)continue;
      var appPath=ObjC.unwrap(resolved.path);if(!/\.app$/.test(appPath)||!$.NSFileManager.defaultManager.fileExistsAtPath(appPath)||out.some(function(v){return v.path===appPath;}))continue;
      var name=appPath.split('/').pop().replace(/\.app$/,'');out.push({path:appPath,name:name,last_used:null,observed_order:k});
    }
    return JSON.stringify({items:out});
  }
  if(arg.action==='icons'||arg.action==='setIcons'){var items=finder.desktop.items();if(arg.action==='setIcons'){arg.positions.forEach(function(p){var matches=items.filter(function(item){return String(item.url())===p.url;});if(matches.length===1)matches[0].desktopPosition=p.position;});}
    return JSON.stringify(items.map(function(item){return {url:String(item.url()),position:item.desktopPosition()};}));}
  throw Error('Unknown native action');
}
