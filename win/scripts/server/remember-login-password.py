"""Offer successful portal logins to the browser's own password manager."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re


VERSION = '20261019-remember-password1'


def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError('Unexpected login source; no files changed: ' + old[:80])
    return text.replace(old, new, 1)


def patch(app, html):
    app = once(app, '<form id="auth-form" aria-labelledby=',
               '<form id="auth-form" method="post" action="/api/v1/auth/${signup?\'signup\':\'login\'}" autocomplete="on" aria-labelledby=')
    app = once(app, 'id="email" name="email" type="email" autocomplete="email"',
               'id="email" name="email" type="email" autocomplete="${signup?\'email\':\'username\'}" autocapitalize="none" spellcheck="false"')
    app = once(app, 'async function submitAuth(event){', '''// Passwords are owned by the browser password manager, never web storage.
function offerPasswordSave(email,password){
 if(!window.isSecureContext||typeof window.PasswordCredential!=='function'||typeof navigator.credentials?.store!=='function')return;
 try{
  const credential=new PasswordCredential({id:email,password});
  Promise.resolve(navigator.credentials.store(credential)).catch(()=>{});
 }catch{}
}
async function submitAuth(event){''')
    app = once(app,
               "if(!session?.user)throw new Error('No authenticated user');form.reset();gateReveal.replaceContent(()=>{syncAccount();renderAccount();},{focus:true});return;",
               "if(!session?.user)throw new Error('No authenticated user');offerPasswordSave(body.email,body.password);gateReveal.replaceContent(()=>{syncAccount();renderAccount();form.reset();},{focus:true});return;")
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"',
                          f'src="/portal/app.js?v={VERSION}"', html)
    if count != 1:
        raise ValueError('Expected one portal app entry')
    return app, html


def digest(value):
    return hashlib.sha256(value).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prepare', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--deploy', action='store_true')
    parser.add_argument('--expected-app-sha256')
    parser.add_argument('--expected-index-sha256')
    args = parser.parse_args()
    if args.prepare and args.output and not args.deploy:
        app, html = patch((args.prepare / 'app.js').read_text(encoding='utf-8'),
                          (args.prepare / 'index.html').read_text(encoding='utf-8'))
        args.output.mkdir(parents=True, exist_ok=False)
        (args.output / 'app.js').write_bytes(app.encode('utf-8'))
        (args.output / 'index.html').write_bytes(html.encode('utf-8'))
        print('Prepared password manager candidate:', args.output)
        return
    if not args.deploy or not args.expected_app_sha256 or not args.expected_index_sha256:
        parser.error('Use --prepare/--output, or --deploy with both expected SHA-256 values')
    import fcntl
    with open('/var/lock/aurora-release.lock', 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        root = Path('/var/www/nuxus-homepage/cn-current').resolve(strict=True)
        if root.parent != Path('/var/www/nuxus-homepage/releases'):
            raise ValueError('Unexpected current release path')
        app, index = root / 'portal/app.js', root / 'index.html'
        original = {app: app.read_bytes(), index: index.read_bytes()}
        if (digest(original[app]), digest(original[index])) != (
                args.expected_app_sha256, args.expected_index_sha256):
            raise ValueError('Live source changed since verification; no files changed')
        new_app, new_html = patch(original[app].decode('utf-8'), original[index].decode('utf-8'))
        candidate = {app: new_app.encode('utf-8'), index: new_html.encode('utf-8')}
        backup = Path('/var/backups/nuxus-homepage') / VERSION
        backup.mkdir(mode=0o700)
        for path, content in original.items():
            (backup / path.name).write_bytes(content)

        def write(path, content):
            temp = path.with_name(path.name + '.remember-password-new')
            try:
                temp.write_bytes(content)
                temp.chmod(path.stat().st_mode & 0o777)
                os.replace(temp, path)
            finally:
                temp.unlink(missing_ok=True)

        try:
            for path, content in candidate.items():
                write(path, content)
            if any(path.read_bytes() != content for path, content in candidate.items()):
                raise OSError('Deployment readback mismatch')
            receipt = {'status': 'installed', 'version': VERSION, 'site': str(root),
                       'backup': str(backup), 'app_sha256': digest(candidate[app]),
                       'index_sha256': digest(candidate[index])}
            (backup / 'installed.json').write_text(json.dumps(receipt, indent=2) + '\n')
        except BaseException:
            for path, content in original.items():
                write(path, content)
            raise
        print(json.dumps(receipt))


if __name__ == '__main__':
    main()
