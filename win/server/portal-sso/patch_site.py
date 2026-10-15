"""Narrow integration against a fresh copy of the current self-hosted site."""
import re

VERSION = '20261015-sso1'

def one(text, old, new):
    assert text.count(old) == 1, old
    return text.replace(old, new)

def portal_api(text):
    text = one(text, '    return app\n',
        '    from .aurora_sso import install\n    install(app,s,db,session,rate,Problem,clock=clock)\n    return app\n')
    text = one(text, "            'Content-Security-Policy':\"default-src 'none'; frame-ancestors 'none'\"})",
        "            })\n        response.headers.setdefault('Content-Security-Policy',\"default-src 'none'; frame-ancestors 'none'\")")
    return text

def website_app(text):
    text = "import {createAuroraNavigation} from './aurora-nav.js?v=" + VERSION + "';\n" + text
    text = one(text, 'let inlineVideoController=null;',
        "let inlineVideoController=null;\nconst auroraNavigation=createAuroraNavigation({api,getSession:()=>session,showToast});")
    text = one(text, 'function syncAccount(){', 'function syncAccount(){\n auroraNavigation.sync();')
    text = one(text, "navigate('showcase',true);window.scrollTo(0,0);}",
        "navigate('showcase',true);window.scrollTo(0,0);auroraNavigation.consumePending();}")
    text, count = re.subn(r"'\./tools-view\.js(?:\?[^']*)?'", "'./tools-view.js?v="+VERSION+"'", text)
    assert count == 1
    return text

def website_index(text):
    text, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"', 'src="/portal/app.js?v='+VERSION+'"', text)
    assert count == 1
    return one(text, '</head>', '<link rel="stylesheet" href="/portal/aurora-nav.css?v='+VERSION+'">\n</head>')

def website_tools(text):
    return one(text, "link.href='/'+a.download_path;", "link.href='/downloads/aurora/windows';")

def nginx(text):
    text = one(text, 'auth(?:/|$)|client(?:/|$)|v1/', 'v1/')
    block = '''    location ~ ^/(?:admin|client|auth|aurora|downloads)(?:/|$) {
        proxy_pass http://127.0.0.1:8787;
        proxy_set_header Host nuxusaurora.cn;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto https;
        proxy_read_timeout 45s;
        proxy_hide_header Server;
    }'''
    text = one(text, '    location ^~ /admin { return 404; }', block)
    # Exact IP is supplied by trusted nginx, never by a public forwarded header.
    text = one(text, '    location ^~ /api/ {', '    location ^~ /api/ {\n        proxy_set_header X-Real-IP $remote_addr;')
    return text

if __name__ == '__main__':
    import argparse
    from pathlib import Path
    parser = argparse.ArgumentParser()
    parser.add_argument('--api', type=Path, required=True)
    args = parser.parse_args()
    args.api.write_text(portal_api(args.api.read_text()))
