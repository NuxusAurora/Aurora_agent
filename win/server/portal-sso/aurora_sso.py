"""Same-origin portal session gateway for Aurora; no credential persistence."""
import base64
import hashlib
import hmac
import json
import os
import ipaddress
from pathlib import Path
import re
from urllib.parse import urlencode

import httpx
from fastapi import Request
from fastapi.responses import FileResponse, JSONResponse, RedirectResponse, Response
from pydantic import BaseModel, ConfigDict, Field
from .security import password_valid

class BindInput(BaseModel):
    model_config = ConfigDict(extra='forbid')
    username: str = Field(min_length=1, max_length=64)
    password: str = Field(min_length=1, max_length=128, repr=False)

class EnterInput(BaseModel):
    model_config = ConfigDict(extra='forbid')
    target: str = Field(pattern=r'^(client|admin)$')
    request: str | None = Field(default=None, pattern=r'^[A-Za-z0-9_-]{43}$')

class SpaceCheck(BaseModel):
    model_config = ConfigDict(extra='forbid')
    subject: str = Field(pattern=r'^[0-9a-f-]{36}$')
    password: str | None = Field(default=None, min_length=1, max_length=128, repr=False)

def install(app, settings, db, session, rate, Problem, *, clock):
    key = os.environ.get('AURORA_PORTAL_BRIDGE_KEY', '')
    upstream = 'http://127.0.0.1:5286'

    @app.post('/api/v1/internal/aurora/identity')
    def space_check(value: SpaceCheck, request: Request):
        supplied = request.headers.get('x-aurora-portal-bridge', '')
        if len(key) < 43 or not request.client or not ipaddress.ip_address(request.client.host).is_loopback or not hmac.compare_digest(supplied, key):
            raise Problem(403, 'BRIDGE_REQUIRED', '拒绝该请求。')
        with db.transaction() as c:
            user = c.one('SELECT * FROM users WHERE id=?', (value.subject,))
        if not user or not user['verified_at'] or not user['password_hash']:
            raise Problem(401, 'SPACE_IDENTITY', '空间账号已失效。')
        if value.password is not None:
            rate(request, 'aurora_password', 5, 300, value.subject)
            if not password_valid(value.password, user['password_hash']):
                raise Problem(401, 'SPACE_PASSWORD', '密码不正确。')
        administrator = bool(settings.owner_user_id and user['id'] == settings.owner_user_id)
        # An opaque version, never a password hash. Password/role changes revoke old credentials.
        version = hmac.new(settings.app_secret.encode(),
            ('aurora-version:' + user['password_hash'] + ':' + str(administrator)).encode(), hashlib.sha256).hexdigest()
        return {'subject':user['id'], 'version':version, 'username':user['nickname'], 'administrator':administrator}

    def identity(request, csrf=False, verified=True):
        with db.transaction() as c:
            _, user = session(request, c, csrf=csrf, required=True, verified=verified)
        raw = request.cookies.get('__Host-portal', '')
        digest = hmac.new(settings.app_secret.encode(), ('aurora-sso:' + raw).encode(), hashlib.sha256).digest()
        return {'subject': user['id'], 'session': base64.urlsafe_b64encode(digest).decode().rstrip('=')}

    async def bridge(method, payload):
        if len(key) < 43:
            raise Problem(503, 'AURORA_UNAVAILABLE', 'Aurora连接暂未开放。')
        try:
            async with httpx.AsyncClient(timeout=10, follow_redirects=False, trust_env=False) as http:
                response = await http.post(upstream + '/internal/portal-sso/' + method, json=payload,
                    headers={'X-Aurora-Portal-Bridge': key})
        except httpx.HTTPError:
            raise Problem(503, 'AURORA_UNAVAILABLE', '暂时无法连接 Aurora。')
        if response.status_code >= 400:
            code = 'AURORA_REQUEST_FAILED'
            try:
                value = response.json()
                code = value.get('code', code)
            except ValueError:
                pass
            messages = {'portal_binding':'请先绑定或重新验证 Aurora 账号。', 'portal_binding_conflict':'账号已绑定，不能替换其他账号。',
                'portal_admin':'需要 Aurora 管理员权限。', 'login_failed':'Aurora账号或密码不正确。'}
            raise Problem(response.status_code if response.status_code in (400,401,403,409,429) else 503,
                code, messages.get(code, 'Aurora请求未完成，请稍后重试。'))
        return response

    async def status_for(request, csrf=False):
        current = identity(request, csrf=csrf)
        response = await bridge('status', current)
        return current, response.json()

    @app.get('/api/v1/aurora/status')
    async def status(request: Request):
        _, result = await status_for(request)
        return result

    @app.post('/api/v1/aurora/bind')
    async def bind(value: BindInput, request: Request):
        identity(request, csrf=True)
        raise Problem(410, 'SPACE_ONLY', '请使用Aurora空间账号。')

    @app.post('/api/v1/aurora/enter')
    async def enter(value: EnterInput, request: Request):
        current, state = await status_for(request, csrf=True)
        if not state.get('bound'):
            raise Problem(409, 'portal_binding', '请先绑定 Aurora 账号。')
        if value.target == 'admin' and not state.get('administrator'):
            raise Problem(403, 'portal_admin', '需要 Aurora 管理员权限。')
        result = await bridge('ticket', dict(current, target=value.target, request=value.request))
        return {'redirect': '/aurora/sso?' + urlencode({'code': result.json()['code']})}

    @app.get('/aurora/sso')
    async def consume(request: Request, code: str):
        current = identity(request)
        if not re.fullmatch(r'[A-Za-z0-9_-]{43}', code):
            raise Problem(400, 'INVALID_CODE', '授权已失效，请重试。')
        result = await bridge('consume', dict(current, code=code))
        location = result.json()['redirect']
        if location != '/admin/' and not re.fullmatch(r'/client/(?:\?request=[A-Za-z0-9_-]{43})?', location):
            raise Problem(503, 'AURORA_REQUEST_FAILED', '授权目标无效。')
        response = RedirectResponse(location, status_code=303, headers={'Cache-Control':'no-store', 'Referrer-Policy':'no-referrer'})
        for cookie in result.headers.get_list('set-cookie'):
            response.headers.append('set-cookie', cookie)
        return response

    def login_location(request, target):
        params = {'aurora_target': target}
        pending = request.query_params.get('request')
        if pending and re.fullmatch(r'[A-Za-z0-9_-]{43}', pending):
            params['aurora_request'] = pending
        return '/?' + urlencode(params)

    async def proxy(request, area, path):
        if not re.fullmatch(r'[A-Za-z0-9/_\.\-]*', path) or '..' in path or path.startswith('/'):
            raise Problem(404, 'NOT_FOUND', '页面不存在。')
        if area == 'admin' and path in ('login-ticket','setup-status','setup','bootstrap','login'):
            raise Problem(404, 'NOT_FOUND', '页面不存在。')
        try:
            _, state = await status_for(request)
        except Problem as error:
            if request.method == 'GET' and path == '' and error.status in (401,403):
                return RedirectResponse(login_location(request, area), status_code=303)
            raise
        if not state.get('bound'):
            if request.method == 'GET' and path == '':
                return RedirectResponse(login_location(request, area), status_code=303)
            raise Problem(409, 'portal_binding', '请先绑定 Aurora 账号。')
        if area == 'admin' and not state.get('administrator'):
            raise Problem(403, 'portal_admin', '需要 Aurora 管理员权限。')
        if request.method not in ('GET','HEAD') and request.headers.get('origin') != settings.public_origin:
            raise Problem(403, 'ORIGIN_REJECTED', '拒绝跨站请求。')
        headers = {'Cookie':request.headers.get('cookie',''), 'Origin':upstream,
            'X-CSRF-Token':request.headers.get('x-csrf-token',''), 'X-Aurora-CSRF':request.headers.get('x-aurora-csrf',''),
            'Content-Type':request.headers.get('content-type','application/json')}
        # The user's role and browser cookie must agree on every request.
        async with httpx.AsyncClient(timeout=30, follow_redirects=False, trust_env=False) as http:
            who = await http.get(upstream + '/' + area + '/session', headers=headers)
            if who.status_code != 200 or not state.get('account_id') or who.json().get('account_id') != state['account_id']:
                if request.method == 'GET' and path == '':
                    return RedirectResponse(login_location(request, area), status_code=303)
                raise Problem(401, 'AURORA_SESSION_REQUIRED', '请从Aurora空间重新进入。')
            url = upstream + '/' + area + ('/' + path if path else '/')
            if request.url.query:
                url += '?' + request.url.query
            result = await http.request(request.method, url, headers=headers, content=await request.body())
        content = result.content
        if area == 'client' and path == '' and result.status_code == 200:
            content = content.replace(b'/admin/logo.svg', b'/auth/logo.svg')
            # Keep the public trial notice visible until the embedded gateway page is upgraded.
            content = content.replace('<h3>支付未接入</h3>'.encode(),
                '<h3>暂未开放 Token 购买</h3>'.encode(), 1)
            contact = '<p class="subtle">如需试用，请联系 <a href="mailto:jacky2007a@outlook.com">jacky2007a@outlook.com</a>。</p>'.encode()
            recharge_button = b'<button class="primary wide" disabled>\xe5\x9c\xa8\xe7\xba\xbf\xe5\x85\x85\xe5\x80\xbc</button>'
            if b'mailto:jacky2007a@outlook.com' not in content:
                content = content.replace(recharge_button, contact + recharge_button, 1)
        if area in ('client', 'admin') and path == '' and result.status_code == 200:
            # The portal owns navigation back to the space, not gateway identity.
            content = content.replace(b'</nav>',
                '<a class="nav-item" href="/#showcase">返回 Aurora 空间</a></nav>'.encode(), 1)
        response = Response(content, status_code=result.status_code,
            headers={k:v for k,v in result.headers.items() if k.lower() in ('content-type','content-security-policy','x-content-type-options','referrer-policy')})
        response.headers['Cache-Control'] = 'no-store'
        for cookie in result.headers.get_list('set-cookie'):
            response.headers.append('set-cookie', cookie)
        return response

    @app.api_route('/admin/{path:path}', methods=['GET','HEAD','POST','PUT','PATCH','DELETE'])
    async def admin_proxy(path: str, request: Request):
        return await proxy(request, 'admin', path)

    @app.api_route('/client/{path:path}', methods=['GET','HEAD','POST','PUT','PATCH','DELETE'])
    async def client_proxy(path: str, request: Request):
        return await proxy(request, 'client', path)

    @app.get('/admin')
    async def admin_root():
        return RedirectResponse('/admin/', status_code=307)

    @app.get('/client')
    async def client_root():
        return RedirectResponse('/client/', status_code=307)

    @app.get('/auth/{path:path}')
    async def old_auth(path: str, request: Request):
        if re.fullmatch(r'[a-z-]+\.(?:js|css|mjs)', path) or path == 'logo.svg':
            async with httpx.AsyncClient(timeout=10, trust_env=False) as http:
                result = await http.get(upstream + ('/admin/logo.svg' if path == 'logo.svg' else '/auth/' + path))
            return Response(result.content, result.status_code, headers={'Content-Type':result.headers.get('content-type','text/plain'), 'Cache-Control':'no-store'})
        return RedirectResponse(login_location(request, 'client'), status_code=303)

    @app.get('/downloads/{path:path}')
    async def download(path: str, request: Request):
        identity(request, verified=False)
        allowed = {'xiaobai/20261014/Xiaobai-Windows-Setup.exe':'Xiaobai-Windows-Setup.exe', 'xiaobai/20261014/Xiaobai-Linux.deb':'Xiaobai-Linux.deb', 'mp3cut/20261015/MP3Cut-Windows-x64-portable.zip':'MP3Cut-Windows-x64-portable.zip', 'fold-castle/0.316.0/Fold-Castle-0.316.0-Windows-x64-Setup.exe':'Fold-Castle-0.316.0-Windows-x64-Setup.exe', 'yuanqi/1.0.1023/YuanQi-Setup-1.0.1023-x64.msi':'YuanQi-Setup-1.0.1023-x64.msi'}
        if path == 'aurora/windows':
            base = Path('/opt/aurora-updates/windows')
            metadata = json.loads((base/'latest.json').read_text())
            version = metadata['tag_name'].removeprefix('v')
            if not re.fullmatch(r'\d+\.\d+\.\d+', version):
                raise Problem(503, 'DOWNLOAD_UNAVAILABLE', '下载暂不可用。')
            file = base/version/f'Aurora-Setup-{version}-win-x64.exe'
            if not file.is_file():
                raise Problem(503, 'DOWNLOAD_UNAVAILABLE', '下载暂不可用。')
            return FileResponse(file, filename=file.name)
        if path not in allowed:
            raise Problem(404, 'NOT_FOUND', '文件不存在。')
        base = Path('/var/www/nuxus-homepage/cn-current').resolve()
        file = base/'downloads'/path
        return FileResponse(file, filename=allowed[path])
