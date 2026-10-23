"""Run inside an isolated copy of the portal; uses only disposable test identities."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from tests import test_portal_sso as sso

NAME = 'YuanQi-Setup-1.0.1023-x64.msi'
RELATIVE = 'yuanqi/1.0.1023/' + NAME


class YuanQiRouteTests(unittest.TestCase):
    setUp = sso.SsoTests.setUp
    make_app = sso.SsoTests.make_app
    post = sso.SsoTests.post
    seed = sso.SsoTests.seed
    login = sso.SsoTests.login
    gateway = sso.SsoTests.gateway
    signin = sso.SsoTests.signin

    def test_guest_requires_existing_login(self):
        self.assertEqual(self.client.get('/downloads/' + RELATIVE).status_code, 401)

    def test_authenticated_installer_and_range(self):
        self.signin()
        with tempfile.TemporaryDirectory() as directory:
            base = Path(directory)
            installer = base / 'downloads' / RELATIVE
            installer.parent.mkdir(parents=True)
            installer.write_bytes(b'MZ' + bytes(range(100)))
            with patch('portal.aurora_sso.Path', return_value=base):
                response = self.client.get('/downloads/' + RELATIVE)
                self.assertEqual(response.status_code, 200)
                self.assertEqual(response.content, installer.read_bytes())
                self.assertIn(NAME, response.headers['content-disposition'])
                partial = self.client.get('/downloads/' + RELATIVE, headers={'Range': 'bytes=0-1'})
                self.assertEqual(partial.status_code, 206)
                self.assertEqual(partial.content, b'MZ')

    def test_missing_installer_is_unavailable(self):
        self.signin()
        with tempfile.TemporaryDirectory() as directory:
            with patch('portal.aurora_sso.Path', return_value=Path(directory)):
                self.assertEqual(self.client.get('/downloads/' + RELATIVE).status_code, 503)

    def test_other_versions_and_names_are_not_exposed(self):
        self.signin()
        for path in [RELATIVE.replace('1.0.1023/', '1.0.1024/'), 'yuanqi/1.0.1023/unknown.exe',
                     'yuanqi/1.0.1023/../../portal/aurora_sso.py']:
            self.assertEqual(self.client.get('/downloads/' + path).status_code, 404)
