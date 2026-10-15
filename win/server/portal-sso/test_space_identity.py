"""Authority contract: real isolated database and password verifier, no production writes."""
import unittest
from unittest.mock import patch
from fastapi.testclient import TestClient
from tests.test_portal import PortalTests
from portal.security import password_hash

class SpaceTests(unittest.TestCase):
    make_app=PortalTests.make_app
    post=PortalTests.post
    seed=PortalTests.seed
    login=PortalTests.login
    def setUp(self):
        self.env=patch.dict('os.environ',{'AURORA_PORTAL_BRIDGE_KEY':'s'*43});self.env.start();self.addCleanup(self.env.stop)
        PortalTests.setUp(self);self.addCleanup(self.temp.cleanup)
    def check_identity(self,subject,password=None,key='s'*43,remote='127.0.0.1'):
        with TestClient(self.app,base_url=self.settings.public_origin,client=(remote,12345)) as client:
            return client.post('/api/v1/internal/aurora/identity',json={'subject':subject,'password':password},
                headers={'Origin':self.settings.public_origin,'X-Aurora-Portal-Bridge':key})
    def test_authority_and_password_reset_version(self):
        self.seed();self.login()
        subject=self.client.get('/api/v1/session').json()['user']['id']
        result=self.check_identity(subject);self.assertEqual(result.status_code,200,result.text)
        value=result.json();self.assertFalse(value['administrator']);self.assertEqual(len(value['version']),64)
        self.assertNotIn('password_hash',result.text)
        self.assertEqual(self.check_identity(subject,'wrongpass').status_code,401)
        with self.app.state.db.transaction() as c:
            c.execute('UPDATE users SET password_hash=? WHERE id=?',(password_hash('Eight888'),subject))
        new=self.check_identity(subject,'Eight888');self.assertEqual(new.status_code,200,new.text)
        self.assertNotEqual(value['version'],new.json()['version'])
    def test_bridge_auth_and_deleted_pending_identity(self):
        self.seed();self.login();subject=self.client.get('/api/v1/session').json()['user']['id']
        self.assertEqual(self.check_identity(subject,key='x'*43).status_code,403)
        self.assertEqual(self.check_identity(subject,remote='203.0.113.1').status_code,403)
        with self.app.state.db.transaction() as c:c.execute('UPDATE users SET verified_at=NULL WHERE id=?',(subject,))
        self.assertEqual(self.check_identity(subject).status_code,401)
        self.assertEqual(self.check_identity('00000000-0000-0000-0000-000000000000').status_code,401)
    def test_owner_is_the_only_admin_source(self):
        self.seed(owner=True);self.login();subject=self.client.get('/api/v1/session').json()['user']['id']
        self.assertTrue(self.check_identity(subject).json()['administrator'])

if __name__=='__main__':unittest.main()
