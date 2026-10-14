'use strict';
const activity={connecting:'正在连接模型…',thinking:'正在理解你的要求…',planning:'正在规划下一步…',checking:'正在检查操作计划…'};
async function readStream(body,signal,progress){
 const decoder=new TextDecoder('utf-8',{fatal:true});let buffer='',result;
 function line(text){if(!text.trim())return;if(result)throw Error('网关在最终结果后继续返回数据');const item=JSON.parse(text);
  if(item.type==='progress'&&activity[item.activity]&&item.reply==null&&item.error==null){signal?.throwIfAborted();progress?.(activity[item.activity]);}
  else if(item.type==='result'&&item.reply&&item.activity==null&&item.error==null)result=item.reply;
  else if(item.type==='error'&&item.error&&item.activity==null&&item.reply==null)throw Error(({quota:'账号额度不足。',upstream_timeout:'AI服务超时，未执行不完整计划。',model_context_exceeded:'模型窗口已满，记录保留；请开始新对话。'})[item.error.code]||'AI网关请求未完成，未执行不完整计划。');
  else throw Error('网关返回无效流事件');
 }
 for await(const chunk of body){signal?.throwIfAborted();buffer+=decoder.decode(chunk,{stream:true});let end;while((end=buffer.indexOf('\n'))>=0){line(buffer.slice(0,end));buffer=buffer.slice(end+1);}}
 buffer+=decoder.decode();if(buffer.trim())line(buffer);signal?.throwIfAborted();if(!result)throw Error('网关流提前结束，未执行不完整计划');return result;
}
module.exports={readStream,activity};
