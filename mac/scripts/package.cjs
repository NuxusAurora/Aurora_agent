'use strict';
const {spawnSync}=require('node:child_process'),path=require('node:path'),fs=require('node:fs/promises'),crypto=require('node:crypto');
const {createDmg}=require('./dmg.cjs');
const root=path.join(__dirname,'..'),version=require('../package.json').devDependencies.electron;
(async()=>{const cache=process.env.AURORA_PACKAGE_CACHE||path.join(require('node:os').tmpdir(),'aurora-mac-package');const output=process.env.AURORA_PACKAGE_OUTPUT||path.join(root,'artifacts',require('../package.json').version);await fs.mkdir(output,{recursive:true});await fs.mkdir(cache,{recursive:true});const base=`https://github.com/electron/electron/releases/download/v${version}/`;
 function download(name,file){const result=spawnSync('curl',['--fail','--location','--silent','--show-error','--max-time','180',base+name,'--output',file],{stdio:'inherit'});if(result.status!==0)throw Error('Official runtime download failed');}
 const architectures=(process.env.AURORA_PACKAGE_ARCH||'arm64').split(',');if(architectures.some(a=>!['arm64','x64'].includes(a)))throw Error('Unsupported architecture');
 const icon=path.join(cache,'aurora.png');await fs.writeFile(icon,require('../app/icon.cjs').png());const checksums=path.join(cache,'SHASUMS256-'+version+'.txt');download('SHASUMS256.txt',checksums);const hashes=await fs.readFile(checksums,'utf8');for(const arch of architectures){
 console.log('Download and verify official Electron '+version+' darwin '+arch);
 const name=`electron-v${version}-darwin-${arch}.zip`,zip=path.join(cache,name),expected=hashes.split(/\r?\n/).find(line=>line.trim().split(/\s+/).at(-1)?.replace(/^\*/,'')===name)?.trim().split(/\s+/)[0];if(!expected)throw Error('Official checksum is missing');let actual;try{actual=crypto.createHash('sha256').update(await fs.readFile(zip)).digest('hex');}catch{}if(actual!==expected){download(name,zip);actual=crypto.createHash('sha256').update(await fs.readFile(zip)).digest('hex');}if(actual!==expected)throw Error('Official runtime checksum mismatch');console.log('Official SHA-256 verified: '+arch);
 const result=spawnSync(process.env.PYTHON||'python',[path.join(__dirname,'bundle.py'),root,zip,arch,output,icon],{stdio:'inherit'});if(result.status!==0)throw Error('Packaging failed');
 if(process.platform==='darwin')console.log(JSON.stringify(await createDmg({root,output,arch})));
}})().catch(e=>{console.error(e.message);process.exitCode=1;});
