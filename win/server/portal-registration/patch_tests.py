"""Adapt old fixture inputs/expectations to email-first registration; keep security assertions."""
from patch_registration import one

def patch_tests(text):
    text=one(text,'        client=client or self.client\n        csrf=',
        "        client=client or self.client\n        # Legacy fixture dictionaries include a signup password; the new API receives none.\n        if path=='/auth/signup': data={key:value for key,value in data.items() if key!='password'}\n        csrf=")
    text=one(text,"        self.assertEqual(login.status_code,200,login.text)\n        self.assertFalse(login.json()['user']['emailVerified'])\n        cookie=login.headers['set-cookie'];self.assertIn('HttpOnly',cookie);self.assertIn('Secure',cookie);self.assertIn('SameSite=lax',cookie)",
        "        self.assertEqual(login.status_code,401,login.text)\n        self.assertIsNone(self.client.get('/api/v1/session').json()['user'])")
    text=one(text,"        self.assertTrue(self.login('user@example.com').json()['user']['emailVerified'])",
        "        login=self.login('user@example.com')\n        self.assertTrue(login.json()['user']['emailVerified'])\n        cookie=login.headers['set-cookie'];self.assertIn('HttpOnly',cookie);self.assertIn('Secure',cookie);self.assertIn('SameSite=lax',cookie)")
    text=one(text,"        self.assertEqual(login.json()['user']['role'],'member')",
        "        self.assertEqual(login.status_code,401)\n        self.deliver();code=re.search(r'#token=(\\S+)',self.mail.messages[-1]['body']).group(1)\n        self.assertEqual(self.post('/auth/verify-email',{'token':code,'password':'long-password-123'}).status_code,200)\n        self.assertEqual(self.login('first@example.com').json()['user']['role'],'member')")
    text=one(text,"        self.assertEqual(self.post('/matrix/application',{'reason':'A valid long reason here.'}).status_code,403)",
        "        self.assertEqual(self.post('/matrix/application',{'reason':'A valid long reason here.'}).status_code,401)")
    text=one(text,"json={'email':f'u{n}@example.com','nickname':'U','password':'long-password-123'}",
        "json={'email':f'u{n}@example.com','nickname':'U'}")
    text=one(text,"data={'email':'x@example.com','password':'long-password-123','nickname':'X'}",
        "data={'email':'x@example.com','nickname':'X'}")
    return text

if __name__=='__main__':
    from pathlib import Path
    import sys
    path=Path(sys.argv[1]);path.write_text(patch_tests(path.read_text()))
