'use strict';
const fs=require('node:fs'),path=require('node:path'),{spawnSync}=require('node:child_process');
for(const directory of ['app','ui','scripts','tests','server/src/Aurora.Gateway/Admin','server/src/Aurora.Gateway/Auth'])for(const name of fs.readdirSync(path.join(__dirname,'..',directory))){if(!/\.(cjs|js|mjs)$/.test(name))continue;const file=path.join(__dirname,'..',directory,name),result=spawnSync(process.execPath,['--check',file],{encoding:'utf8'});if(result.status!==0){process.stderr.write(result.stderr);process.exit(1);}}
console.log('All JavaScript source files parse.');
