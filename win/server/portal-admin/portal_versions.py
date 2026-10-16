"""Authenticated running-version confirmations, independent of public downloads."""
import json
import uuid

import httpx
from fastapi import Query, Request
from pydantic import BaseModel, ConfigDict, Field

EVENT = 'aurora.version_confirmed'


class VersionInput(BaseModel):
    model_config = ConfigDict(extra='forbid')
    version: str = Field(pattern=r'^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$')


def record_version(db, subject, version, clock, Problem):
    with db.transaction() as c:
        # Serialize confirmations for one account on both supported databases.
        user = c.one('SELECT id,verified_at,password_hash FROM users WHERE id=?', (subject,), lock=True)
        if not user or not user['verified_at'] or not user['password_hash']:
            raise Problem(401, 'SPACE_IDENTITY', '请重新登录。')
        known = [json.loads(row['target_id'])['version'] for row in c.all(
            'SELECT target_id FROM audit_log WHERE actor_id=? AND event=?', (subject, EVENT))]
        if version in known:
            return False
        previous = max(known, key=lambda value: tuple(map(int, value.split('.')))) if known else None
        value = dict(version=version, previousVersion=previous,
                     status='first' if previous is None else 'updated' if tuple(map(int, version.split('.'))) > tuple(map(int, previous.split('.'))) else 'observed')
        c.execute('INSERT INTO audit_log(id,actor_id,event,target_id,created_at) VALUES(?,?,?,?,?)',
                  (str(uuid.uuid4()), subject, EVENT, json.dumps(value, separators=(',', ':')), clock()))
        return True


def install(app, settings, db, session, require_config, Problem, clock, rate):
    @app.post('/api/v1/aurora/client-version')
    async def confirm(value: VersionInput, request: Request):
        require_config()
        bearer = request.headers.get('authorization', '')
        if not bearer.startswith('Bearer ') or len(bearer) > 512:
            raise Problem(401, 'DESKTOP_REQUIRED', '请登录Aurora客户端。')
        rate(request, 'client_version', 30, 60)
        # The client never supplies an account ID. Gateway verifies session/API key
        # and online space identity, including expiry, revocation and password changes.
        try:
            async with httpx.AsyncClient(timeout=5, follow_redirects=False, trust_env=False) as http:
                response = await http.get('http://127.0.0.1:5286/v1/client-identity',
                                          headers={'Authorization': bearer})
        except httpx.HTTPError:
            raise Problem(503, 'AURORA_UNAVAILABLE', '暂时无法确认版本。')
        if response.status_code in (401, 403):
            raise Problem(401, 'DESKTOP_REQUIRED', '请重新登录Aurora客户端。')
        if response.status_code != 200:
            raise Problem(503, 'AURORA_UNAVAILABLE', '暂时无法确认版本。')
        try:
            subject = str(uuid.UUID(response.json()['subject']))
        except (ValueError, KeyError, TypeError):
            raise Problem(503, 'AURORA_UNAVAILABLE', '暂时无法确认版本。')
        return dict(recorded=record_version(db, subject, value.version, clock, Problem))

    @app.get('/api/v1/owner/updates')
    def updates(request: Request, q: str = Query('', max_length=254),
                limit: int = Query(25, ge=1, le=100), offset: int = Query(0, ge=0, le=1000000)):
        require_config()
        where, args = 'a.event=?', [EVENT]
        if q.strip():
            term = q.strip().lower().replace('!', '!!').replace('%', '!%').replace('_', '!_')
            where += " AND (LOWER(u.email) LIKE ? ESCAPE '!' OR LOWER(u.nickname) LIKE ? ESCAPE '!')"
            args += ['%' + term + '%'] * 2
        with db.transaction() as c:
            session(request, c, required=True, verified=True, owner=True)
            source = ' FROM audit_log a LEFT JOIN users u ON u.id=a.actor_id WHERE ' + where
            total = c.one('SELECT COUNT(*) AS n' + source, args)['n']
            rows = c.all('SELECT a.id,a.actor_id,a.target_id,a.created_at,u.nickname,u.email' + source +
                         ' ORDER BY a.created_at DESC,a.id LIMIT ? OFFSET ?', args + [limit, offset])
            for row in rows:
                row.update(json.loads(row.pop('target_id')))
            return dict(updates=rows, total=total, limit=limit, offset=offset)
