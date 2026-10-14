'use strict';
// This policy is controlled only by a human menu action and is never persisted.
function risk(detail){const {name,arguments:a={}}=detail,path=a.resolved_path||a.path||'';
 if(name==='上传实际图片给模型'||name==='view_image')return '图片将上传到网关和模型，需要本次单独确认。';
 if(name==='run_shell'){
  const script=a.script||'';
  if(/\b(sudo|diskutil|dd|newfs|erase|mkfs|csrutil|spctl|security|nvram|launchctl|chmod|chown|killall|shutdown|reboot)\b|\brm\b.*(?:-[a-z]*r|\*|\$HOME)|\b(curl|wget).*\||\b(eval|exec|osascript|python\d*|node|bash|zsh|sh)\b|[`$]|[;&]/i.test(script))return '命令可能修改系统、删除数据或执行动态内容，需要单独确认。';
  if(!/^(?:\s*(?:pwd|ls|cat|head|tail|wc|date|uname|whoami|echo|printf)\b[^\n]*\n?)+\s*$/.test(script)||/\b(?:tee|install|mv|cp|rm)\b|[<>]/.test(script))return '命令无法确认属于只读白名单，需要单独确认。';
 }
 if(['write_file','edit_file'].includes(name)&&/^\/(?:System|Library|Applications|usr|bin|sbin|etc|private\/etc)(?:\/|$)/.test(path))return '系统或程序目录的修改需要单独确认。';
 if(/永久删除|删除所有|全部删除|清空磁盘|格式化|恢复出厂|关闭.{0,8}(防护|防火墙)|支付|转账|购买|delete all|factory reset|format (disk|drive)|disable.*(security|firewall)/i.test(JSON.stringify(a)))return '可能产生严重或不可撤回的影响，需要单独确认。';
 return '';
}
class Approval {
 constructor(){this.enabled=false;}
 enable(value){if(typeof value!=='boolean')throw Error('批准模式无效');this.enabled=value;}
 automatic(detail){return this.enabled&&!risk(detail);}
 notice(detail){return `${detail.name}：将按本次会话一键批准执行；可能读取私人数据、修改文件或产生外部效果。`;}
}
module.exports={Approval,risk};
