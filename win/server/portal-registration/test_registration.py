import re
import unittest
from fastapi.testclient import TestClient
from tests import test_portal as fixtures
from portal.security import digest

class RegistrationTests(unittest.TestCase):
    setUp=fixtures.PortalTests.setUp
    tearDown=fixtures.PortalTests.tearDown
    make_app=fixtures.PortalTests.make_app
    post=fixtures.PortalTests.post
    seed=fixtures.PortalTests.seed
    login=fixtures.PortalTests.login
    deliver=fixtures.PortalTests.deliver

    def signup(self,email='pending@example.com'):
        response=self.post('/auth/signup',{'email':email,'nickname':'Pending'})
        self.assertEqual(response.status_code,202,response.text)
        return response

    def verification(self):
        self.deliver()
        return re.search(r'#token=(\S+)',self.mail.messages[-1]['body']).group(1)

    def test_pending_has_no_password_and_cannot_login_or_sso(self):
        self.signup()
        with self.db.transaction() as c:
            user=c.one('SELECT * FROM users WHERE email=?',('pending@example.com',))
            self.assertIsNone(user['verified_at'])
            self.assertEqual(user['password_hash'],'!pending-registration!')
        self.assertEqual(self.login('pending@example.com').status_code,401)
        self.assertIsNone(self.client.get('/api/v1/session').json()['user'])
        for route in ['/api/v1/aurora/status','/client/session','/admin/session','/downloads/aurora/windows']:
            self.assertEqual(self.client.get(route).status_code,401,route)

    def test_registration_password_is_only_accepted_at_confirmation(self):
        csrf=self.client.get('/api/v1/session').json()['csrfToken']
        response=self.client.post('/api/v1/auth/signup',json={'email':'pending@example.com','nickname':'P','password':'not-accepted-here'},headers={'Origin':self.settings.public_origin,'X-CSRF-Token':csrf})
        self.assertEqual(response.status_code,422)
        self.signup();token=self.verification()
        self.assertEqual(self.post('/auth/verify-email',{'token':token}).status_code,422)
        self.assertEqual(self.post('/auth/verify-email',{'token':token,'password':'short'}).status_code,422)
        self.assertEqual(self.post('/auth/verify-email',{'token':token,'password':'eight888'}).status_code,200)
        self.assertEqual(self.post('/auth/login',{'email':'pending@example.com','password':'eight888'}).status_code,200)

    def test_cross_device_confirmation_and_token_replay(self):
        self.signup();token=self.verification()
        phone=TestClient(self.app,base_url=self.settings.public_origin)
        response=self.post('/auth/verify-email',{'token':token,'password':'PhoneFirstPassword!234'},phone)
        self.assertEqual(response.status_code,200,response.text)
        self.assertEqual(self.post('/auth/verify-email',{'token':token,'password':'OtherPassword!234'}).status_code,400)
        self.assertEqual(self.post('/auth/login',{'email':'pending@example.com','password':'PhoneFirstPassword!234'},phone).status_code,200)

    def test_legacy_pending_session_is_not_a_logged_in_account(self):
        uid=self.seed('pending@example.com',verified=False)
        raw='legacy-pending-fixture'
        with self.db.transaction() as c:
            c.execute('INSERT INTO sessions(token_hash,user_id,created_at,expires_at,last_seen,authenticated_at) VALUES(?,?,?,?,?,?)',
                (digest(raw),uid,self.time[0],self.time[0]+3600,self.time[0],self.time[0]))
        self.client.cookies.set('__Host-portal',raw,domain='portal.test',path='/')
        self.assertEqual(self.client.get('/api/v1/aurora/status').status_code,401)
        self.assertIsNone(self.client.get('/api/v1/session').json()['user'])

    def test_existing_verified_account_password_unchanged(self):
        self.seed('existing@example.com')
        with self.db.transaction() as c: before=c.one('SELECT * FROM users WHERE email=?',('existing@example.com',))
        self.signup('existing@example.com')
        self.assertIsNone(self.deliver())
        self.assertEqual(self.login('existing@example.com').status_code,200)
        with self.db.transaction() as c: after=c.one('SELECT * FROM users WHERE email=?',('existing@example.com',))
        self.assertEqual(before['password_hash'],after['password_hash'])
        self.assertEqual(before['verified_at'],after['verified_at'])

    def test_expired_confirmation_keeps_pending(self):
        self.signup();token=self.verification();self.time[0]+=3601
        self.assertEqual(self.post('/auth/verify-email',{'token':token,'password':'ExpiredPassword!234'}).status_code,400)
        with self.db.transaction() as c: self.assertIsNone(c.one('SELECT verified_at FROM users')['verified_at'])

if __name__=='__main__':unittest.main()
