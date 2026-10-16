"""Fail-closed integration against the current portal source, never credentials."""
def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Source changed; integration anchor is not unique: ' + old[:70])
    return text.replace(old, new, 1)


def patch_api(text):
    return once(text, '    from .aurora_sso import install\n',
                '    from .portal_admin import install as install_owner_reports\n'
                '    install_owner_reports(app,db,session,require_config)\n'
                '    from .aurora_sso import install\n')


def patch_sso(text):
    text = once(text, 'from .security import password_valid\n',
                'from .security import password_valid\nfrom .portal_admin import record_download\n')
    text = once(text, "            return FileResponse(file, filename='Aurora-win-x64.exe')",
                "            if not file.is_file():\n                raise Problem(503, 'DOWNLOAD_UNAVAILABLE', '下载暂不可用。')\n"
                "            record_download(db, session, request, f'aurora/windows/{version}/Aurora-win-x64.exe', clock)\n"
                "            return FileResponse(file, filename='Aurora-win-x64.exe')")
    text = once(text, '        return FileResponse(file, filename=allowed[path])',
                "        if not file.is_file():\n            raise Problem(503, 'DOWNLOAD_UNAVAILABLE', '下载暂不可用。')\n"
                '        record_download(db, session, request, path, clock)\n'
                '        return FileResponse(file, filename=allowed[path])')
    return once(text, "        response = Response(content, status_code=result.status_code,",
                "        if area == 'admin' and path == '' and result.status_code == 200:\n"
                "            content = content.replace(b'</nav>', '<a class=\"nav-item\" href=\"/portal/manage.html\">注册与下载</a></nav>'.encode(), 1)\n"
                "        response = Response(content, status_code=result.status_code,")


def patch_app(text):
    return once(text, ' auroraNavigation.sync();', ''' auroraNavigation.sync();
 const management=document.querySelector('#portal-management-link');
 if(session?.user?.role==='owner'){
  if(!management){const link=document.createElement('a');link.id='portal-management-link';link.href='/portal/manage.html';link.className='nav-item';link.textContent='管理后台';document.querySelector('#primary-nav').append(link);}
 }else management?.remove();''')
