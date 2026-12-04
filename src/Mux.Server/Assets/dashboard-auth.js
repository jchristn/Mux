/* Dashboard sign-in. The page never carries a secret. A host that runs the server (the tray, the desktop app,
   mux serve --open) opens /dashboard#code=<bootstrap code>; the code is removed from the address bar at once and
   exchanged at POST /v3.0/api/session for an HttpOnly, SameSite=Strict session cookie. Otherwise the page asks for
   the API key and exchanges that instead. Behind the Mux Cloud relay the machine's forwarder authenticates every
   call, so no sign-in is needed. Every API call waits on MUX_AUTH. WebSockets use single-use tickets from
   POST /v3.0/api/ws-tickets, never the key. */
var muxAuthResolve=null,muxAuthDone=false;
var MUX_AUTH=new Promise(function(resolve){muxAuthResolve=resolve;});
function muxTakeCode(hash){
  var parts=(hash||"").replace(/^#/,"").split("&"),keep=[],code=null;
  for(var i=0;i<parts.length;i++){if(parts[i].indexOf("code=")===0){try{code=decodeURIComponent(parts[i].slice(5));}catch(e){code=null;}}else if(parts[i])keep.push(parts[i]);}
  return {code:code,hash:keep.length?"#"+keep.join("&"):""};
}
function muxSessionPost(body){
  return fetch(BASE+"/v3.0/api/session",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify(body)});
}
function muxAuthed(){
  if(muxAuthDone)return;
  muxAuthDone=true;
  var box=document.getElementById("muxSignIn");if(box)box.parentNode.removeChild(box);
  muxAuthResolve();
}
function muxShowSignIn(){
  if(document.getElementById("muxSignIn"))return;
  var wrap=document.createElement("div");wrap.id="muxSignIn";wrap.className="modal-overlay show";
  var relayed=!!BASE;
  wrap.innerHTML='<div class="modal"><div class="modal-head"><h3>Sign in to mux</h3></div><div class="modal-body">'+
    (relayed
      ?'<p>This machine did not accept the relayed request. Check that mux is running on it and signed in to Mux Cloud.</p>'
      :'<p>Enter this server\'s API key. <code>mux serve</code> prints it, and it is <code>rest.apiKey</code> in settings.json. The tray agent and the desktop app open the dashboard already signed in.</p>'+
       '<div class="field"><label for="muxSignInKey">API key</label><div class="pwwrap"><input type="password" id="muxSignInKey" autocomplete="off" spellcheck="false"><button type="button" class="pwreveal" data-pw-kind="key"></button></div></div>'+
       '<p id="muxSignInMsg" class="sub"></p><div class="row"><button class="btn" id="muxSignInBtn">Sign in</button></div>')+
    '</div></div>';
  document.body.appendChild(wrap);
  if(relayed)return;
  var input=document.getElementById("muxSignInKey"),msg=document.getElementById("muxSignInMsg");
  if(typeof pwSyncAll==="function")pwSyncAll(wrap);
  function submit(){
    var key=(input.value||"").trim();if(!key){msg.textContent="Enter the API key.";return;}
    msg.textContent="Signing in...";
    muxSessionPost({ApiKey:key}).then(function(r){
      if(r.ok){input.value="";if(muxAuthDone)location.reload();else muxAuthed();return;}
      if(r.status===429){msg.textContent="Too many attempts. Try again in "+(r.headers.get("Retry-After")||"60")+" seconds.";return;}
      msg.textContent="That key was not accepted.";
    }).catch(function(){msg.textContent="The server could not be reached.";});
  }
  document.getElementById("muxSignInBtn").addEventListener("click",submit);
  input.addEventListener("keydown",function(e){if(e.key==="Enter")submit();});
  input.focus();
}
// A 401 after sign-in (the session expired or the server restarted) asks again, then reloads.
function muxSignInAgain(){ if(!document.getElementById("muxSignIn"))muxShowSignIn(); }
(function(){
  var taken=muxTakeCode(location.hash);
  if(taken.code!==null){try{history.replaceState(null,"",location.pathname+location.search+taken.hash);}catch(e){}}
  var first=taken.code?muxSessionPost({BootstrapCode:taken.code}).then(function(r){return r.ok;}).catch(function(){return false;}):Promise.resolve(false);
  first.then(function(ok){
    return ok||fetch(BASE+"/v3.0/api/session").then(function(r){return r.ok;}).catch(function(){return false;});
  }).then(function(ok){if(ok)muxAuthed();else muxShowSignIn();});
})();
function wsUrl(ticket){return (location.protocol==="https:"?"wss":"ws")+"://"+location.host+BASE+"/v3.0/ws?ticket="+encodeURIComponent(ticket||"");}
// A WebSocket-shaped handle whose socket opens once a ticket arrives, so callers attach handlers synchronously.
function muxSocket(){
  var p={readyState:0,_stop:false,ws:null,closed:false,onopen:null,onclose:null,onerror:null,onmessage:null};
  p.send=function(d){if(p.ws)p.ws.send(d);};
  p.close=function(){p.closed=true;if(p.ws){try{p.ws.close();}catch(e){}}else{p.readyState=3;setTimeout(function(){if(p.onclose)p.onclose({});},0);}};
  api("/v3.0/api/ws-tickets","POST").then(function(t){
    if(p.closed)return;
    var ws=new WebSocket(wsUrl(t&&(t.Ticket||t.ticket)));p.ws=ws;
    ws.onopen=function(e){p.readyState=1;if(p.onopen)p.onopen(e);};
    ws.onmessage=function(e){if(p.onmessage)p.onmessage(e);};
    ws.onerror=function(e){if(p.onerror)p.onerror(e);};
    ws.onclose=function(e){p.readyState=3;if(p.onclose)p.onclose(e);};
  }).catch(function(){if(p.closed)return;p.readyState=3;if(p.onerror)p.onerror({});if(p.onclose)p.onclose({});});
  return p;
}
