/* Mux dashboard REST adapter for the /v3.0 contract (P3.1).
   The dashboard markup and handlers predate the v3 contract: they read PascalCase fields, expect whole collections, and
   save some collections as one list. This adapter keeps them working until the React dashboard (phase 4) replaces them:
   it sends each request to its v3 route, turns whole-list saves into per-record writes for the records that changed,
   and converts camelCase replies back to the PascalCase the handlers read. */
var MUX_MAPS={colors:1,args:1,metadata:1,providerState:1};
var _muxCache={};
function muxPascal(v,key){
  if(Array.isArray(v))return v.map(function(x){return muxPascal(x);});
  if(!v||typeof v!=="object"||MUX_MAPS[key])return v;
  var o={};for(var k in v){if(Object.prototype.hasOwnProperty.call(v,k))o[k.charAt(0).toUpperCase()+k.slice(1)]=muxPascal(v[k],k);}
  if(Array.isArray(o.Items)&&o.TotalCount!==undefined&&o.Count===undefined)o.Count=o.TotalCount;
  if(o.Code&&o.Message!==undefined&&o.Error===undefined)o.Error=o.Code;
  return o;
}
function muxRaw(path,method,body){
  method=method||"GET";
  if(method==="GET"&&path.indexOf("pageSize=")<0)path+=(path.indexOf("?")<0?"?":"&")+"pageSize=1000";
  return MUX_AUTH.then(function(){return fetch(BASE+path,{method:method,headers:{"Content-Type":"application/json"},body:body?JSON.stringify(body):undefined});})
    .then(function(r){return r.text().then(function(t){var j=null;try{j=t?JSON.parse(t):null;}catch(e){}
      if(r.status===401)muxSignInAgain();
      if(!r.ok){var err=new Error((j&&(j.message||j.Message))||("HTTP "+r.status));err.status=r.status;err.body=j;throw err;}return j;});});
}
function muxQuery(path,name){var m=new RegExp("[?&]"+name+"=([^&]*)").exec(path);return m?decodeURIComponent(m[1]):null;}
function muxEnc(s){return encodeURIComponent(s||"");}
function muxSame(a,b){return JSON.stringify(a)===JSON.stringify(b);}
/* Per-record save of a whole list: PUT changed records, POST new ones, DELETE those left out (when del is true). */
function muxSaveList(base,items,del,write){
  var before=_muxCache[base]||[],seen={},jobs=[];
  (items||[]).forEach(function(it){
    var id=it.Id||it.id,prior=null;
    for(var i=0;i<before.length;i++){if(id&&before[i].Id===id){prior=before[i];break;}}
    if(prior&&seen[id]){jobs.push(write?write(it,prior,true):muxRaw(base,"POST",it));return;}
    if(prior){seen[id]=1;if(!muxSame(prior,Object.assign({},prior,it)))jobs.push(write?write(it,prior,false):muxRaw(base+"/"+muxEnc(id),"PUT",it));}
    else jobs.push(write?write(it,null,false):muxRaw(base,"POST",it));
  });
  if(del)before.forEach(function(p){if(!seen[p.Id]&&!(items||[]).some(function(it){return it.Id===p.Id;}))jobs.push(muxRaw(base+"/"+muxEnc(p.Id),"DELETE"));});
  return jobs.reduce(function(a,j){return a.then(function(){return j;});},Promise.resolve());
}
function muxList(base){return muxRaw(base).then(function(r){var o=muxPascal(r);_muxCache[base]=o.Items||[];return o;});}
function muxEndpointWrite(it,prior,dup){
  if(dup)return muxRaw("/v3.0/api/endpoints/"+muxEnc(prior.Id)+"/duplicate","POST",{name:it.Name}).then(function(c){
    var patch=Object.assign({},it);delete patch.Id;delete patch.Name;return muxRaw("/v3.0/api/endpoints/"+muxEnc(c.id),"PATCH",patch);});
  if(prior)return muxRaw("/v3.0/api/endpoints/"+muxEnc(prior.Id),"PATCH",it);
  return muxRaw("/v3.0/api/endpoints","POST",it);
}
function muxPalettes(){return Promise.all([muxRaw("/v3.0/api/palettes"),muxRaw("/v3.0/api/palettes/active")]).then(function(r){
  var a=muxPascal(r[1]);a.Palettes=muxPascal(r[0]).Items;return a;});}
function muxHooks(){return Promise.all([muxList("/v3.0/api/hooks"),muxList("/v3.0/api/commands")]).then(function(r){return {Hooks:r[0].Items,Commands:r[1].Items};});}
function muxPricing(){return muxRaw("/v3.0/api/pricing/models").then(function(r){var m={};(r.items||[]).forEach(function(p){m[p.modelId]={inputPerMTok:p.inputPerMTok,cachedInputPerMTok:p.cachedInputPerMTok,outputPerMTok:p.outputPerMTok};});_muxCache.pricing=m;return {version:"",models:m};});}
function muxKeybindings(){return muxList("/v3.0/api/keybindings");}
function muxText(path){return MUX_AUTH.then(function(){return fetch(BASE+path);}).then(function(r){return r.text().then(function(t){
  if(r.status===401)muxSignInAgain();if(!r.ok){var j=null;try{j=JSON.parse(t);}catch(e){}var err=new Error((j&&j.message)||("HTTP "+r.status));err.status=r.status;throw err;}return t;});});}
/* Usage queries: inclusive Unix-millisecond from/to become ISO fromUtc and exclusive toUtc; page becomes pageNumber. */
function muxUsageQuery(path){var i=path.indexOf("?");if(i<0)return path;
  return path.slice(0,i+1)+path.slice(i+1).split("&").map(function(kv){var e=kv.indexOf("="),k=e<0?kv:kv.slice(0,e),v=e<0?"":kv.slice(e+1);
    if((k==="from"||k==="to")&&/^\d+$/.test(v))return k+"Utc="+encodeURIComponent(new Date(+v+(k==="to"?1:0)).toISOString());if(k==="page")return "pageNumber="+v;return kv;}).join("&");}
function muxSessionSave(body){var id=body&&(body.Id||body.id);
  if(!id)return muxRaw("/v3.0/api/sessions","POST",body).then(muxPascal);
  return muxRaw("/v3.0/api/sessions/"+muxEnc(id),"PUT",body).catch(function(e){if(e.status!==404)throw e;return muxRaw("/v3.0/api/sessions","POST",body);}).then(muxPascal);}
function muxSkills(){return muxList("/v3.0/api/skills");}
/* The per-record routes that replaced the 2.x session, skill, pack, prompt-catalog, and usage-event paths (P4.1). */
function muxRecordRoutes(path,p,method,body){var id=muxQuery(path,"id"),S="/v3.0/api/skills";
  if(p==="/v3.0/api/sessions/detail")return muxRaw("/v3.0/api/sessions/"+muxEnc(id)).then(muxPascal);
  if(p==="/v3.0/api/sessions"&&method==="PUT")return muxSessionSave(body);
  if(p==="/v3.0/api/sessions"&&method==="DELETE")return muxRaw("/v3.0/api/sessions/"+muxEnc(id),"DELETE").then(function(){return muxList("/v3.0/api/sessions");});
  if(p==="/v3.0/api/sessions/export")return muxText("/v3.0/api/sessions/"+muxEnc(id)+"/export?format="+muxEnc(muxQuery(path,"format")||"md")).then(function(t){
    var f=muxQuery(path,"format")==="html"?"html":"md";return {Format:f,Filename:id+"."+f,Content:t};});
  if(/^\/v3\.0\/api\/sessions\/[^/]+\/metadata$/.test(p)&&method==="POST")return muxRaw(p,"PUT",body).then(muxPascal);
  if(p==="/v3.0/api/prompts/catalog"&&method==="GET")return muxList("/v3.0/api/prompt-catalog");
  if(p==="/v3.0/api/prompts/catalog"&&method==="PUT"){var k="/v3.0/api/prompt-catalog/"+muxEnc(body.key||body.Key),c=body.content!=null?body.content:body.Content;
    return (c?muxRaw(k,"PUT",{content:c}):muxRaw(k,"DELETE")).then(muxPascal);}
  if(p===S+"/categories")return muxRaw("/v3.0/api/skill-categories").then(function(r){var it=(r&&r.items)||[];
    var used=it.filter(function(c){return c.count>0;}).map(muxPascal);return {Items:used,Count:used.length,Known:it.filter(function(c){return c.known;}).map(function(c){return c.category;})};});
  if(p===S+"/detail")return muxRaw(S+"/"+muxEnc(id)).then(muxPascal);
  if(p===S+"/category")return muxRaw(S+"/"+muxEnc(body.Id||body.id)+"/category","PUT",{category:body.Category!=null?body.Category:body.category}).then(muxPascal);
  if(p===S+"/enabled")return muxRaw(S+"/"+muxEnc(body.Id||body.id)+"/enabled","PUT",{enabled:body.Enabled!=null?body.Enabled:body.enabled}).then(muxSkills);
  if(p===S+"/body")return muxRaw(S+"/"+muxEnc(body.Id||body.id||body.Name),"PUT",{body:body.Body!=null?body.Body:body.body}).then(muxSkills);
  if(p===S&&method==="POST")return muxRaw(S,"POST",body).then(muxSkills);
  if(p===S&&method==="DELETE")return muxRaw(S+"/"+muxEnc(id),"DELETE").then(muxSkills);
  if(p===S+"/packs")return muxList("/v3.0/api/skill-packs");
  if(p===S+"/packs/install"||p===S+"/packs/remove")return muxRaw("/v3.0/api/skill-packs/"+muxEnc(body.Pack||body.pack)+(p===S+"/packs/install"?"/install":"/uninstall"),"POST",{skill:body.Skill||body.skill||null,force:!!(body.Force||body.force)}).then(muxPascal);
  if(p.indexOf(S+"/packs/")===0)return muxRaw("/v3.0/api/skill-packs/"+p.slice((S+"/packs/").length)).then(muxPascal);
  if(p==="/v3.0/api/usage/events"&&method==="DELETE")return muxRaw("/v3.0/api/usage/events/"+muxEnc(id),"DELETE").then(muxPascal);
  if(p.indexOf("/v3.0/api/usage/")===0&&p!=="/v3.0/api/usage/pricing"&&method==="GET")return muxRaw(muxUsageQuery(path)).then(muxPascal);
  return null;
}
function muxSearch(){return muxRaw("/v3.0/api/search/settings").then(function(r){var o=muxPascal(r);_muxCache["/v3.0/api/search/providers"]=o.Providers||[];return o;});}
function api(path,method,body){
  method=method||"GET";var p=path.split("?")[0],q,moved=muxRecordRoutes(path,p,method,body);if(moved)return moved;
  if(p==="/v3.0/api/endpoints/detail"||(p==="/v3.0/api/endpoints"&&method==="GET"))return muxList("/v3.0/api/endpoints");
  if(p==="/v3.0/api/endpoints"&&method==="PUT")return muxSaveList("/v3.0/api/endpoints",body&&body.Items,false,muxEndpointWrite).then(function(){return muxList("/v3.0/api/endpoints");});
  if(p==="/v3.0/api/endpoints"&&method==="DELETE")return muxRaw("/v3.0/api/endpoints/"+muxEnc(muxQuery(path,"name")),"DELETE").then(function(){return muxList("/v3.0/api/endpoints");});
  if(p==="/v3.0/api/endpoints/models")return muxRaw("/v3.0/api/endpoints/"+muxEnc(muxQuery(path,"name"))+"/models").then(muxPascal).catch(function(e){
    if(e.status!==502)throw e;return {Success:false,ErrorCode:(e.body&&e.body.detailCode)||"",ErrorMessage:e.message,Models:[]};});
  if(p==="/v3.0/api/model/load")return muxRaw("/v3.0/api/endpoints/"+muxEnc(body&&body.Endpoint)+"/load","POST",{}).then(muxPascal).catch(function(e){
    if(e.status!==502)throw e;return {Ok:false,Reachable:false,Error:e.message};});
  if(p==="/v3.0/api/chat/approve")return muxRaw("/v3.0/api/runs/"+muxEnc(body.RunId)+"/approvals/"+muxEnc(body.ToolCallId),"POST",{decision:body.Decision}).then(muxPascal);
  if(p==="/v3.0/api/chat/answer")return muxRaw("/v3.0/api/runs/"+muxEnc(body.RunId)+"/questions/"+muxEnc(body.QuestionId)+"/answer","POST",body).then(muxPascal);
  if((p==="/v3.0/api/prompts"||p==="/v3.0/api/subagents"||p==="/v3.0/api/mcp-servers")&&method==="GET")return muxList(p);
  if((p==="/v3.0/api/prompts"||p==="/v3.0/api/subagents"||p==="/v3.0/api/mcp-servers")&&method==="PUT")return muxSaveList(p,body&&body.Items,true).then(function(){
    var act=p==="/v3.0/api/prompts"&&(body.Items||[]).filter(function(x){return x.IsActive;})[0];
    return act?muxList(p).then(function(l){var m=(l.Items||[]).filter(function(x){return x.Name===act.Name;})[0];return m&&!m.IsActive?muxRaw(p+"/"+muxEnc(m.Id)+"/activate","POST"):null;}):null;}).then(function(){return muxList(p);});
  if(p==="/v3.0/api/mcp-servers"&&method==="DELETE")return muxRaw(p+"/"+muxEnc(muxQuery(path,"name")),"DELETE").then(function(){return muxList(p);});
  if(p==="/v3.0/api/mcp-servers/validate"&&body&&!body.Server&&body.Name)return muxRaw("/v3.0/api/mcp-servers/"+muxEnc(body.Name)+"/validate","POST",{timeoutSeconds:body.TimeoutSeconds}).then(muxPascal);
  if(p==="/v3.0/api/hooks"&&method==="GET")return muxHooks();
  if(p==="/v3.0/api/hooks"&&method==="PUT")return muxSaveList("/v3.0/api/hooks",body.Hooks,true).then(function(){return muxSaveList("/v3.0/api/commands",body.Commands,true);}).then(muxHooks);
  if(p==="/v3.0/api/keybindings"&&method==="GET")return muxKeybindings();
  if(p==="/v3.0/api/keybindings"&&method==="PUT"){var kb=_muxCache["/v3.0/api/keybindings"]||[],want={};(body.Items||[]).forEach(function(k){if(k.CommandId)want[k.CommandId]=k.Chord||null;});
    var jobs=[];Object.keys(want).forEach(function(c){var o=kb.filter(function(k){return k.CommandId===c;})[0];if(!o||o.Chord!==want[c])jobs.push(muxRaw(p+"/"+muxEnc(c),"PUT",{chord:want[c]}));});
    kb.forEach(function(k){if(!(k.CommandId in want))jobs.push(muxRaw(p+"/"+muxEnc(k.CommandId),"DELETE"));});return Promise.all(jobs).then(muxKeybindings);}
  if(p==="/v3.0/api/usage/pricing"&&method==="GET")return muxPricing();
  if(p==="/v3.0/api/usage/pricing"&&method==="PUT"){var old=_muxCache.pricing||{},nw=(body&&body.models)||{},pj=[];
    Object.keys(nw).forEach(function(k){if(!muxSame(old[k],nw[k]))pj.push(muxRaw("/v3.0/api/pricing/models/"+muxEnc(k),"PUT",nw[k]));});
    Object.keys(old).forEach(function(k){if(!(k in nw))pj.push(muxRaw("/v3.0/api/pricing/models/"+muxEnc(k),"DELETE"));});return Promise.all(pj).then(muxPricing);}
  if(p==="/v3.0/api/search"&&method==="GET")return muxSearch();
  if(p==="/v3.0/api/search"&&method==="PUT")return muxRaw("/v3.0/api/search/settings","PUT",{enabled:body.Enabled,allowFallback:body.AllowFallback}).then(function(){
    var cur=_muxCache["/v3.0/api/search/providers"]||[];(body.Providers||[]).forEach(function(n){var o=cur.filter(function(c){return c.Name===n.Name;})[0];if(o&&!n.Id)n.Id=o.Id;});
    return muxSaveList("/v3.0/api/search/providers",body.Providers,true);}).then(muxSearch);
  if(p.indexOf("/v3.0/api/search/providers/")===0&&method==="DELETE")return muxRaw(p,"DELETE").then(muxSearch);
  if(p==="/v3.0/api/palettes"&&method==="GET")return muxPalettes();
  if(p==="/v3.0/api/palettes/active"&&method==="PUT")return muxRaw(p,"PUT",body).then(muxPalettes);
  if(p==="/v3.0/api/palettes"&&method==="PUT"){var pal=body.Palette||{};return muxRaw("/v3.0/api/palettes/"+muxEnc(pal.Id)).then(function(){return muxRaw("/v3.0/api/palettes/"+muxEnc(pal.Id),"PUT",pal);},function(e){if(e.status!==404)throw e;return muxRaw("/v3.0/api/palettes","POST",pal);})
    .then(function(){return body.Activate?muxRaw("/v3.0/api/palettes/active","PUT",{id:pal.Id}):null;}).then(muxPalettes);}
  if(p==="/v3.0/api/palettes"&&method==="DELETE")return muxRaw("/v3.0/api/palettes/"+muxEnc(muxQuery(path,"id")),"DELETE").then(muxPalettes);
  return muxRaw(path,method,body).then(muxPascal);
}
