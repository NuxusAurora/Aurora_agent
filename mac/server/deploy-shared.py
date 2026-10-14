#!/usr/bin/env python3
"""Initial shared-identity Mac deployment. Secrets never leave the server."""
import os,sys,json,shutil,secrets,subprocess,urllib.request,urllib.error,hashlib,pathlib,time,shlex,socket
P=pathlib.Path
upload=P(sys.argv[1]);manifest=json.loads((upload/'release.json').read_text());release_id=manifest['release_id']
assert upload.is_absolute() and upload.resolve()==upload and upload.parent==P('/home/ubuntu') and upload.name.startswith('aurora-shared-gateway-upload-')
assert release_id and all(c.isalnum() or c in '-_.' for c in release_id)
win_base=P('/opt/aurora-gateway/current').resolve();assert str(win_base)==manifest['windows_previous_release']
mac_base=P('/opt/aurora-mac-gateway');mac_data=P('/var/lib/aurora-mac-gateway');mac_config=P('/etc/aurora-mac-gateway')
mac_unit=P('/etc/systemd/system/aurora-mac-gateway.service');drop=P('/etc/systemd/system/aurora-gateway.service.d/mac-federation.conf')
win_env=P('/etc/aurora-gateway/mac-federation.env');win_data=P('/var/lib/aurora-gateway')
for p in [mac_base,mac_data,mac_config,mac_unit,drop,win_env]:assert not os.path.lexists(p),f'Resource already exists: {p}'
assert subprocess.run(['getent','passwd','aurora-mac-gateway'],stdout=subprocess.DEVNULL).returncode!=0
sock=socket.socket();assert sock.connect_ex(('127.0.0.1',5285))!=0;sock.close()
def run(*args):return subprocess.check_output(args,text=True).strip()
def command(*args):subprocess.run(args,check=True,stdout=subprocess.DEVNULL)
def state(unit):return dict(l.split('=',1) for l in run('systemctl','show',unit,'-p','MainPID','-p','ExecMainStartTimestamp','-p','ActiveState').splitlines())
def sha(p):return hashlib.sha256(P(p).read_bytes()).hexdigest()
def http(port,path,method='GET',data=None,bearer=None,headers=None):
 h=dict(headers or {});h['Content-Type']='application/json'
 if bearer:h['Authorization']='Bearer '+bearer
 req=urllib.request.Request(f'http://127.0.0.1:{port}/{path}',None if data is None else json.dumps(data).encode(),h,method=method)
 with urllib.request.urlopen(req,timeout=10) as response:
  b=response.read();return json.loads(b) if b else None
def private(path,text):
 path.parent.mkdir(parents=True,exist_ok=True);path.write_text(text);path.chmod(0o600)
def env_values(path):
 result={}
 for line in path.read_text().splitlines():
  if not line.strip() or line.lstrip().startswith('#'):continue
  name,sep,value=line.partition('=')
  if sep:result[name.strip()]=''.join(shlex.split(value))
 return result
credentials=env_values(P('/etc/aurora-gateway/credentials.env'));win_key=credentials['AURORA_GATEWAY_ADMIN_KEY']
provider_status=http(5286,'admin/provider',bearer=win_key);assert provider_status['configured']
provider_file=win_data/'provider.json';raw=json.loads(provider_file.read_text()) if provider_file.exists() else {}
connections=[]
for connection in provider_status['connections']:
 existing=next((c for c in raw.get('connections',[]) if c['id']==connection['id']),None)
 key=existing.get('key') if existing is not None else raw.get('key',credentials.get('DEEPSEEK_API_KEY'))
 if connection['configured']:assert key,'Configured provider secret is unavailable'
 connections.append({k:connection.get(k) for k in ['id','name','upstream','model','format','efforts','context_window','max_output_tokens']}|{'key':key})
provider={'connections':connections,'light':provider_status['light'],'pro':provider_status['pro'],'updated_at':provider_status.get('updated_at'),'revision':provider_status.get('revision',0)}
protected={}
for folder in ['/etc/aurora-gateway','/etc/nginx','/etc/systemd/system/aurora-gateway.service.d']:
 for p in P(folder).rglob('*'):
  if p.is_file():protected[str(p)]=sha(p)
protected['/etc/systemd/system/aurora-gateway.service']=sha('/etc/systemd/system/aurora-gateway.service')
nginx_before=state('nginx.service');windows_before=state('aurora-gateway.service');assert windows_before['ActiveState']=='active'
backup=P('/var/backups/aurora-gateway')/('aurora-gateway-shared-'+release_id);assert not backup.exists();backup.mkdir(mode=0o700,parents=True)
private(backup/'previous-release.txt',str(win_base)+'\n')
private(backup/'protected-before.json',json.dumps(protected))
private(backup/'manifest.json',json.dumps(manifest,indent=2))
shutil.copytree('/etc/aurora-gateway',backup/'config');shutil.copy2('/etc/systemd/system/aurora-gateway.service',backup/'aurora-gateway.service')
win_release=P('/opt/aurora-gateway/releases')/('aurora-gateway-shared-'+release_id)
mac_release=mac_base/'releases'/release_id
def install_release(source,target):
 assert not target.exists();shutil.copytree(source,target)
 for p in target.rglob('*'):
  assert not p.is_symlink()
  p.chmod(0o755 if p.is_dir() else 0o644)
 target.chmod(0o755);(target/'Aurora.Gateway').chmod(0o755)
 assert (target/'Aurora.Gateway').read_bytes()[:4]==b'\x7fELF'
win_switched=False;mac_started=False;verification_token=None
def health(port):
 for _ in range(30):
  try:return http(port,'health')
  except (OSError,urllib.error.URLError):time.sleep(1)
 raise RuntimeError('Gateway did not become healthy')
try:
 install_release(upload/'windows',win_release);install_release(upload/'macos',mac_release)
 federation=secrets.token_urlsafe(32);maintenance=secrets.token_urlsafe(32)
 private(win_env,'AURORA_MAC_FEDERATION_KEY='+federation+'\n')
 drop.write_text('[Service]\nEnvironmentFile=/etc/aurora-gateway/mac-federation.env\n');drop.chmod(0o644)
 command('useradd','--system','--user-group','--home-dir','/nonexistent','--shell','/usr/sbin/nologin','aurora-mac-gateway')
 mac_data.mkdir(mode=0o700);mac_config.mkdir(mode=0o700)
 private(mac_config/'credentials.env','AURORA_GATEWAY_ADMIN_KEY='+maintenance+'\nAURORA_MAC_FEDERATION_KEY='+federation+'\n')
 private(mac_data/'provider.json',json.dumps(provider,separators=(',',':'))+'\n')
 command('chown','-R','aurora-mac-gateway:aurora-mac-gateway',str(mac_data))
 shutil.copy2(upload/'aurora-mac-gateway.service',mac_unit);mac_unit.chmod(0o644)
 def switch(target,link):
  temp=link.with_name(link.name+'.'+secrets.token_hex(8));temp.symlink_to(target);temp.replace(link)
 switch(mac_release,mac_base/'current')
 for _ in range(30):
  if all(t['reserved_tokens']==0 for t in http(5286,'admin/tokens',bearer=win_key)):break
  time.sleep(1)
 else:raise RuntimeError('Existing requests have not finished; no service switch performed')
 command('systemctl','stop','aurora-gateway.service')
 shutil.copytree(win_data,backup/'data')
 data_before={p.name:sha(p) for p in win_data.iterdir() if p.is_file() and p.name!='ledger.lock'}
 old_entries=json.loads((win_data/'tokens.json').read_text());assert all(not e['reservations'] for e in old_entries)
 private(backup/'data-before.json',json.dumps(data_before))
 switch(win_release,P('/opt/aurora-gateway/current'));win_switched=True
 command('systemctl','daemon-reload');command('systemctl','start','aurora-gateway.service')
 assert health(5286)['status']=='ok' and health(5284)['status']=='ok'
 assert all(sha(win_data/name)==digest for name,digest in data_before.items()),'Existing data changed during idle startup'
 mac_started=True;command('systemctl','enable','--now','aurora-mac-gateway.service')
 mac_health=health(5285);assert mac_health['platform']=='macos' and mac_health['identity_mode']=='shared' and mac_health['provider_configured']
 assert not any((mac_data/name).exists() for name in ['accounts.json','tokens.json','ledger.lock','api-keys.json'])
 verification_token=http(5286,'admin/tokens','POST',{'label':'Mac部署验证（0额度）','token_limit':0,'valid_days':1,'variants':['light','pro']},win_key)
 win_quota=http(5284,'v1/token',bearer=verification_token['token']);mac_quota=http(5285,'v1/token',bearer=verification_token['token'])
 assert win_quota==mac_quota and mac_quota['used_tokens']==0 and mac_quota['token_limit']==0
 resolved=http(5286,'internal/mac/resolve','POST',{},verification_token['token'],{'X-Aurora-Federation':federation});assert resolved['quota']==mac_quota
 http(5286,'admin/tokens/'+verification_token['info']['id'],'DELETE',bearer=win_key)
 for port in [5284,5285]:
  try:http(port,'v1/token',bearer=verification_token['token']);raise AssertionError('Revoked verification credential remained valid')
  except urllib.error.HTTPError as error:assert error.code==401
 verification_token=None
 current_entries={e['id']:e for e in json.loads((win_data/'tokens.json').read_text())}
 assert all(current_entries[e['id']]==e for e in old_entries),'Pre-existing quota records changed during verification'
 for name,digest in data_before.items():
  if name!='tokens.json':assert sha(win_data/name)==digest,'Non-quota account/key/provider data changed'
 assert all(sha(p)==digest for p,digest in protected.items()),'Existing service, provider or Nginx configuration changed'
 assert state('nginx.service')==nginx_before,'Nginx was restarted'
 after=state('aurora-gateway.service');assert after['ActiveState']=='active' and after['MainPID']!=windows_before['MainPID']
 receipt={'status':'deployed','release_id':release_id,'source':manifest,'windows_previous_release':str(win_base),'windows_release':str(win_release),
  'mac_release':str(mac_release),'backup':str(backup),'mac_service':state('aurora-mac-gateway.service'),'mac_health':mac_health,
  'windows_service_before':windows_before,'windows_service_after':after,'windows_5284_health':health(5284),'nginx_preserved':True,
  'preexisting_accounts_keys_provider_preserved':True,'preexisting_quota_records_preserved':True,'zero_quota_verification_revoked':True,
  'model_configuration_independent_copy':True,'shared_identity_verified':True,'charged_provider_calls':0}
 private(backup/'shared-deployment.json',json.dumps(receipt,indent=2)+'\n')
 print(json.dumps(receipt,sort_keys=True))
except Exception:
 if verification_token:
  try:http(5286,'admin/tokens/'+verification_token['info']['id'],'DELETE',bearer=win_key)
  except Exception:pass
 if mac_unit.exists():subprocess.run(['systemctl','disable','--now','aurora-mac-gateway.service'],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 foreign=any(e.get('foreign_operations') for e in json.loads((win_data/'tokens.json').read_text())) if (win_data/'tokens.json').exists() else False
 if win_switched and not foreign:
  command('systemctl','stop','aurora-gateway.service')
  # Never restore a stale ledger or account backup over live data.
  entries=json.loads((win_data/'tokens.json').read_text())
  if any('foreign_operations' in e for e in entries):
   for e in entries:e.pop('foreign_operations',None)
   temp=win_data/'tokens.rollback.tmp';private(temp,json.dumps(entries));command('chown','aurora-gateway:aurora-gateway',str(temp));temp.replace(win_data/'tokens.json')
  switch(win_base,P('/opt/aurora-gateway/current'));drop.unlink(missing_ok=True);win_env.unlink(missing_ok=True)
  command('systemctl','daemon-reload');command('systemctl','start','aurora-gateway.service');health(5284)
 elif not win_switched:
  drop.unlink(missing_ok=True);win_env.unlink(missing_ok=True);command('systemctl','daemon-reload');command('systemctl','start','aurora-gateway.service')
 failure={'status':'failed','windows_rollback_deferred_for_shared_receipts':bool(win_switched and foreign),'backup':str(backup)}
 private(backup/'shared-deployment-failed.json',json.dumps(failure))
 print(json.dumps(failure));raise RuntimeError('Shared deployment failed; inspect protected receipt. No credential contents were logged.') from None
