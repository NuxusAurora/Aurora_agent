namespace ClearDesk.Desktop;

// These fixed programs run in a CDP isolated world. The model supplies data only.
internal static class BrowserScripts
{
    public const string Inspect = """
    (() => {
      globalThis.__auroraElements = new Map();
      const elements = [], nodes = document.querySelectorAll('a,button,input,textarea,select,[role="button"],[contenteditable="true"]');
      const visible = e => { const r=e.getBoundingClientRect(),s=getComputedStyle(e); return r.width>0&&r.height>0&&r.bottom>0&&r.right>0&&r.top<innerHeight&&r.left<innerWidth&&s.visibility!=='hidden'&&s.display!=='none'; };
      const signature = e => [e.tagName,e.id,e.getAttribute('type'),e.getAttribute('href'),e.getAttribute('aria-label'),(e.innerText||'').slice(0,180),e.disabled].join('|');
      let truncated=false,budget=0;
      for(const e of nodes) {
        if(!visible(e))continue;
        if(elements.length>=60){truncated=true;break;}
        const id=[...crypto.getRandomValues(new Uint8Array(16))].map(x=>x.toString(16).padStart(2,'0')).join(''),password=e.type==='password',r=e.getBoundingClientRect();
        const label=(e.getAttribute('aria-label')||e.labels?.[0]?.innerText||e.innerText||e.getAttribute('placeholder')||e.id||e.tagName).slice(0,100);
        const entry={element:id,tag:e.tagName,type:e.type||'',label,disabled:!!e.disabled,password,checked:!!e.checked,value:password?'':String(e.value||'').slice(0,160),x:Math.round(r.x+r.width/2),y:Math.round(r.y+r.height/2)};
        if(e.tagName==='SELECT')entry.options=[...e.options].slice(0,12).map(o=>({value:o.value.slice(0,80),text:o.text.slice(0,80)}));
        budget+=JSON.stringify(entry).length;if(budget>8000){truncated=true;break;}
        globalThis.__auroraElements.set(id,{node:e,signature:signature(e),expires:Date.now()+120000,epoch:observerEpoch});elements.push(entry);
      }
      return {title:document.title.slice(0,200),url:location.href,text:(document.body?.innerText||'').slice(0,4000),elements,truncated,frames:[...document.querySelectorAll('iframe')].slice(0,12).map(f=>({src:f.src,title:f.title,requires_separate_target:true})),viewport:{width:innerWidth,height:innerHeight,scroll_x:scrollX,scroll_y:scrollY}};
    })()
    """;
    public const string Target = """
    const entry=globalThis.__auroraElements?.get(args.element);
    if(!entry||entry.epoch!==observerEpoch||entry.expires<Date.now()||!entry.node.isConnected)throw Error('页面元素已过期，请重新读取');
    const e=entry.node,r=e.getBoundingClientRect(),s=getComputedStyle(e);
    const signature=[e.tagName,e.id,e.getAttribute('type'),e.getAttribute('href'),e.getAttribute('aria-label'),(e.innerText||'').slice(0,180),e.disabled].join('|');
    if(signature!==entry.signature||e.disabled||r.width<=0||r.height<=0||r.bottom<=0||r.top>=innerHeight||s.visibility==='hidden')throw Error('页面目标已经改变，请重新读取');
    const hit=document.elementFromPoint(Math.max(0,Math.min(innerWidth-1,r.x+r.width/2)),Math.max(0,Math.min(innerHeight-1,r.y+r.height/2)));
    if(hit!==e&&!e.contains(hit))throw Error('页面目标被遮挡，未操作');
    """;
    public static string Describe => "(() => {" + Target + "return {label:(e.getAttribute('aria-label')||e.innerText||e.id||e.tagName).slice(0,160),url:location.href,type:e.type||''};})()";
    public static string Click => "(() => {" + Target + "globalThis.__auroraElements.delete(args.element);e.click();return true;})()";
    public static string Type => """
    (() => {
    """ + Target + """
      if(e.type==='password'||e.type==='file'||e.readOnly||!['INPUT','TEXTAREA'].includes(e.tagName))throw Error('只允许填写非密码文本输入框');
      if(e.tagName==='INPUT'&&!['text','email','search','url','tel','number'].includes(e.type))throw Error('该输入类型不接受文本填写');
      const setter=Object.getOwnPropertyDescriptor(e.tagName==='TEXTAREA'?HTMLTextAreaElement.prototype:HTMLInputElement.prototype,'value').set;
      e.focus();setter.call(e,args.value);e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));
      if(e.value!==args.value)throw Error('页面输入读回不一致');globalThis.__auroraElements.delete(args.element);return true;
    })()
    """;
    public static string Select => "(() => {" + Target + "if(e.tagName!=='SELECT'||![...e.options].some(o=>o.value===args.value&&!o.disabled))throw Error('没有这个可选项');e.value=args.value;e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));if(e.value!==args.value)throw Error('选项读回不一致');globalThis.__auroraElements.delete(args.element);return true;})()";
    public static string Verify => "(() => {const text=document.body?.innerText||'';let matches=!!args.expected_text&&text.includes(args.expected_text)&&(!args.expected_url||location.href===args.expected_url);if(args.element){" + Target + "if(e.type==='password')throw Error('密码不得读回');if(args.expected_value!==undefined)matches=matches&&e.value===args.expected_value;if(args.expected_checked!==undefined)matches=matches&&e.checked===args.expected_checked;}else if(args.expected_value!==undefined||args.expected_checked!==undefined)throw Error('验证值必须指定已观测元素');return {matched:matches,url:location.href,title:document.title.slice(0,200),evidence:args.expected_text};})()";
}
