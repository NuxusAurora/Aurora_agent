"""Read-only owner reports; portal remains the sole owner of identity and events."""
import uuid

from fastapi import Query, Request

DOWNLOAD_EVENT = 'download.requested'
START_EVENT = 'download.tracking_enabled'


def record_download(db, session, request, path, clock):
    # Recheck the live session in the same transaction as the event write.
    with db.transaction() as c:
        _, user = session(request, c, required=True, verified=True)
        c.execute('INSERT INTO audit_log(id,actor_id,event,target_id,created_at) VALUES(?,?,?,?,?)',
                  (str(uuid.uuid4()), user['id'], DOWNLOAD_EVENT, path, clock()))


def install(app, db, session, require_config):
    def authorize(request, c):
        return session(request, c, required=True, verified=True, owner=True)

    @app.get('/api/v1/owner/overview')
    def overview(request: Request):
        require_config()
        with db.transaction() as c:
            authorize(request, c)
            users = c.one('SELECT COUNT(*) AS total, COUNT(verified_at) AS verified FROM users')
            downloads = c.one('SELECT COUNT(*) AS requests, COUNT(DISTINCT actor_id) AS people FROM audit_log WHERE event=?', (DOWNLOAD_EVENT,))
            started = c.one('SELECT MIN(created_at) AS started FROM audit_log WHERE event=?', (START_EVENT,))
            return dict(totalUsers=users['total'], verifiedUsers=users['verified'],
                        pendingUsers=users['total'] - users['verified'],
                        downloadRequests=downloads['requests'], downloadUsers=downloads['people'],
                        trackingSince=started['started'])

    @app.get('/api/v1/owner/users')
    def users(request: Request, q: str = Query('', max_length=254),
              status: str = Query('all', pattern='^(all|verified|pending)$'),
              limit: int = Query(25, ge=1, le=100), offset: int = Query(0, ge=0, le=1000000)):
        require_config()
        where, args = '1=1', []
        if q.strip():
            # Treat SQL wildcard characters literally; use a portable escape char.
            term = q.strip().lower().replace('!', '!!').replace('%', '!%').replace('_', '!_')
            where += " AND (LOWER(u.email) LIKE ? ESCAPE '!' OR LOWER(u.nickname) LIKE ? ESCAPE '!')"
            args += ['%' + term + '%'] * 2
        if status != 'all':
            where += ' AND u.verified_at IS ' + ('NOT NULL' if status == 'verified' else 'NULL')
        with db.transaction() as c:
            authorize(request, c)
            total = c.one('SELECT COUNT(*) AS n FROM users u WHERE ' + where, args)['n']
            rows = c.all('SELECT u.id,u.email,u.nickname,u.created_at,u.verified_at,'
                         '(SELECT COUNT(*) FROM audit_log a WHERE a.actor_id=u.id AND a.event=?) AS downloads,'
                         '(SELECT MAX(created_at) FROM audit_log a WHERE a.actor_id=u.id AND a.event=?) AS last_download '
                         'FROM users u WHERE ' + where + ' ORDER BY u.created_at DESC,u.id LIMIT ? OFFSET ?',
                         [DOWNLOAD_EVENT, DOWNLOAD_EVENT] + args + [limit, offset])
            return dict(users=rows, total=total, limit=limit, offset=offset)

    @app.get('/api/v1/owner/downloads')
    def downloads(request: Request, q: str = Query('', max_length=254),
                  product: str = Query('all', pattern='^(all|aurora|xiaobai|mp3cut)$'),
                  limit: int = Query(25, ge=1, le=100), offset: int = Query(0, ge=0, le=1000000)):
        require_config()
        where, args = 'a.event=?', [DOWNLOAD_EVENT]
        if q.strip():
            term = q.strip().lower().replace('!', '!!').replace('%', '!%').replace('_', '!_')
            where += " AND (LOWER(u.email) LIKE ? ESCAPE '!' OR LOWER(u.nickname) LIKE ? ESCAPE '!')"
            args += ['%' + term + '%'] * 2
        if product != 'all':
            where += ' AND a.target_id LIKE ?'
            args += [product + '/%']
        with db.transaction() as c:
            authorize(request, c)
            source = ' FROM audit_log a LEFT JOIN users u ON u.id=a.actor_id WHERE ' + where
            total = c.one('SELECT COUNT(*) AS n' + source, args)['n']
            rows = c.all('SELECT a.id,a.actor_id,a.target_id AS path,a.created_at,u.nickname,u.email' + source +
                         ' ORDER BY a.created_at DESC,a.id LIMIT ? OFFSET ?', args + [limit, offset])
            return dict(downloads=rows, total=total, limit=limit, offset=offset)
