import json
from pathlib import Path
import unittest
from tests.test_portal import PortalTests
from reset_test_accounts import clear_database, TABLES

class ResetTests(unittest.TestCase):
    make_app=PortalTests.make_app
    post=PortalTests.post
    seed=PortalTests.seed
    login=PortalTests.login
    def setUp(self):
        PortalTests.setUp(self);self.addCleanup(self.temp.cleanup)
    def test_reset_removes_identity_and_sessions_preserves_schema(self):
        self.seed();self.login()
        backup=Path(self.temp.name)/'test-backup.json'
        result=clear_database(self.app.state.db,backup)
        self.assertEqual(result['removed']['users'],1)
        self.assertEqual(set(result['remaining']),set(TABLES))
        self.assertFalse(any(result['remaining'].values()))
        self.assertTrue(self.app.state.db.ready())
        self.assertEqual(len(json.loads(backup.read_text())['users']),1)
        with self.assertRaises(FileExistsError):clear_database(self.app.state.db,backup)
        self.assertFalse(any(result['remaining'].values()))
