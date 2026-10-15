"""Email-first pending registration, retaining existing portal ownership boundaries."""
def one(text,old,new):
    assert text.count(old)==1,old
    return text.replace(old,new)

def patch_api(text):
    text=one(text,'class Signup(Credentials):','''class Signup(Input):
    email: str = Field(min_length=3,max_length=254)
    @field_validator('email')
    @classmethod
    def clean_email(cls,value):
        return Credentials.clean_email(value)''')
    text=one(text,"    @field_validator('password')\n    @classmethod\n    def password_length(cls,value):\n        if len(value) < 8:\n            raise ValueError('Use at least 8 characters')\n        return value\n",'')
    text=one(text,'    password: str | None = Field(default=None,min_length=8,max_length=128)',
        '    password: str = Field(min_length=8,max_length=128,repr=False)')
    text=one(text,"        encoded=hasher(data.password)  # same expensive work for existing and new accounts",
        "        encoded='!pending-registration!'  # no password exists before mailbox confirmation")
    text=one(text,"        if not valid or not user:\n", "        if not valid or not user or not user['verified_at']:\n")
    text=one(text,"valid=verifier(data.password,user['password_hash'] if user else dummy_hash)",
        "valid=verifier(data.password,user['password_hash'] if user and user['verified_at'] else dummy_hash)")
    text=one(text,"            if not current or current['password_hash']!=user['password_hash']:",
        "            if not current or not current['verified_at'] or current['password_hash']!=user['password_hash']:")
    text=one(text,"        if required and not user:\n", "        if user and not user['verified_at']:\n            raise Problem(401,'REGISTRATION_PENDING','Confirm your email and set a password to finish registration.')\n        if required and not user:\n")
    text=one(text,"                raise Problem(400,'INVALID_VERIFICATION_TOKEN','Verification link is invalid, used or expired.')\n        moment=clock()\n",
        "                raise Problem(400,'INVALID_VERIFICATION_TOKEN','Verification link is invalid, used or expired.')\n        rate(request,'password_work',120,900,'all')\n        encoded=hasher(data.password)\n        moment=clock()\n")
    text=one(text,"            c.execute('UPDATE users SET verified_at=?,nickname=? WHERE id=?',(moment,data.nickname or user['nickname'],user['id']))",
        "            c.execute('UPDATE users SET verified_at=?,password_hash=?,nickname=? WHERE id=?',(moment,encoded,data.nickname or user['nickname'],user['id']))")
    text=one(text,'Sign in after registering.','Confirm your email and set your password to finish registration.')
    text=one(text,'Confirm on the page to verify.','Set your password on the page to finish registration.')
    return text

def patch_app(text):
    password_field='''<div class="field"><label for="password">密码</label><input id="password" name="password" type="password" autocomplete="${signup?'new-password':'current-password'}" required ${signup?'minlength="8"':''} maxlength="128" placeholder="${signup?'至少 8 个字符':'输入密码'}"></div>'''
    text=one(text,password_field,"${signup?'':'<div class=\"field\"><label for=\"password\">密码</label><input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required maxlength=\"128\" placeholder=\"输入密码\"></div>'}")
    text=one(text,"body={email:String(data.get('email')).trim(),password:String(data.get('password'))};if(signup)body.nickname=String(data.get('nickname')).trim();",
        "body={email:String(data.get('email')).trim()};if(signup)body.nickname=String(data.get('nickname')).trim();else body.password=String(data.get('password'));")
    text=one(text,"form.querySelector('#password').value='';setFormMessage(form,'如果此邮箱可以注册，验证邮件已加入发送队列。请查看邮件并返回登录；这不代表邮件已经送达。',true);",
        "setFormMessage(form,'请查看确认邮件，设置密码后完成注册。',true);")
    # Signup has no password; don't introduce a password property during cleanup either.
    text=one(text,"finally{body.password='';if(document.contains(button))", "finally{if('password' in body)body.password='';if(document.contains(button))")
    text=text.replace("signup?'创建主页账号':'登录'", "signup?'发送确认邮件':'登录'")
    text=one(text,"tokenPurpose==='reset'?'重设密码':'验证邮箱'", "tokenPurpose==='reset'?'重设密码':'完成注册'")
    text=one(text,'点击下方按钮确认验证。打开链接不会自动完成验证。','首次设置密码以完成注册。')
    text=one(text,"if(tokenPurpose!=='reset')$('#verify-form').querySelectorAll('.field').forEach(field=>field.remove());",
        "if(tokenPurpose!=='reset')$('#verified-password-confirm').closest('.field').remove();")
    text=one(text,"tokenPurpose==='reset'?'确认重设密码':'确认验证邮箱'", "tokenPurpose==='reset'?'确认重设密码':'完成注册'")
    text=one(text,"tokenPurpose==='reset'?{token:verificationToken,password:form.elements.password.value}:{token:verificationToken}",
        "{token:verificationToken,password:form.elements.password.value}")
    text=one(text,'邮箱已验证。请使用注册时的密码登录。','注册已完成。请使用刚设置的密码登录。')
    return text

if __name__=='__main__':
    import argparse
    from pathlib import Path
    parser=argparse.ArgumentParser()
    parser.add_argument('--api',type=Path,required=True)
    parser.add_argument('--app',type=Path)
    args=parser.parse_args()
    args.api.write_text(patch_api(args.api.read_text()))
    if args.app:args.app.write_text(patch_app(args.app.read_text()))
