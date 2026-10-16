import json
from pathlib import Path
import unittest
from unittest.mock import patch
from tests.test_portal import PortalTests


class OwnerReportsTests(unittest.TestCase):
    setUp = PortalTests.setUp
    tearDown = PortalTests.tearDown
    make_app = PortalTests.make_app
    seed = PortalTests.seed
    login = PortalTests.login
    post = PortalTests.post

    def owner(self):
        self.seed(owner=True)
        self.login()

    def event(self, actor, path='xiaobai/20261014/Xiaobai-Linux.deb'):
        with self.db.transaction() as c:
            c.execute('INSERT INTO audit_log(id,actor_id,event,target_id,created_at) VALUES(?,?,?,?,?)',
                      (str(__import__('uuid').uuid4()), actor, 'download.requested', path, self.time[0]))

    def test_anonymous_and_member_cannot_read_reports(self):
        for endpoint in ('overview', 'users', 'downloads'):
            response = self.client.get('/api/v1/owner/' + endpoint)
            self.assertEqual(response.status_code, 401)
            self.assertEqual(response.headers['cache-control'], 'no-store')
        self.seed(); self.login()
        for endpoint in ('overview', 'users', 'downloads'):
            self.assertEqual(self.client.get('/api/v1/owner/' + endpoint).status_code, 403)

    def test_owner_totals_status_search_paging_no_secrets(self):
        self.owner()
        member = self.seed('member@example.com')
        self.seed('pending@example.com', verified=False)
        self.event(member); self.event(member)
        overview = self.client.get('/api/v1/owner/overview').json()
        self.assertEqual((overview['verifiedUsers'], overview['pendingUsers'], overview['downloadRequests'], overview['downloadUsers']), (2, 1, 2, 1))
        result = self.client.get('/api/v1/owner/users?q=MEMBER&limit=1').json()
        self.assertEqual(result['total'], 1)
        self.assertEqual(result['users'][0]['downloads'], 2)
        self.assertNotIn('password', json.dumps(result))
        self.assertNotIn('token', json.dumps(result))
        self.assertEqual(self.client.get('/api/v1/owner/users?status=pending').json()['total'], 1)
        self.assertEqual(self.client.get('/api/v1/owner/users?q=%25').json()['total'], 0)
        self.assertEqual(self.client.get('/api/v1/owner/users?offset=3').json()['users'], [])

    def test_download_filter_and_owner_revocation(self):
        self.owner()
        member = self.seed('member@example.com')
        self.event(member); self.event(member, 'aurora/windows/1.0.9/Aurora-win-x64.exe')
        result = self.client.get('/api/v1/owner/downloads?product=aurora&q=member&limit=1').json()
        self.assertEqual(result['total'], 1)
        self.assertEqual(result['downloads'][0]['email'], 'member@example.com')
        with self.db.transaction() as c:
            c.execute('DELETE FROM sessions WHERE user_id=?', (self.owner_id,))
        self.assertEqual(self.client.get('/api/v1/owner/downloads').status_code, 401)

    def test_bounds(self):
        self.owner()
        for path in ('users?limit=0', 'users?limit=101', 'users?offset=-1', 'users?status=bad', 'downloads?product=bad', 'downloads?q='+'a'*255):
            self.assertEqual(self.client.get('/api/v1/owner/'+path).status_code, 422)

    def test_real_download_route_records_only_authorized_existing_files(self):
        root = Path(self.temp.name) / 'files'
        file = root / 'downloads/xiaobai/20261014/Xiaobai-Linux.deb'
        file.parent.mkdir(parents=True)
        file.write_bytes(b'fixture download bytes')
        def mapped(value):
            return root
        with patch('portal.aurora_sso.Path', side_effect=mapped):
            self.assertEqual(self.client.get('/downloads/xiaobai/20261014/Xiaobai-Linux.deb').status_code, 401)
            member = self.seed(); self.login()
            response = self.client.get('/downloads/xiaobai/20261014/Xiaobai-Linux.deb')
            self.assertEqual(response.status_code, 200)
            self.assertEqual(response.content, b'fixture download bytes')
            self.assertEqual(self.client.get('/downloads/no-file').status_code, 404)
            file.unlink()
            self.assertEqual(self.client.get('/downloads/xiaobai/20261014/Xiaobai-Linux.deb').status_code, 503)
        with self.db.transaction() as c:
            events = c.all("SELECT * FROM audit_log WHERE event='download.requested'")
        self.assertEqual(len(events), 1)
        self.assertEqual(events[0]['actor_id'], member)

    def test_pending_session_rejected_before_recording(self):
        uid = self.seed(); self.login()
        with self.db.transaction() as c:
            c.execute('UPDATE users SET verified_at=NULL WHERE id=?', (uid,))
        self.assertEqual(self.client.get('/downloads/aurora/windows').status_code, 401)
        self.assertEqual(self.client.get('/api/v1/owner/users').status_code, 401)
        with self.db.transaction() as c:
            self.assertEqual(c.one("SELECT COUNT(*) AS n FROM audit_log WHERE event='download.requested'")['n'], 0)

    def test_aurora_download_resolves_version_and_records_each_request(self):
        root = Path(self.temp.name) / 'updates'
        file = root / '1.0.9/Aurora-win-x64.exe'
        file.parent.mkdir(parents=True)
        file.write_bytes(b'aurora fixture')
        (root/'latest.json').write_text(json.dumps({'tag_name':'v1.0.9'}))
        self.seed(); self.login()
        with patch('portal.aurora_sso.Path', return_value=root):
            for _ in range(2):
                response = self.client.get('/downloads/aurora/windows')
                self.assertEqual(response.status_code, 200)
                self.assertEqual(response.content, b'aurora fixture')
            (root/'latest.json').write_text(json.dumps({'tag_name':'../bad'}))
            self.assertEqual(self.client.get('/downloads/aurora/windows').status_code, 503)
        with self.db.transaction() as c:
            events = c.all("SELECT target_id FROM audit_log WHERE event='download.requested'")
        self.assertEqual(len(events), 2)
        self.assertTrue(all(x['target_id']=='aurora/windows/1.0.9/Aurora-win-x64.exe' for x in events))


if __name__ == '__main__':
    unittest.main()
