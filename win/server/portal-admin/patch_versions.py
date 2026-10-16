"""Additive integration with the already installed portal administration module."""
from patch_admin import once


def patch_api(text):
    return once(text, '    install_owner_reports(app,db,session,require_config)\n',
                '    install_owner_reports(app,db,session,require_config)\n'
                '    from .portal_versions import install as install_version_reports\n'
                '    install_version_reports(app,s,db,session,require_config,Problem,clock,rate)\n')
