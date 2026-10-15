"""Add cancellable close/update/open to the existing portal reveal controller."""
from pathlib import Path
import re


def patch_reveal(text):
    def replace(old, new):
        nonlocal text
        assert text.count(old) == 1, old
        text = text.replace(old, new)

    replace('let frame = 0, epoch = 0, last = null, elapsed = 0;',
            'let frame = 0, epoch = 0, last = null, elapsed = 0;\n  let closing = false, replacement = null;')
    replace('String(smoothstep(elapsed / SKELETON_MS))',
            'String(closing ? 1 - smoothstep(elapsed / CONTENT_FADE_MS) : smoothstep(elapsed / SKELETON_MS))')
    replace('const opacity = smoothstep((elapsed - RULES_LEAD_MS) / CONTENT_FADE_MS);',
            'const opacity = closing ? 1 - smoothstep(elapsed / CONTENT_FADE_MS) : smoothstep((elapsed - RULES_LEAD_MS) / CONTENT_FADE_MS);')
    replace('function finish() {\n    cancelFrame();', '''function finish() {
    if (closing) {
      const pending = replacement;
      close();
      if (pending) {
        pending.update();
        open(pending.options);
      }
      return;
    }
    cancelFrame();''')
    replace('const nextTarget = measure();', 'const nextTarget = closing ? 0 : measure();')
    replace('if (!desiredOpen) return;', 'if (!desiredOpen || closing) return;')
    replace('function open({focus = false} = {}) {\n    cancelFrame();',
            'function open({focus = false} = {}) {\n    cancelFrame();\n    closing = false;\n    replacement = null;')
    replace('function close() {\n    cancelFrame();',
            'function close() {\n    cancelFrame();\n    closing = false;\n    replacement = null;')
    replace('function visibilityChanged() {', '''function replaceContent(update, options = {}) {
    if (typeof update !== 'function') throw new TypeError('Expected content update');
    cancelFrame();
    height = Math.max(0, content.getBoundingClientRect().height);
    velocity = target = elapsed = settledFrames = 0;
    closing = active = desiredOpen = true;
    opening = wantsFocus = false;
    replacement = {update, options};
    lock(true);
    root.dataset.reveal = 'closing';
    root.dataset.revealPaused = String(document.hidden);
    root.dataset.revealResizing = 'false';
    paint();
    if (reduced.matches) finish();
    else schedule();
  }
  function visibilityChanged() {''')
    replace('return {open, close, destroy};', 'return {open, close, replaceContent, destroy};')
    return text


if __name__ == '__main__':
    import fcntl
    lock = open('/var/lock/aurora-release.lock', 'a')
    fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    root = Path('/var/www/nuxus-homepage/cn-current').resolve()
    assert root.parent == Path('/var/www/nuxus-homepage/releases')
    reveal, app, index = root / 'portal/gate-reveal.js', root / 'portal/app.js', root / 'index.html'
    original = {p: p.read_text() for p in (reveal, app, index)}
    js = original[app]
    old = "async function refreshSession(){"
    assert js.count(old) == 1
    js = js.replace(old, 'async function refreshSession(sync=true){')
    old = "syncAccount();return session;}"
    assert js.count(old) == 1
    js = js.replace(old, 'if(sync)syncAccount();return session;}')
    old = "else{await refreshSession();if(!session?.user)throw new Error('No authenticated user');renderAccount();gateReveal.open({focus:true});return;}"
    assert js.count(old) == 1
    js = js.replace(old, "else{await refreshSession(false);if(!session?.user)throw new Error('No authenticated user');form.reset();gateReveal.replaceContent(()=>{syncAccount();renderAccount();},{focus:true});return;}")
    old = "from './gate-reveal.js'"
    assert js.count(old) == 1
    js = js.replace(old, "from './gate-reveal.js?v=20261015-refold1'")
    html, count = re.subn(r'src="/portal/app\.js(?:\?[^\"]*)?"', 'src="/portal/app.js?v=20261015-refold1"', original[index])
    assert count == 1
    candidate = {reveal: patch_reveal(original[reveal]), app: js, index: html}
    backup = Path('/var/backups/nuxus-homepage/login-refold-20261015')
    backup.mkdir(mode=0o700)
    for path, content in original.items():
        (backup / path.name).write_text(content)
    for path, content in candidate.items():
        path.write_text(content)
    print('Login now closes, updates account content, then reopens.')
