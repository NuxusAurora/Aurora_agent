// Browser fixture: no production signup, email or password mutation.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require(process.env.AURORA_PLAYWRIGHT||'playwright');
(async()=>{
 const cache=process.argv[2],browser=await chromium.launch({channel:'msedge',headless:true});
 try{
 const page=await browser.newPage({viewport:{width:1280,height:900},reducedMotion:'reduce'});
 const errors=[];page.on('pageerror',error=>errors.push(error.message));
 let signup=null,verification=null;
 await page.route('https://nuxusaurora.cn/**',async route=>{
  const p=new URL(route.request().url()).pathname;
  if(p==='/portal/app.js'&&!process.argv.includes('--live'))return route.fulfill({path:path.join(cache,'app-candidate.mjs'),contentType:'text/javascript'});
  if(p.startsWith('/api/v1/')){
   let result={};
   if(p==='/api/v1/session')result={user:null,csrfToken:'fixture',capabilities:{configured:true,signup:true,emailDelivery:true,matrixApplications:false,matrixRedemption:false}};
   if(p==='/api/v1/auth/signup'){signup=route.request().postDataJSON();result={ok:true,delivery:'queued_if_eligible'};}
   if(p==='/api/v1/auth/verify-email'){verification=route.request().postDataJSON();result={ok:true,emailVerified:true,requiresLogin:true};}
   return route.fulfill({contentType:'application/json',body:JSON.stringify(result)});
  }
  return route.continue();
 });
 await page.goto('https://nuxusaurora.cn/');await page.locator('#signup-tab').click();
 assert.equal(await page.locator('#auth-form input[type=password]').count(),0);
 await page.locator('#nickname').fill('新用户');await page.locator('#email').fill('fixture@example.test');
 await page.getByRole('button',{name:'发送确认邮件',exact:true}).click();
 await page.getByText('请查看确认邮件，设置密码后完成注册。',{exact:true}).waitFor();
 assert.deepEqual(signup,{email:'fixture@example.test',nickname:'新用户'});
 await page.screenshot({path:path.join(cache,'registration-email-first.png')});
 await page.goto('https://nuxusaurora.cn/account/verify#token='+'V'.repeat(43));
 await page.locator('#verified-password').waitFor();assert.equal(await page.locator('#verify-form input[type=password]').count(),1);
 await page.locator('#verified-password').fill('eight888');
 await page.getByRole('button',{name:'完成注册',exact:true}).click();
 await page.getByText('注册已完成。请使用刚设置的密码登录。',{exact:true}).waitFor();
 assert.deepEqual(verification,{token:'V'.repeat(43),password:'eight888'});
 await page.goto('https://nuxusaurora.cn/account/reset#token='+'R'.repeat(43));
 await page.locator('#verified-password-confirm').waitFor();assert.equal(await page.locator('#verify-form input[type=password]').count(),2);
 assert.deepEqual(errors,[]);
 console.log('PASS browser: email/name only signup, one first-password field on confirmation, unchanged reset confirmation, no page errors. API fixtures only.');
 }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
