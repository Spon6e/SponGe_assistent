(action, prompt, before=0) => {
 if(location.href.startsWith('about:blank'))return 'wait';
 if(location.origin!=='https://alice.yandex.ru')return 'login';
 const visible=e=>e.isConnected&&e.getClientRects().length>0;
 const fields=[...document.querySelectorAll('textarea.AliceInput-Textarea,textarea[data-testid="inputbase-textarea"],textarea[placeholder*="Спросите"]')].filter(visible);
 const field=fields.find(e=>!e.disabled&&!e.readOnly);
 const messages=[...document.querySelectorAll('.Message,[data-testid="message"]')];
 const send=[...document.querySelectorAll('#oknyx-button,[data-testid="oknyx"],button[aria-label^="Отправить"]')].find(visible);
 const label=send?.getAttribute('aria-label')||'';
 const busy=/стоп|остановить|прервать/i.test(label);
 const user=m=>m.matches('.Message_from_user')||!!m.querySelector('[data-testid="message-bubble-container-from-user"],.AliceTextBubble_from_user');
 const users=messages.filter(user);
 const check=document.querySelector('iframe[src*="captcha"],form[action*="captcha"]');
 if(check&&check.getBoundingClientRect().width>40&&check.getBoundingClientRect().height>40)return 'verification';
 const warning=document.querySelector('[role="alert"],[role="dialog"]')?.innerText||'';
 if(/войдите|войти в аккаунт|авторизуйтесь/i.test(warning))return 'login';
 if(/лимит|закончились запросы/i.test(warning))return 'limit';
 if(/произошла ошибка|что-то пошло не так|не удалось отправить/i.test(warning))return 'failed';
 if(action==='ready'){
   if(!field||field.disabled||busy)return 'wait';
   if(users.length)return 'existing';
   return location.pathname&&location.pathname!=='/'?'wait':'empty';
 }
 if(action==='prepare'||action==='send'||action==='refresh'){
   if(!fields.length)return 'missing';
   if(!field||busy)return 'disabled';
   // An interrupted turn may have left SponGe's own prompt in the
   // dedicated profile. Select it for replacement, never append to it.
   const exact=field.value===prompt;
   if(!exact&&field.value.replace(/[\u200b-\u200f\ufeff]/g,'').trim()&&!field.value.startsWith('Отвечай кратко на русском. Для перевода дай только перевод,'))return 'draft';
   if(!exact||action==='refresh'){
     field.focus({preventScroll:true});
     field.select();
     if(document.activeElement!==field||field.selectionStart!==0||field.selectionEnd!==field.value.length)return 'unfocused';
     return 'insert';
   }
   if(!send||send.disabled||send.getAttribute('aria-disabled')==='true'||!/^Отправить/i.test(label))return 'button';
   if(action==='prepare')return 'ready';
   const rect=send.getBoundingClientRect();
   const x=rect.left+rect.width/2,y=rect.top+rect.height/2;
   if(!send.contains(document.elementFromPoint(x,y)))return 'blocked';
   return 'go:'+users.length+':'+x+':'+y;
 }
 const norm=s=>(s||'').normalize('NFKC').replace(/[\u200b-\u200f\ufeff]/g,'').replace(/\s+/g,' ').trim();
 const current=users.at(-1);
 // A repeated question must never pick up the preceding turn's answer.
 if(!current||users.length<=before)return '#pending';
 const echo=norm((current.querySelector('.AliceTextBubble_from_user,[data-testid="alice-text-bubble"]')||current).textContent);
 const question=prompt.includes('Вопрос: ')?norm(prompt.slice(prompt.indexOf('Вопрос: ')+'Вопрос: '.length)):'';
 if(!echo.includes(norm(prompt))&&!norm(current.textContent).includes(norm(prompt))&&!(question&&echo.endsWith(question)))return '#unmatched';
 const replies=messages.slice(messages.lastIndexOf(current)+1).filter(m=>!user(m));
 if(!replies.length)return busy?'#working':'#received';
 function walk(e){
   if(e.nodeType===3)return e.nodeValue;
   if(e.nodeType!==1||e.matches('button,svg,style,script,.CodeBlock-Header,.A11yHidden,[role="status"],[aria-hidden="true"]'))return '';
   if(e.matches('pre,.CodeBlock')){
      const code=e.querySelector('[data-testid="codeblock-code"] code,code')||e;
      const language=e.querySelector('.CodeBlock-HeaderTitle,[data-testid="codeblock-language"]')?.textContent||
        (code.className||'').match(/language-([\w+#.-]+)/)?.[1]||'';
      return '\n~~~'+language.trim()+'\n'+code.textContent.trimEnd()+'\n~~~\n';
   }
   if(e.matches('br'))return '\n';
   const line=e.matches('li,p,h1,h2,h3,h4,div,tr,ul,ol');
   return (e.matches('li')?'• ':'')+Array.from(e.childNodes,walk).join('')+(line?'\n':e.matches('td,th')?'  ':'');
 }
 // Alice can append an empty progress item after the answer. Walk back
 // within this turn only. Never return the reasoning or toolbar text.
 for(const m of replies.reverse()){
   if(m.querySelector('[data-testid="message-error"],.MessageError')||
     /^(?:Что-то пошло не так|Не удалось (?:получить|загрузить) ответ)/i.test((m.innerText||'').trim()))return 'failed';
   const source=[...m.querySelectorAll('.MarkdownText_type_answer,[data-testid="futuris-card-renderer-progressive-markdown"]:not([class*="reason"])')];
   let nodes=source.filter(n=>!source.some(x=>x!==n&&x.contains(n)));
   if(!nodes.length)nodes=[...m.querySelectorAll('.AliceTextBubble:not(.AliceTextBubble_from_user)')];
   let body=nodes.map(n=>walk(n).trim()).filter(Boolean).join('\n').trim();
   if(!body){
     const named=m.querySelector('[role="status"][aria-label^="Отправлено пользователем Нейро:"]');
     if(named)body=named.getAttribute('aria-label').replace(/^[^:]+:\s*/,'').replace(/^\x60{3}/gm,'~~~').trim();
   }
   if(!body)continue;
   const done=m.querySelector('[data-testid="message-completion-marker"],[data-testid="context-menu-copy-button"]');
   return (done?'!':busy?'+':'=')+body;
 }
 return busy?'#working':'#received';
}
