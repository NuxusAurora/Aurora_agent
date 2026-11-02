"""Isolated portal database + simulated private gateway, never production accounts."""
import unittest
from unittest.mock import patch
import httpx
from fastapi.testclient import TestClient
from tests.test_portal import PortalTests

class SsoTests(unittest.TestCase):
    make_app = PortalTests.make_app
    post = PortalTests.post
    seed = PortalTests.seed
    login = PortalTests.login

    def setUp(self):
        self.bound = True
        self.admin = False
        self.gateway_user = 'aurora_user'
        self.gateway_id = 'fixture-account'
        self.seen = []
        original = httpx.AsyncClient
        self.env = patch.dict('os.environ', {'AURORA_PORTAL_BRIDGE_KEY':'s'*43})
        self.env.start()
        self.http = patch('portal.aurora_sso.httpx.AsyncClient', side_effect=lambda **kw: original(transport=httpx.MockTransport(self.gateway), **kw))
        self.http.start()
        self.addCleanup(self.env.stop)
        self.addCleanup(self.http.stop)
        PortalTests.setUp(self)
        self.addCleanup(self.temp.cleanup)

    def gateway(self, request):
        self.seen.append(request)
        path = request.url.path
        if path.startswith('/internal/'):
            self.assertEqual(request.headers['x-aurora-portal-bridge'], 's'*43)
            if path.endswith('/status') or path.endswith('/bind'):
                if path.endswith('/bind'): self.bound=True
                return httpx.Response(200,json={'bound':self.bound,'account_id':'fixture-account','username':'aurora_user','administrator':self.admin})
            if path.endswith('/ticket'):
                return httpx.Response(200,json={'code':'C'*43})
            if path.endswith('/consume'):
                return httpx.Response(200,json={'redirect':'/client/'},headers={'set-cookie':'aurora_client=fixture; Secure; HttpOnly; Path=/'})
        if path.startswith(('/client/', '/admin/')):
            if 'aurora_client=fixture' not in request.headers.get('cookie',''):
                return httpx.Response(401,json={'code':'session_required'})
            if path.startswith('/admin/') and not self.admin:
                return httpx.Response(403,json={'code':'admin_required'})
        if path.endswith('/session'):
            return httpx.Response(200,json={'account_id':self.gateway_id,'username':self.gateway_user,'csrf':'native-csrf'})
        if path in ('/client/', '/admin/'):
            return httpx.Response(200,text='<html><nav></nav><section id="page-recharge"><h3>支付未接入</h3><button class="primary wide" disabled>在线充值</button></section><script src="/auth/client.js"></script><img src="/admin/logo.svg"></html>',headers={'content-type':'text/html','content-security-policy':"default-src 'none'; script-src 'self'; style-src 'self'"})
        return httpx.Response(200,json={'ok':True})

    def signin(self, verified=True, owner=False):
        self.seed(verified=verified,owner=owner)
        self.assertEqual(self.login().status_code,200 if verified else 401)

    def test_guest_denied_and_legacy_login_unified(self):
        for path in ['/api/v1/aurora/status','/client/session','/admin/session','/downloads/aurora/windows']:
            self.assertEqual(self.client.get(path).status_code,401,path)
        self.assertEqual(self.post('/aurora/bind',{'username':'x','password':'secret'}).status_code,401)
        self.assertEqual(self.client.get('/auth/desktop?request='+'R'*43,follow_redirects=False).headers['location'],'/?aurora_target=client&aurora_request='+'R'*43)
        self.assertEqual([r.url.path for r in self.seen],['/client/session','/admin/session'])

    def test_windows_download_is_standard_installer(self):
        import json
        import tempfile
        from pathlib import Path
        self.signin()
        with tempfile.TemporaryDirectory() as root:
            base = Path(root)
            (base/'latest.json').write_text(json.dumps({'tag_name':'v2.0.10'}))
            (base/'2.0.10').mkdir()
            installer = base/'2.0.10'/'Aurora-Setup-2.0.10-win-x64.exe'
            installer.write_bytes(b'installer-fixture')
            with patch('portal.aurora_sso.Path', return_value=base):
                response = self.client.get('/downloads/aurora/windows')
                self.assertEqual(response.status_code, 200)
                self.assertEqual(response.content, b'installer-fixture')
                self.assertIn(installer.name, response.headers['content-disposition'])
                installer.unlink()
                self.assertEqual(self.client.get('/downloads/aurora/windows').status_code, 503)
                (base/'latest.json').write_text(json.dumps({'tag_name':'v../../invalid'}))
                self.assertEqual(self.client.get('/downloads/aurora/windows').status_code, 503)

    def test_verified_space_identity_and_no_binding(self):
        self.signin()
        self.assertEqual(self.post('/aurora/bind',{'username':'x','password':'secret','subject':'spoof'}).status_code,422)
        self.assertEqual(self.client.post('/api/v1/aurora/bind',json={'username':'x','password':'secret'},headers={'Origin':self.settings.public_origin}).status_code,403)
        self.assertEqual(self.post('/aurora/bind',{'username':'x','password':'secret'}).status_code,410)
        result=self.client.get('/api/v1/aurora/status')
        self.assertEqual(result.status_code,200,result.text)
        import json
        sent=json.loads(self.seen[-1].content)
        self.assertEqual(len(sent['session']),43)
        self.assertEqual(sent['subject'],self.client.get('/api/v1/session').json()['user']['id'])

    def test_unverified_and_stale_auth_denied(self):
        self.signin(verified=False)
        self.assertEqual(self.client.get('/api/v1/aurora/status').status_code,401)
        self.assertEqual(self.post('/aurora/bind',{'username':'x','password':'secret'}).status_code,401)

    def test_legacy_binding_unavailable_even_after_login(self):
        self.signin();self.time[0]+=901
        self.assertEqual(self.post('/aurora/bind',{'username':'x','password':'secret'}).status_code,410)

    def test_admin_entry_uses_live_portal_session_without_login_age_limit(self):
        self.signin(owner=True);self.admin=True
        authenticated_at=self.time[0]
        for age in (899,900,901,1800,2700,3600):
            with self.subTest(login_age=age):
                self.time[0]=authenticated_at+age
                response=self.post('/aurora/enter',{'target':'admin'})
                self.assertEqual(response.status_code,200,response.text)
                self.assertEqual(response.json()['redirect'],'/aurora/sso?code='+'C'*43)
                import json
                self.assertEqual(json.loads(self.seen[-1].content)['target'],'admin')

    def test_old_portal_session_still_requires_current_admin_role_and_csrf(self):
        self.signin(owner=True);self.time[0]+=901
        response=self.post('/aurora/enter',{'target':'admin'})
        self.assertEqual(response.status_code,403)
        self.assertEqual(response.json()['error']['code'],'portal_admin')
        self.admin=True
        response=self.client.post('/api/v1/aurora/enter',json={'target':'admin'},
            headers={'Origin':self.settings.public_origin,'X-CSRF-Token':'invalid'})
        self.assertEqual(response.status_code,403)
        self.assertEqual(response.json()['error']['code'],'CSRF_REJECTED')
        self.assertFalse(any(request.url.path.endswith('/ticket') for request in self.seen))

    def test_admin_entry_rejects_expired_and_logged_out_portal_sessions(self):
        self.signin(owner=True);self.admin=True;self.time[0]+=901
        self.assertEqual(self.post('/aurora/enter',{'target':'admin'}).status_code,200)
        self.assertEqual(self.post('/auth/logout',{}).status_code,200)
        self.assertEqual(self.post('/aurora/enter',{'target':'admin'}).status_code,401)
        self.assertEqual(self.login().status_code,200)
        with self.db.transaction() as c:
            c.execute('UPDATE sessions SET expires_at=?',(self.time[0]-1,))
        self.assertEqual(self.post('/aurora/enter',{'target':'admin'}).status_code,401)

    def test_sso_cookie_csp_and_independent_business_identity(self):
        self.signin();self.bound=True
        result=self.post('/aurora/enter',{'target':'client','request':'R'*43})
        self.assertEqual(result.json()['redirect'],'/aurora/sso?code='+'C'*43)
        response=self.client.get(result.json()['redirect'],follow_redirects=False)
        self.assertEqual(response.status_code,303)
        self.assertIn('HttpOnly',response.headers['set-cookie'])
        response=self.client.get('/client/')
        self.assertIn("script-src 'self'",response.headers['content-security-policy'])
        self.assertIn('/auth/logo.svg',response.text)
        self.assertIn('暂未开放 Token 购买', response.text)
        self.assertIn('mailto:jacky2007a@outlook.com', response.text)
        self.assertIn('disabled>在线充值</button>', response.text)
        self.gateway_id='other-id'
        self.seen.clear()
        with patch.object(self.db,'transaction',side_effect=RuntimeError('authority offline')):
            result=self.client.get('/client/session')
        self.assertEqual(result.status_code,200)
        self.assertEqual(result.json()['account_id'],'other-id')
        self.assertEqual([r.url.path for r in self.seen],['/client/session'])

    def test_business_role_and_cookie_are_owned_by_the_gateway(self):
        self.signin(owner=True);self.bound=True
        self.client.cookies.set('aurora_client','fixture')
        self.assertEqual(self.post('/aurora/enter',{'target':'admin'}).status_code,403)
        self.assertEqual(self.client.get('/admin/session').status_code,403)
        self.admin=True
        self.assertEqual(self.client.get('/admin/session').status_code,200)
        self.assertEqual(self.client.get('/admin/login-ticket').status_code,404)
        self.assertEqual(self.post('/auth/logout',{}).status_code,200)
        self.assertEqual(self.client.get('/admin/session').status_code,200)
        self.assertEqual(self.client.get('/client/session').status_code,200)
        self.client.cookies.delete('aurora_client')
        self.assertEqual(self.client.get('/client/session').status_code,401)

    def test_proxy_origin_and_csrf_are_separate(self):
        self.signin();self.bound=True
        self.client.cookies.set('aurora_client','fixture')
        response=self.client.put('/client/reminder',json={},headers={'Origin':'https://evil.test','X-CSRF-Token':'native-csrf'})
        self.assertEqual(response.status_code,403)
        response=self.client.put('/client/reminder',json={},headers={'Origin':self.settings.public_origin,'X-CSRF-Token':'native-csrf'})
        self.assertEqual(response.status_code,200)
        self.assertEqual(self.seen[-1].headers['origin'],'http://127.0.0.1:5286')
        self.assertEqual(self.seen[-1].headers['x-csrf-token'],'native-csrf')
        self.assertNotIn('authorization',self.seen[-1].headers)

    def test_account_pages_have_fixed_space_return(self):
        self.signin(owner=True);self.admin=True
        self.client.cookies.set('aurora_client','fixture')
        for path in ('/client/', '/admin/'):
            response=self.client.get(path)
            self.assertEqual(response.status_code,200)
            self.assertIn('href="/#showcase">返回 Aurora 空间</a>',response.text)
            self.assertEqual(response.headers['cache-control'],'no-store')

if __name__ == '__main__': unittest.main()
