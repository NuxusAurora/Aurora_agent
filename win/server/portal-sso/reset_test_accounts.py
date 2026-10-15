"""One-time, explicitly authorized internal-test reset. Run stopped, under release lock."""
import json
import os
from pathlib import Path
import sys
sys.path.insert(0, '/opt/nuxus-portal')
from portal.config import Settings
from portal.db import Database

TABLES=('audit_log','invitations','applications','email_tokens','sessions','outbox','rate_limits','users')

def clear_database(db, backup):
    # Snapshot and deletes share one transaction; never restore over newer user activity.
    with db.transaction() as c:
        rows={table:c.all('SELECT * FROM '+table) for table in TABLES}
        with backup.open('x',encoding='utf-8') as f:
            os.chmod(backup,0o600);json.dump(rows,f);f.flush();os.fsync(f.fileno())
        for table in TABLES:c.execute('DELETE FROM '+table)
        counts={table:c.one('SELECT COUNT(*) AS n FROM '+table)['n'] for table in TABLES}
        assert not any(counts.values())
    return {'removed':{table:len(value) for table,value in rows.items()},'remaining':counts}

if __name__=='__main__':
    assert os.geteuid()==0
    result=clear_database(Database(Settings.from_env().database_url),Path(sys.argv[1])/'portal-test-data.json')
    (Path(sys.argv[1])/'portal-reset.json').write_text(json.dumps(result,indent=2))
    print(json.dumps(result))
