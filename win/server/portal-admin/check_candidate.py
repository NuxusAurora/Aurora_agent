"""Run on the server against an isolated copy, explicit test-only SQLite settings."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from patch_admin import patch_api, patch_sso
from patch_versions import patch_api as patch_version_api

source = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory(prefix='aurora-portal-admin-test-') as folder:
    root = Path(folder)
    for name in ('portal', 'tests', 'migrations'):
        shutil.copytree(Path('/opt/nuxus-portal') / name, root / name,
                        ignore=shutil.ignore_patterns('__pycache__'))
    api = root/'portal/api.py'
    sso = root/'portal/aurora_sso.py'
    if 'install_owner_reports' not in api.read_text():
        api.write_text(patch_api(api.read_text()))
        sso.write_text(patch_sso(sso.read_text()))
    shutil.copy2(source/'portal_admin.py', root/'portal/portal_admin.py')
    shutil.copy2(source/'test_portal_admin.py', root/'tests/test_portal_admin.py')
    if 'install_version_reports' not in api.read_text():
        api.write_text(patch_version_api(api.read_text()))
    shutil.copy2(source/'portal_versions.py', root/'portal/portal_versions.py')
    shutil.copy2(source/'test_portal_versions.py', root/'tests/test_portal_versions.py')
    checks = ['tests.test_portal', 'tests.test_registration', 'tests.test_providers',
              'tests.test_portal_admin.OwnerReportsTests', 'tests.test_portal_versions.VersionReportsTests']
    if len(sys.argv) > 1:
        extra = Path(sys.argv[1]).resolve()
        for name, cls in [('test_portal_sso', 'SsoTests'), ('test_space_identity', 'SpaceTests')]:
            shutil.copy2(extra/(name+'.py'), root/'tests'/(name+'.py'))
            checks.append('tests.'+name+'.'+cls)
    subprocess.run([sys.executable, '-m', 'unittest', *checks, '-q'], cwd=root, check=True)
