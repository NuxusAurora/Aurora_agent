import json
import unittest
from unittest.mock import patch

import httpx
from tests.test_portal_admin import OwnerReportsTests


class VersionReportsTests(unittest.TestCase):
    setUp = OwnerReportsTests.setUp
    tearDown = OwnerReportsTests.tearDown
    make_app = OwnerReportsTests.make_app
    seed = OwnerReportsTests.seed
    login = OwnerReportsTests.login
    post = OwnerReportsTests.post
    owner = OwnerReportsTests.owner

    def report(self, version, subject, status=200, **extra):
        async def identity(http, url, **kwargs):
            self.assertEqual(url, 'http://127.0.0.1:5286/v1/client-identity')
            self.assertEqual(kwargs['headers'], {'Authorization': 'Bearer fixture-desktop-credential'})
            return httpx.Response(status, json={'subject': subject})
        with patch('portal.portal_versions.httpx.AsyncClient.get', identity):
            return self.client.post('/api/v1/aurora/client-version', json=dict(version=version, **extra),
                headers={'Authorization': 'Bearer fixture-desktop-credential', 'Origin': self.settings.public_origin})

    def test_first_confirmation_semantic_upgrade_and_repeat_idempotency(self):
        self.owner()
        member = self.seed('version@example.com')
        self.assertEqual(self.report('2.0.9', member).json(), {'recorded': True})
        self.assertEqual(self.report('2.0.9', member).json(), {'recorded': False})
        self.time[0] += 1
        self.assertEqual(self.report('2.0.10', member).status_code, 200)
        self.time[0] += 1
        self.assertEqual(self.report('2.0.8', member).status_code, 200)
        result = self.client.get('/api/v1/owner/updates?q=VERSION&limit=2').json()
        self.assertEqual(result['total'], 3)
        self.assertEqual([(v['version'], v['previousVersion'], v['status']) for v in result['updates']],
                         [('2.0.8', '2.0.10', 'observed'), ('2.0.10', '2.0.9', 'updated')])
        first = self.client.get('/api/v1/owner/updates?offset=2').json()['updates'][0]
        self.assertEqual((first['status'], first['previousVersion']), ('first', None))
        self.assertNotIn('password', json.dumps(result))
        self.assertNotIn('token', json.dumps(result))
        self.assertEqual(self.client.get('/api/v1/owner/updates?q=%25').json()['total'], 0)

    def test_identity_failures_and_spoofing_do_not_create_events(self):
        member = self.seed()
        self.assertEqual(self.report('2.0.9', member, 401).status_code, 401)
        self.assertEqual(self.report('2.0.9', member, 503).status_code, 503)
        self.assertEqual(self.report('2.0.9', 'not-a-subject').status_code, 503)
        self.assertEqual(self.report('2.0.9', member, subject_id=member).status_code, 422)
        self.assertEqual(self.report('2.0.9', member, platform='mac').status_code, 422)
        self.assertEqual(self.client.post('/api/v1/aurora/client-version', json={'version': '2.0.9'},
            headers={'Origin': self.settings.public_origin}).status_code, 401)
        with self.db.transaction() as c:
            self.assertEqual(c.one("SELECT COUNT(*) AS n FROM audit_log WHERE event='aurora.version_confirmed'")['n'], 0)

    def test_pending_deleted_and_invalid_versions_rejected(self):
        pending = self.seed(verified=False)
        self.assertEqual(self.report('2.0.9', pending).status_code, 401)
        import uuid
        self.assertEqual(self.report('2.0.9', str(uuid.uuid4())).status_code, 401)
        for version in ('v2.0.9', '2.0', '2.00.9', '<script>', '2.0.999999'):
            self.assertEqual(self.report(version, pending).status_code, 422)

    def test_read_permissions_bounds_and_owner_revocation(self):
        self.assertEqual(self.client.get('/api/v1/owner/updates').status_code, 401)
        self.owner()
        for query in ('limit=0', 'limit=101', 'offset=-1', 'q=' + 'a'*255):
            self.assertEqual(self.client.get('/api/v1/owner/updates?' + query).status_code, 422)
        with self.db.transaction() as c:
            c.execute('DELETE FROM sessions WHERE user_id=?', (self.owner_id,))
        self.assertEqual(self.client.get('/api/v1/owner/updates').status_code, 401)

    def test_member_cannot_read_but_can_confirm_own_version(self):
        member = self.seed(); self.login()
        self.assertEqual(self.client.get('/api/v1/owner/updates').status_code, 403)
        self.assertEqual(self.report('2.0.9', member).status_code, 200)
