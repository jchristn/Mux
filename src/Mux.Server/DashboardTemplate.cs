namespace Mux.Server
{
    /// <summary>
    /// The self-contained HTML/CSS/JavaScript markup for the single-page dashboard served at
    /// <c>/dashboard</c>, with <c>__MUX_*__</c> placeholders replaced at render time by
    /// <see cref="DashboardPage.Render(string, string?)"/>. Kept separate so the page logic stays small and
    /// readable; all assets are inlined so the page has no external dependencies.
    /// </summary>
    internal static class DashboardTemplate
    {
        /// <summary>
        /// Dashboard page markup. Placeholders: <c>__MUX_AUTH_JS__</c>, <c>__MUX_BASE_PATH__</c>, <c>__MUX_VERSION__</c>,
        /// <c>__LOGO_DARK__</c>, <c>__LOGO_LIGHT__</c>, <c>__LOGO_GREY__</c>, and
        /// <c>__SLASH_COMPLETION_JS__</c>.
        /// </summary>
        public const string Html = """
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>mux dashboard</title>
<link rel="icon" href="__LOGO_GREY__">
<style>
:root{
  --bg:#f6f7f8; --panel:#ffffff; --panel-2:#eef2f5; --line:#d7dde3;
  --text:#1f252b; --muted:#65717d; --accent:#167a5b; --accent-2:#0f6248;
  --danger:#c2413a; --sidebar:#20242a; --sidebar-text:#e7edf2; --sidebar-muted:#8b97a3;
  /* Token heatmap shades 1-4 (low to high): one green hue, light to dark, validated for monotone lightness,
     visible steps, and >= 2:1 contrast for the lightest step on the panel. No usage is a neutral light grey
     (--heat-0, OKLab L 0.926 vs 0.755 for the first green), never white and never a colored border. */
  --heat-0:#e3e7eb; --heat-1:#6cc596; --heat-2:#35a571; --heat-3:#17784f; --heat-4:#0a4d33;
  --radius:8px; font-family:Inter,ui-sans-serif,system-ui,-apple-system,Segoe UI,Roboto,sans-serif;
}
:root[data-theme="dark"]{
  --bg:#101418; --panel:#171d23; --panel-2:#202832; --line:#303a45;
  --text:#eef3f8; --muted:#9aa7b4; --accent:#39a37f; --accent-2:#2b8567;
  --danger:#f26b61; --sidebar:#0c0f13; --sidebar-text:#e7edf2; --sidebar-muted:#7d8894;
  /* Dark theme: the same hue, dark to bright; the darkest step clears 2:1 on the dark panel. No usage is a dark
     grey (OKLab L 0.330 vs 0.472 for the first green). */
  --heat-0:#2e3640; --heat-1:#1f6b48; --heat-2:#2f9a66; --heat-3:#4fc98a; --heat-4:#9be8bd;
}
*{box-sizing:border-box}
html,body{height:100%;margin:0}
body{background:var(--bg);color:var(--text);font-size:14px;line-height:1.5}
.app{display:grid;grid-template-columns:236px minmax(0,1fr);height:100vh}
.sidebar{background:var(--sidebar);color:var(--sidebar-text);display:flex;flex-direction:column;overflow-y:auto}
.brand{display:flex;align-items:center;gap:10px;padding:16px 18px;font-weight:700;font-size:18px}
.brand img{width:26px;height:26px;border-radius:5px;background:#fff;padding:2px}
.nav-group{padding:4px 10px}
.nav-label{color:var(--sidebar-muted);font-size:11px;text-transform:uppercase;letter-spacing:.06em;padding:8px 10px 4px}
.nav-item{display:flex;align-items:center;gap:10px;padding:5px 12px;border-radius:6px;color:var(--sidebar-text);cursor:pointer;font-size:14px;user-select:none}
.nav-item:hover{background:rgba(255,255,255,.06)}
.nav-item.active{background:var(--accent);color:var(--accent-text,#fff)}
.sidebar-foot{margin-top:auto;padding:12px 18px;color:var(--sidebar-muted);font-size:12px}
.main{display:flex;flex-direction:column;min-width:0;height:100vh}
.topbar{height:56px;flex:none;display:flex;align-items:center;justify-content:space-between;gap:12px;padding:0 20px;border-bottom:1px solid var(--line);background:var(--panel)}
.topbar h1{font-size:16px;margin:0;font-weight:600;flex:1 1 auto;min-width:4em;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.topbar .right{display:flex;align-items:center;gap:14px;color:var(--muted);font-size:13px}
.iconbtn{background:none;border:1px solid var(--line);color:var(--text);border-radius:6px;padding:6px 10px;cursor:pointer;font-size:13px}
.iconbtn:hover{border-color:var(--accent);color:var(--accent)}
.iconbtn.icononly{display:inline-flex;align-items:center;justify-content:center;width:34px;height:34px;padding:0}
.iconbtn.icononly svg{display:block}
.view{flex:1;min-height:0;overflow:auto;display:none}
.view.active{display:flex;flex-direction:column}
/* chat */
.chatwrap{flex:1;min-height:0;display:grid;grid-template-columns:var(--convos-w,248px) minmax(0,1fr)}
.convos{position:relative;display:flex;flex-direction:column;min-height:0;min-width:0;border-right:1px solid var(--line);background:var(--panel)}
.convos-head{height:64px;box-sizing:border-box;padding:0 12px;display:flex;align-items:center;gap:8px;border-bottom:1px solid var(--line)}
.convos-head .btn{flex:1;height:36px;display:inline-flex;align-items:center;justify-content:center;padding:0 10px;box-sizing:border-box}
.convos-head .btn.icon{flex:0 0 auto;width:40px}
.convo-list{flex:1;overflow-y:auto;padding:6px}
.convo-empty{color:var(--muted);font-size:12px;padding:14px 10px;text-align:center}
.convo-item{display:flex;align-items:center;gap:6px;padding:8px 10px;border-radius:6px;cursor:pointer;color:var(--text)}
.convo-item:hover{background:var(--hover,rgba(127,127,127,.10))}
.convo-item.active{background:var(--accent);color:var(--accent-text,#fff)}
.convo-item .ct{flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:13px}
.convo-item .convo-menu{display:none;background:none;border:none;cursor:pointer;color:inherit;font-size:16px;line-height:1;padding:2px 6px;border-radius:4px;flex:none}
.convo-item:hover .convo-menu,.convo-item.active .convo-menu{display:inline-flex}
.convo-item .convo-menu:hover{background:rgba(127,127,127,.25)}
.convo-selbar{display:none;flex-wrap:wrap;align-items:center;gap:6px;padding:8px 12px;border-bottom:1px solid var(--line);font-size:12px;box-sizing:border-box;min-width:0}
.convos.selecting .convo-selbar{display:flex}
.convo-selbar .cnt{flex:1 0 100%;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.convo-selbar .btn{flex:1 1 0;min-width:0;height:28px;padding:0 6px;font-size:12px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.convo-item .csel{margin:0;flex:none;width:15px;height:15px;accent-color:var(--accent);pointer-events:none}
.convos.selecting .convo-item{user-select:none}
.convos.selecting .convo-item.active{background:transparent;color:var(--text);box-shadow:inset 3px 0 0 var(--accent)}
.convos.selecting .convo-item.selected{background:color-mix(in srgb,var(--accent) 16%,transparent)}
.convos.selecting .convo-item .convo-menu{display:none}
.convo-resizer{position:absolute;top:0;right:-4px;width:8px;height:100%;cursor:col-resize;z-index:5;touch-action:none;outline:none}
.convo-resizer:hover,.convo-resizer:focus-visible,.convo-resizer.dragging{background:linear-gradient(to right,transparent 3px,var(--accent) 3px,var(--accent) 5px,transparent 5px)}
body.resizing-convos{cursor:col-resize;user-select:none}
.pickhead{display:flex;gap:8px;margin-bottom:10px}
.picklist{max-height:min(50vh,360px);overflow-y:auto;display:flex;flex-direction:column;gap:2px}
.pickrow{display:flex;align-items:center;gap:8px;padding:6px 8px;border-radius:6px;cursor:pointer}
.pickrow:hover{background:rgba(127,127,127,.12)}
.pickrow span{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.cwd-group{display:inline-flex;align-items:center;flex:0 1 320px;min-width:0}
.autoapprove{display:inline-flex;align-items:center;gap:6px;font-size:13px;color:var(--muted);cursor:pointer;white-space:nowrap;user-select:none;min-width:0;flex:0 1 auto}.autoapprove span{overflow:hidden;text-overflow:ellipsis}.autoapprove input{margin:0;cursor:inherit}.autoapprove.on{color:var(--text)}.autoapprove.disabled{opacity:.55;cursor:not-allowed}
.autoapprove-note{display:flex;align-items:center;gap:6px;font-size:12px;color:var(--muted);padding:6px 20px 0}.autoapprove-note[hidden]{display:none}.autoapprove-note::before{content:"";width:7px;height:7px;border-radius:50%;background:var(--warning,#d4a017);flex:none}
.cwd-input{flex:1 1 auto;min-width:120px;width:100%}
#cloudCard .row{margin-top:14px}
#cloudCard .hint{margin-top:-4px}
#cloudCard .hint.cloud-signup{margin:12px 0 0}
#cloudCard .cloud-signup a{color:var(--accent);font-weight:600;text-decoration:none}
#cloudCard .cloud-signup a:hover{text-decoration:underline}
.btn.cloud-link{text-decoration:none;display:inline-flex;align-items:center}
.cwd-input:disabled{opacity:.7}
.cloud-notice{border-left:3px solid var(--accent,#4ade80);padding-left:10px}
.cloud-status{display:flex;flex-wrap:wrap;align-items:center;gap:8px;min-height:32px}
.cloud-reason{color:var(--muted);font-size:13px;line-height:1.4}
.cloud-reason:empty{display:none}
.badge.status.warn{color:var(--warning)}.badge.status.warn::before{background:var(--warning)}
.chat-title{color:var(--muted);font-size:13px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;max-width:40vw}
@media(max-width:820px){.chatwrap{grid-template-columns:1fr}.convos{display:none}}
.chat{display:grid;grid-template-rows:auto 1fr auto;height:100%;min-height:0}
.chat-toolbar{min-height:64px;box-sizing:border-box;display:flex;flex-wrap:wrap;align-items:center;gap:8px 12px;padding:6px 20px;border-bottom:1px solid var(--line);background:var(--panel)}
.chat-toolbar label{font-size:12px;color:var(--muted);margin-right:6px}
@media(max-width:820px){.chat-toolbar{height:auto;min-height:64px;flex-wrap:wrap;padding:10px 14px;gap:8px 12px}.chat-toolbar #endpointSelect{min-width:0!important;flex:1 1 160px}.cwd-group{flex:1 1 100%}.chat-toolbar .grow{display:none}.chat-title{max-width:100%}}
select,input,textarea{background:var(--panel);color:var(--text);border:1px solid var(--line);border-radius:6px;padding:8px 10px;font-size:14px;font-family:inherit}
select:focus,input:focus,textarea:focus{outline:none;border-color:var(--accent)}
.grow{flex:1}
.btn{background:var(--accent);color:var(--accent-text,#fff);border:none;border-radius:6px;padding:8px 14px;cursor:pointer;font-size:14px;font-weight:500}
.btn:hover{background:var(--accent-2)}
.btn.secondary{background:transparent;color:var(--text);border:1px solid var(--line)}
.messages{overflow-y:auto;padding:24px max(20px,7vw);display:flex;flex-direction:column;gap:16px}
.msg{display:flex;flex-direction:column}
.msg.user{align-items:flex-end}
.bubble{max-width:min(760px,100%);padding:12px 15px;border-radius:8px;background:var(--panel-2);white-space:normal;word-wrap:break-word}
.msg.assistant .bubble{position:relative}
.model-switch{color:var(--muted);font-size:12px;margin:14px 0;padding:8px 12px;border-left:2px solid var(--accent)}
.msgcopy{position:absolute;bottom:6px;right:6px;background:var(--panel);border:1px solid var(--line);border-radius:5px;color:var(--muted);cursor:pointer;font-size:12px;line-height:1;padding:3px 6px;opacity:0;transition:opacity .12s}
.msg.assistant .bubble:hover .msgcopy{opacity:1}
.msgcopy:hover{color:var(--accent);border-color:var(--accent)}
.msgcopy.ok{opacity:1;color:var(--accent);border-color:var(--accent)}
.msg.user .bubble{background:color-mix(in srgb,var(--accent) 18%,var(--panel))}
.bubble pre{background:#2f343a;color:#f6f8fa;border:1px solid #4b5563;border-radius:6px;padding:12px;overflow:auto;font-size:13px}
.bubble code{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:13px}
.bubble :not(pre)>code{background:color-mix(in srgb,var(--text) 8%,transparent);border:1px solid var(--line);border-radius:5px;padding:1px 5px}
.bubble table.mdtable{border-collapse:collapse;margin:.5em 0;font-size:13px;display:block;overflow-x:auto;max-width:100%}
.bubble table.mdtable th,.bubble table.mdtable td{border:1px solid var(--line);padding:6px 10px;text-align:left;vertical-align:top}
.bubble table.mdtable th{background:var(--panel-2);font-weight:600}
.bubble p{margin:.4em 0}
.bubble p:first-child{margin-top:0}.bubble p:last-child{margin-bottom:0}
.bubble h1,.bubble h2,.bubble h3,.bubble h4,.bubble h5,.bubble h6{margin:.6em 0 .3em;line-height:1.25}
.bubble h1{font-size:1.35em}.bubble h2{font-size:1.2em}.bubble h3{font-size:1.08em}
.bubble ul,.bubble ol{margin:.4em 0;padding-left:1.5em}
.bubble li{margin:.15em 0}
.bubble li>ul,.bubble li>ol{margin:.15em 0}
.bubble blockquote{margin:.5em 0;padding:.1em .9em;border-left:3px solid var(--accent);color:var(--muted)}
.bubble a{color:var(--accent);text-decoration:underline}
.bubble em{font-style:italic}
.bubble strong{font-weight:600}
.bubble>*:first-child{margin-top:0}.bubble>*:last-child{margin-bottom:0}
/* per-turn stats info affordance */
.meta{display:flex;align-items:center;gap:8px}
.statinfo{position:relative;display:inline-flex;align-items:center;justify-content:center;width:15px;height:15px;border-radius:50%;border:1px solid var(--line);color:var(--muted);font-size:10px;font-style:normal;font-weight:700;cursor:default;user-select:none}
.statinfo:hover{border-color:var(--accent);color:var(--accent)}
.stattip{position:fixed;z-index:40;box-sizing:border-box;min-width:0;width:max-content;background:var(--panel);color:var(--text);border:1px solid var(--line);border-radius:8px;box-shadow:0 6px 24px rgba(0,0,0,.18);padding:10px 12px;font-size:12px;font-weight:400;visibility:hidden;opacity:0;pointer-events:none;overflow:auto;white-space:normal}
.statinfo.tip-open .stattip{visibility:visible;opacity:1;pointer-events:auto}
.stattip .r{display:flex;justify-content:space-between;gap:18px;padding:2px 0}
.stattip .r span{min-width:0;overflow-wrap:anywhere}
.stattip .r span:first-child{color:var(--muted)}
.stattip .r span:last-child{font-variant-numeric:tabular-nums}
.think{border-left:2px solid var(--border);padding:0 0 0 8px;margin:0 0 8px 0}
.think>summary{color:var(--muted);font-size:12px;cursor:pointer;list-style:none;user-select:none;padding:2px 0}
.think>summary::-webkit-details-marker{display:none}
.think>summary::before{content:"\25B8 ";color:var(--muted)}
.think[open]>summary::before{content:"\25BE "}
.think .think-body{color:var(--muted);font-size:12px;line-height:1.5;white-space:pre-wrap;padding:2px 0 4px 0;max-height:240px;overflow:auto}
.tools{display:flex;flex-direction:column;gap:3px;margin:0 0 8px 0}
.toolrow{font-size:12px;color:var(--muted);font-family:ui-monospace,SFMono-Regular,Menlo,monospace}
.toolrow.ok{color:var(--accent)}
.toolrow.fail{color:#e5534b}
.toolrow .ms{opacity:.7}
.model-status{font-size:12px;color:var(--muted)}
.model-status.ready{color:var(--accent)}
.model-status.warn{color:#bf8700}
.model-status.err{color:#e5534b}
.thinking{display:flex;gap:5px;padding:4px 0}
.thinking span{width:7px;height:7px;border-radius:50%;background:var(--accent);animation:pulse 1.2s infinite}
.thinking span:nth-child(2){animation-delay:.2s}
.thinking span:nth-child(3){animation-delay:.4s}
@keyframes pulse{0%,60%,100%{opacity:.3}30%{opacity:1}}
.meta{font-size:11px;color:var(--muted);margin-top:4px}
.composer{position:relative;border-top:1px solid var(--line);background:var(--panel);padding:14px 20px;display:flex;gap:10px;align-items:flex-end}
.slash-completion{position:absolute;bottom:100%;left:20px;right:74px;max-height:220px;overflow-y:auto;padding:4px;background:var(--panel);border:1px solid var(--line);border-radius:6px;z-index:10}
.slash-completion[hidden]{display:none}
.slash-option{display:block;width:100%;text-align:left;border:0;background:transparent;color:var(--text);padding:6px 10px;cursor:pointer}
.slash-option.selected,.slash-option:hover{background:var(--accent);color:white}
.composer textarea{flex:1;resize:none;max-height:180px;min-height:44px}
.composer .send{width:44px;height:44px;border-radius:50%;flex:none;display:flex;align-items:center;justify-content:center;font-size:18px;padding:0}
.disclaimer{font-size:11px;color:var(--muted);text-align:center;padding:0 20px 10px}
/* forms / cards */
.pad{padding:24px 28px;max-width:900px}
.card{background:var(--panel);border:1px solid var(--line);border-radius:var(--radius);padding:18px 20px;margin-bottom:18px}
.card h2{font-size:15px;margin:0 0 4px}
.card .hint{color:var(--muted);font-size:12px;margin:0 0 14px}
.field{display:grid;grid-template-columns:230px 1fr;gap:12px;align-items:center;padding:7px 0}
.field label{font-size:13px}
.field .sub{color:var(--muted);font-size:11px}
.row{display:flex;gap:10px;align-items:center;flex-wrap:wrap}
.toast{position:fixed;bottom:20px;right:20px;background:var(--accent);color:var(--accent-text,#fff);padding:12px 18px;border-radius:8px;opacity:0;transform:translateY(8px);transition:.25s;pointer-events:none;z-index:50}
.toast.show{opacity:1;transform:none}
.toast.err{background:var(--danger)}
table.info{width:100%;border-collapse:collapse;font-size:13px}
table.info td{padding:6px 8px;border-bottom:1px solid var(--line)}
table.info td:first-child{color:var(--muted);width:180px}
.pill{display:inline-block;padding:2px 9px;border-radius:999px;font-size:12px;background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--accent)}
.empty{color:var(--muted);padding:40px;text-align:center}
/* full-width config pages */
.padw{padding:22px 26px}
.pagehead{display:flex;align-items:center;justify-content:space-between;margin-bottom:16px;gap:12px;flex-wrap:wrap}
.pagehead .desc{color:var(--muted);font-size:13px;flex:1;min-width:0}
/* data tables */
table.grid{width:100%;border-collapse:collapse;background:var(--panel);border:1px solid var(--line);border-radius:10px;overflow:hidden}
table.grid th{text-align:left;font-size:11px;text-transform:uppercase;letter-spacing:.05em;color:var(--muted);font-weight:600;padding:11px 14px;border-bottom:1px solid var(--line);background:var(--panel-2)}
table.grid td{padding:11px 14px;border-bottom:1px solid var(--line);font-size:13px;vertical-align:middle}
table.grid tr:last-child td{border-bottom:none}
table.grid tbody tr:hover td{background:var(--panel-2)}
table.grid td.mono{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:12px;color:var(--muted)}
.rowactions{display:flex;gap:2px;justify-content:flex-end}
.iconact{background:none;border:1px solid transparent;border-radius:6px;padding:6px;cursor:pointer;color:var(--muted);display:inline-flex;align-items:center;justify-content:center;line-height:0}
.iconact:hover{color:var(--accent);border-color:var(--line);background:var(--panel-2)}
.iconact.danger:hover{color:var(--danger)}
.iconact svg{width:16px;height:16px;display:block;pointer-events:none}
.tag{display:inline-block;padding:1px 8px;border-radius:999px;font-size:11px;background:var(--panel-2);border:1px solid var(--line);color:var(--muted)}
.tag.on{background:color-mix(in srgb,var(--accent) 16%,transparent);border-color:transparent;color:var(--accent)}
.tag.off{opacity:.7}
/* modal */
.modal-overlay{position:fixed;inset:0;background:rgba(6,9,12,.55);display:none;align-items:center;justify-content:center;z-index:100;padding:22px}
.modal-overlay.show{display:flex}
.modal{background:var(--panel);border:1px solid var(--line);border-radius:14px;width:100%;max-width:560px;max-height:88vh;display:flex;flex-direction:column;box-shadow:0 24px 70px rgba(0,0,0,.4)}
.modal.wide{max-width:760px}
.modal-head{display:flex;align-items:center;justify-content:space-between;padding:16px 20px;border-bottom:1px solid var(--line)}
.modal-head h3{margin:0;font-size:15px;font-weight:600}
.modal-x{background:none;border:none;color:var(--muted);font-size:20px;cursor:pointer;line-height:1;padding:0 4px}
.modal-x:hover{color:var(--text)}
.modal-body{padding:16px 20px;overflow:auto}
.modal-body .field{grid-template-columns:190px 1fr}
.modal-foot{padding:14px 20px;border-top:1px solid var(--line);display:flex;justify-content:flex-end;gap:10px}
.btn.danger{background:var(--danger);color:#fff}
@media(max-width:820px){.modal-body .field{grid-template-columns:1fr}}
@media(max-width:820px){.app{grid-template-columns:1fr}.sidebar{display:none}.field{grid-template-columns:1fr}}
/* ================= UX polish ================= */
:root{--shadow:0 1px 2px rgba(16,24,32,.05),0 3px 14px rgba(16,24,32,.05)}
:root[data-theme="dark"]{--shadow:0 1px 2px rgba(0,0,0,.3),0 6px 22px rgba(0,0,0,.35)}
/* palette caret, selection, picker, and color fields */
input,textarea,[contenteditable]{caret-color:var(--cursor,var(--accent))}
::selection{background:var(--selection,rgba(127,127,127,.35));color:var(--text)}
.pal-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(180px,1fr));gap:10px}
.pal-card{display:flex;flex-direction:column;gap:8px;text-align:left;padding:10px 12px;border:1px solid var(--line);border-radius:8px;background:var(--panel);color:var(--text);cursor:pointer;font-family:inherit;font-size:13px}
.pal-card:hover{outline:2px solid var(--accent);outline-offset:1px}
.pal-card.active{outline:2px solid var(--accent);outline-offset:1px;box-shadow:var(--shadow)}
.pal-name{font-weight:600}
.pal-tag{font-weight:500;font-size:11px}
.pal-sample{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:12px;padding:4px 8px;border-radius:5px}
.pal-caret{display:inline-block;width:7px;height:13px;margin-left:2px;vertical-align:-2px;animation:palblink 1.06s steps(1) infinite}
@keyframes palblink{50%{opacity:0}}
.pal-dots{display:flex;gap:4px;flex-wrap:wrap}
.pal-dot{width:14px;height:14px;border-radius:50%;border:1px solid rgba(127,127,127,.45)}
.colorfield{display:flex;gap:8px;align-items:center}
.colorfield input[type=color]{width:42px;height:34px;padding:2px;border:1px solid var(--line);border-radius:6px;background:var(--panel)}
.colorfield input[type=text]{flex:1}
.imp-list{max-height:52vh;overflow:auto;display:flex;flex-direction:column;gap:4px}
.imp-row{display:flex;gap:8px;align-items:center;padding:4px 6px;border-radius:5px}
.imp-row:hover{background:var(--hover,rgba(127,127,127,.1))}
body{-webkit-font-smoothing:antialiased;text-rendering:optimizeLegibility}
.brand{font-size:17px}.brand img{box-shadow:0 1px 3px rgba(0,0,0,.25)}
.nav-item{margin:0;transition:background .12s,color .12s;border:none;background:none;width:100%;font-family:inherit;font-size:14px;text-align:left}
.nav-item:focus-visible{outline:2px solid var(--accent);outline-offset:-2px}
.nav-item.active{background:rgba(255,255,255,.09);color:var(--sidebar-text,#fff);position:relative}
.nav-item.active::before{content:"";position:absolute;left:-10px;top:4px;bottom:4px;width:3px;border-radius:0 3px 3px 0;background:var(--accent)}
.topbar h1{font-size:17px}
.btn{border-radius:7px;box-shadow:var(--shadow);transition:background .12s,transform .05s,box-shadow .12s;font-weight:550}
.btn:active{transform:translateY(1px)}
.btn.secondary{box-shadow:none}
.btn.secondary:hover{border-color:var(--accent);color:var(--accent);background:color-mix(in srgb,var(--accent) 8%,transparent)}
select,input,textarea{transition:border-color .12s,box-shadow .12s}
select:focus,input:focus,textarea:focus{box-shadow:0 0 0 3px color-mix(in srgb,var(--accent) 22%,transparent)}
.padw{padding:22px 26px 40px}
.pagehead{align-items:flex-end;padding-bottom:14px;border-bottom:1px solid var(--line)}
.pagehead .desc{font-size:12.5px;line-height:1.55}
table.grid{box-shadow:var(--shadow)}
table.grid td{padding:12px 14px}
table.grid td:first-child{font-weight:550;color:var(--text)}
table.grid tbody tr{transition:background .1s}
.rowclick tbody tr{cursor:pointer}
.rowactions{cursor:default}
th.actcell,td.actcell{width:44px;text-align:right}
.rowmenu-btn{background:none;border:1px solid transparent;border-radius:7px;width:30px;height:30px;cursor:pointer;color:var(--muted);font-size:18px;line-height:1;display:inline-flex;align-items:center;justify-content:center}
.rowmenu-btn:hover,.rowmenu-btn.open{color:var(--text);border-color:var(--line);background:var(--panel-2)}
.ctxmenu{position:fixed;z-index:200;min-width:168px;max-width:260px;background:var(--panel);border:1px solid var(--line);border-radius:10px;box-shadow:0 14px 44px rgba(0,0,0,.3);padding:6px;display:flex;flex-direction:column}
.ctxitem{background:none;border:none;text-align:left;padding:8px 12px;border-radius:7px;cursor:pointer;color:var(--text);font-size:13px;white-space:nowrap}
.ctxitem:hover{background:var(--panel-2)}
.ctxitem.danger{color:var(--danger)}
.ctxitem.danger:hover{background:color-mix(in srgb,var(--danger) 12%,transparent)}
.ctxsep{height:1px;background:var(--line);margin:5px 6px}
.rowactions{gap:4px;align-items:center}
.iconact{width:30px;height:30px;padding:0;transition:.12s}
.iconact:hover{background:color-mix(in srgb,var(--accent) 10%,transparent)}
.iconact.danger:hover{background:color-mix(in srgb,var(--danger) 10%,transparent)}
.iconact.on{color:var(--accent)}
.minibtn{font-size:11px;font-weight:650;letter-spacing:.02em;padding:6px 9px;border-radius:6px;border:1px solid var(--line);background:var(--panel);color:var(--muted);cursor:pointer;line-height:1}
.minibtn:hover{border-color:var(--accent);color:var(--accent);background:color-mix(in srgb,var(--accent) 8%,transparent)}
.empty{padding:52px 20px;color:var(--muted);display:flex;flex-direction:column;align-items:center;gap:12px;text-align:center}
.empty .eicon{font-size:30px;opacity:.55;line-height:1}
.form-section{font-size:11px;text-transform:uppercase;letter-spacing:.06em;color:var(--muted);font-weight:700;margin:18px 0 4px;padding-bottom:7px;border-bottom:1px solid var(--line)}
.form-section:first-child{margin-top:2px}
.modal-overlay{backdrop-filter:blur(3px)}
.modal-head h3{font-size:15px;letter-spacing:-.01em}
.modal-body .field{grid-template-columns:170px 1fr;align-items:center;padding:8px 0}
.modal-body .field.tall{align-items:start}
.modal-body .field.tall label{padding-top:8px}
.modal-body textarea{width:100%;font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:12.5px}
.modal-body input[type=checkbox]{width:18px;height:18px;justify-self:start;accent-color:var(--accent)}
.chips{display:flex;flex-wrap:wrap;gap:7px}
.chip{display:inline-flex;align-items:center;gap:7px;border:1px solid var(--line);border-radius:999px;padding:6px 12px;font-size:12.5px;cursor:pointer;user-select:none;color:var(--muted);background:var(--panel);transition:.12s}
.chip:hover{border-color:var(--accent);color:var(--text)}
.chip input[type=checkbox]{width:15px;height:15px;margin:0;accent-color:var(--accent);cursor:pointer}
.chip:has(input:checked){background:color-mix(in srgb,var(--accent) 15%,transparent);border-color:transparent;color:var(--text);font-weight:600}
.tag{font-weight:600;padding:2px 9px}
.meta{display:flex;align-items:center;gap:8px;font-size:11px;color:var(--muted);margin-top:5px}
.msg .bubble{box-shadow:var(--shadow)}
.composer textarea{border-radius:10px}
.composer .send{box-shadow:var(--shadow)}
.toast{box-shadow:0 10px 34px rgba(0,0,0,.28);font-size:13px;font-weight:550;border-radius:9px}
.stattip{box-shadow:0 10px 30px rgba(0,0,0,.22)}
.modal.xl{max-width:1140px;min-height:70vh;max-height:92vh}
.modal.xl .modal-body{flex:1 1 auto}
.modal.xl .modal-body .field{grid-template-columns:190px 1fr}
/* A full-width, fill-height field (label stacked above a textarea that consumes the rest of the modal). */
.modal-body:has(.field.full){display:flex;flex-direction:column}
.modal-body .field.full{grid-template-columns:1fr;grid-template-rows:auto 1fr;align-items:stretch;flex:1 1 auto;min-height:0;padding:8px 0}
.modal-body .field.full textarea{width:100%;height:100%;min-height:220px;resize:none}
/* topbar badges (health + version + uptime + host share one badge style) */
.topbar .right{gap:8px}
.badge{display:inline-flex;align-items:center;gap:6px;font-size:12px;font-weight:600;line-height:1;padding:5px 11px;border-radius:999px;background:var(--panel-2);border:1px solid var(--line);color:var(--muted);white-space:nowrap;font-family:inherit}
.badge:empty{display:none}
.badge.mono{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-weight:550}
.badge.status::before{content:"";width:7px;height:7px;border-radius:50%;background:var(--muted)}
.badge.status.ok{color:var(--accent)}.badge.status.ok::before{background:var(--accent)}
.badge.status.err{color:var(--danger)}.badge.status.err::before{background:var(--danger)}
/* sortable + filterable grid */
table.grid th.sortable{cursor:pointer;user-select:none;white-space:nowrap}
table.grid th.sortable:hover{color:var(--text)}
.sarrow{color:var(--accent);font-size:10px;display:inline-block;min-width:9px}
table.grid tr.frow th{padding:6px 8px;background:var(--panel-2);border-bottom:1px solid var(--line)}
.fbox{width:100%;padding:5px 8px;font-size:12px;border:1px solid var(--line);border-radius:6px;background:var(--panel);color:var(--text)}
.fbox:focus{outline:none;border-color:var(--accent);box-shadow:0 0 0 2px color-mix(in srgb,var(--accent) 20%,transparent)}
td.norows{padding:26px;text-align:center;color:var(--muted)}
/* horizontal scroll for tables on narrow screens; respect reduced motion */
@media(prefers-reduced-motion:reduce){*{animation:none!important;transition:none!important}}
/* home / overview */
.kpis{display:grid;grid-template-columns:repeat(auto-fill,minmax(158px,1fr));gap:12px;margin-bottom:20px}
.useg{display:inline-flex;border:1px solid var(--line);border-radius:7px;overflow:hidden}
.useg button{border:none;background:var(--panel);color:var(--text);padding:6px 13px;font-size:13px;cursor:pointer;font-family:inherit}
.useg button+button{border-left:1px solid var(--line)}
.useg button.active{background:var(--accent);color:var(--accent-text,#fff)}
.usebar{display:flex;flex-wrap:wrap;gap:10px 12px;align-items:center;margin:0 0 18px}
.usebar>label{font-size:11px;color:var(--muted);text-transform:uppercase;letter-spacing:.05em;margin-left:8px}
.usebar>label:first-child{margin-left:0}
.usebar select{min-width:132px}
.chartpanel{border:1px solid var(--line);border-radius:12px;background:var(--panel);overflow:hidden}
.ustabs{display:flex;gap:2px;border-bottom:1px solid var(--line);padding:8px 10px 0;flex-wrap:wrap;background:var(--panel-2)}
.ustabs button{border:none;background:none;color:var(--muted);padding:9px 16px;font-size:13.5px;cursor:pointer;font-family:inherit;border-radius:7px 7px 0 0;border-bottom:2px solid transparent;margin-bottom:-1px}
.ustabs button:hover{color:var(--text)}
.ustabs button.active{color:var(--text);border-bottom-color:var(--accent);font-weight:600}
.chartbody{padding:16px 18px 12px}
.uframe{display:grid;grid-template-columns:54px 1fr;grid-template-rows:382px auto;column-gap:8px}
.uy{grid-column:1;grid-row:1;display:flex;flex-direction:column;justify-content:space-between;align-items:flex-end;font-size:10.5px;color:var(--muted);font-family:monospace;line-height:1;padding:1px 0}
.uplot{grid-column:2;grid-row:1;position:relative;border-left:1px solid var(--line);border-bottom:1px solid var(--line)}
.uplot svg{position:absolute;inset:0;width:100%;height:100%;display:block}
.uplot .ugrid{stroke:var(--line);stroke-width:1;opacity:.45;vector-effect:non-scaling-stroke}
.uplot .ubar{opacity:.9}
.uplot .ubar:hover{opacity:1}
.uplot .utip{position:absolute;z-index:6;pointer-events:none;left:0;top:0;background:var(--panel-2);border:1px solid var(--line);border-radius:8px;padding:7px 9px;font-size:11.5px;line-height:1.5;color:var(--text);box-shadow:0 6px 22px rgba(0,0,0,.38);white-space:nowrap;opacity:0;transition:opacity .08s;max-width:75%}
.uplot .utip.on{opacity:1}
.uplot .utip .tt{color:var(--muted);font-weight:600;margin-bottom:4px}
.uplot .utip .tr{display:flex;align-items:center;justify-content:space-between;gap:14px}
.uplot .utip .tk{display:inline-flex;align-items:center;gap:6px}
.uplot .utip i{width:9px;height:9px;border-radius:2px;display:inline-block;flex:none}
.uplot .utip b{font-variant-numeric:tabular-nums;font-weight:700}
.uplot .utip .tr.tot{margin-top:3px;padding-top:3px;border-top:1px solid var(--line)}
.uplot .ucwick,.uplot .uccap{stroke-width:1.3;vector-effect:non-scaling-stroke;opacity:.55}
.uplot .ucbox{opacity:.55}
.uplot .ucbox:hover{opacity:.8}
.uplot .ucavg{stroke:var(--text);stroke-width:1.6;vector-effect:non-scaling-stroke;opacity:.85}
.uplot .ucp99{stroke:#dc2626;stroke-width:1.3;vector-effect:non-scaling-stroke;opacity:.9}
.chartlegend i.line{width:14px;height:3px;border-radius:2px}
.chartlegend i.avgl{background:var(--text);opacity:.85}
.ux{grid-column:2;grid-row:2;position:relative;height:15px;margin-top:6px}
.ux span{position:absolute;transform:translateX(-50%);font-size:10.5px;color:var(--muted);white-space:nowrap}
.chartempty{height:415px;display:flex;align-items:center;justify-content:center}
.chartlegend{display:flex;gap:16px;flex-wrap:wrap;font-size:11.5px;margin:13px 2px 0;color:var(--muted)}
.chartlegend span{display:inline-flex;align-items:center;gap:6px}
.chartlegend i{width:10px;height:10px;border-radius:2px;display:inline-block}
.chartnote{font-size:11px;color:var(--muted);margin:9px 2px 0}
.uplot{outline:none;cursor:pointer}
.uplot:focus-visible{box-shadow:0 0 0 2px var(--accent)}
.uplot .ucur,.uplot .usel{position:absolute;top:0;bottom:0;pointer-events:none;display:none}
.uplot .ucur{background:color-mix(in srgb,var(--text) 9%,transparent)}
.uplot .usel{background:color-mix(in srgb,var(--accent) 16%,transparent);border-left:1px solid var(--accent);border-right:1px solid var(--accent)}
.uplot .ucur.on,.uplot .usel.on{display:block}
.usr{position:absolute;width:1px;height:1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap}
.usdim{margin-left:auto;display:inline-flex;align-items:center;gap:8px;padding:0 4px 6px}
.usdim label{font-size:11px;color:var(--muted);text-transform:uppercase;letter-spacing:.05em}
.usdim select{padding:4px 8px;font-size:13px}
.ufail{margin:16px 2px 2px;border-top:1px solid var(--line);padding-top:12px}
/* chart toolbar: lines/bars toggle and the export buttons; lines mode draws 2px unstacked lines with dot markers */
.ustool{display:flex;flex-wrap:wrap;gap:8px;align-items:center;justify-content:flex-end;padding:10px 18px 0}
.ustool .useg button{padding:4px 11px;font-size:12.5px}
.ustool .btn{padding:4px 11px;font-size:12.5px}
.ustool .btn:disabled{opacity:.45;cursor:default;pointer-events:none}
.uplot .uline{fill:none;stroke-width:2;vector-effect:non-scaling-stroke;stroke-linejoin:round;stroke-linecap:round}
.uplot .udot{fill:none;stroke-width:7;stroke-linecap:round;vector-effect:non-scaling-stroke}
.ufail h4{margin:0 0 8px;font-size:12px;color:var(--muted);text-transform:uppercase;letter-spacing:.05em;font-weight:600}
.ufail ol{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:6px}
.ufail li{display:grid;grid-template-columns:minmax(120px,220px) 1fr auto;gap:10px;align-items:center;font-size:12.5px}
.ufail li .code{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.ufail li .bar{height:8px;border-radius:4px;background:color-mix(in srgb,var(--danger) 70%,transparent)}
.ufail li b{font-variant-numeric:tabular-nums}
.ufail .none{color:var(--muted);font-size:12.5px}
.ubd{display:flex;flex-direction:column;gap:12px;padding:4px 0}
.ubd .row1{display:flex;justify-content:space-between;gap:12px;font-size:12.5px;margin-bottom:4px}
.ubd .row1 .name{font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.ubd .row1 .meta{color:var(--muted);font-variant-numeric:tabular-nums;white-space:nowrap}
.ubd .track{height:14px;border-radius:4px;background:var(--panel-2);overflow:hidden;display:flex}
.ubd .track i{display:block;height:100%}
.udrill{display:flex;align-items:center}
.uchip{display:inline-flex;align-items:center;gap:6px;padding:3px 4px 3px 11px;border-radius:999px;font-size:12.5px;background:color-mix(in srgb,var(--accent) 16%,transparent);color:var(--accent);font-weight:600;white-space:nowrap}
.uchip button{border:none;background:none;color:inherit;cursor:pointer;font-size:15px;line-height:1;padding:1px 6px;border-radius:999px;font-family:inherit}
.uchip button:hover,.uchip button:focus-visible{background:color-mix(in srgb,var(--accent) 24%,transparent);outline:none}
.uhm{display:grid;gap:3px;margin:12px 0 4px;align-items:center;justify-content:start;max-width:100%;overflow-x:auto;overflow-y:hidden}
.uhm-cell{cursor:pointer;outline:none;border-radius:3px;height:calc(100% - 1px)}
.uhm-cell.sel{box-shadow:0 0 0 2px var(--text)}
.uhm-y{font-size:11px;color:var(--muted);white-space:nowrap;padding-inline-end:8px;line-height:1;align-self:center;font-variant-numeric:tabular-nums}
.uhm-x{display:flex;min-width:0;font-size:11px;color:var(--muted);white-space:nowrap;overflow:visible;line-height:1;padding-bottom:3px;font-variant-numeric:tabular-nums}
.uhm-x>span{flex:none}
.uhm-cap{font-size:12px;color:var(--muted);margin-top:2px}
.uhm-cell.l0,.uhm-key.l0{background:var(--heat-0)}
.uhm-cell.l1,.uhm-key.l1{background:var(--heat-1)}.uhm-cell.l2,.uhm-key.l2{background:var(--heat-2)}
.uhm-cell.l3,.uhm-key.l3{background:var(--heat-3)}.uhm-cell.l4,.uhm-key.l4{background:var(--heat-4)}
.uhm-key{display:inline-block;width:11px;height:11px;border-radius:2px;vertical-align:-1px;margin:0 1px}
.uhm-cell:focus-visible{box-shadow:0 0 0 2px var(--accent)}
.ubadge{display:inline-block;padding:1px 8px;border-radius:10px;font-size:11px;font-weight:600}
.ubadge.ok{background:color-mix(in srgb,var(--accent) 18%,transparent);color:var(--accent)}
.ubadge.err{background:color-mix(in srgb,var(--danger) 18%,transparent);color:var(--danger)}
.udetail{display:flex;flex-direction:column;gap:15px}
.udetail-hd{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap;margin-top:-2px}
.udetail-hd .mdl{font-family:monospace;font-size:15px;font-weight:600;color:var(--text)}
.udetail-hd .when{font-size:12px;color:var(--muted)}
.udetail-sec{border:1px solid var(--line);border-radius:9px;overflow:hidden}
.udetail-sec h5{margin:0;padding:8px 12px;font-size:11px;text-transform:uppercase;letter-spacing:.05em;color:var(--muted);background:var(--panel-2);border-bottom:1px solid var(--line);font-weight:600}
.udetail-kv{display:grid;grid-template-columns:repeat(auto-fill,minmax(210px,1fr));gap:1px;background:var(--line)}
.udetail-kv>div{background:var(--panel);padding:8px 12px}
.udetail-kv .k{font-size:11px;color:var(--muted);margin-bottom:3px}
.udetail-kv .v{font-family:monospace;font-size:13px;color:var(--text);word-break:break-word}
.kpi{background:var(--panel);border:1px solid var(--line);border-radius:10px;padding:14px 16px;cursor:pointer;text-align:left;box-shadow:var(--shadow);transition:transform .1s,border-color .12s;display:flex;flex-direction:column;gap:5px;font-family:inherit}
.kpi:hover{border-color:var(--accent);transform:translateY(-1px)}
.kpi .kv{font-size:24px;font-weight:700;font-variant-numeric:tabular-nums;line-height:1;color:var(--text)}
.kpi .kl{font-size:12px;color:var(--muted);display:flex;align-items:center;gap:6px}
.homegrid{display:grid;grid-template-columns:1fr 1fr;gap:16px;margin-bottom:16px}
@media(max-width:900px){.homegrid{grid-template-columns:1fr}}
.notice{border:1px solid var(--line);border-left-width:3px;border-radius:8px;padding:10px 14px;margin-bottom:10px;font-size:13px;display:flex;gap:9px;align-items:flex-start}
.notice .ni{font-size:14px;line-height:1.3}
.notice.info{border-left-color:var(--info)}.notice.info .ni{color:var(--info)}
.notice.warning{border-left-color:var(--warning)}.notice.warning .ni{color:var(--warning)}
.notice.success{border-left-color:var(--success)}.notice.success .ni{color:var(--success)}
.quickacts{display:flex;gap:10px;flex-wrap:wrap}
.recent-item{display:flex;align-items:center;gap:12px;padding:9px 2px;border-bottom:1px solid var(--line)}
.recent-item:last-child{border-bottom:none}
.recent-item .rt{flex:1;min-width:0}
.recent-item .rtitle{font-weight:550;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.recent-item .rmeta{font-size:12px;color:var(--muted)}
.dep .depname{font-size:16px;font-weight:600}
.dep .depmeta{color:var(--muted);font-size:13px;margin-top:2px}
/* semantic status tokens */
:root{--warning:#b5820a;--info:#2f6fb0;--success:var(--accent)}
:root[data-theme="dark"]{--warning:#e0a83a;--info:#5aa0e0}
/* loading spinner + error */
.spinner{width:22px;height:22px;border:2.5px solid var(--line);border-top-color:var(--accent);border-radius:50%;animation:spin .7s linear infinite}
@keyframes spin{to{transform:rotate(360deg)}}
.tablewrap{overflow-x:auto;border-radius:10px}
/* table toolbar + pagination + column picker */
.gridbar{display:flex;align-items:center;gap:12px;flex-wrap:wrap;margin-bottom:10px;font-size:12.5px;color:var(--muted)}
.gridbar .count{font-variant-numeric:tabular-nums}
.gridbar .spacer{flex:1}
.gridbar select{padding:4px 6px;font-size:12px}
.pager{display:inline-flex;align-items:center;gap:3px}
.pgbtn{background:var(--panel);border:1px solid var(--line);border-radius:6px;min-width:28px;height:28px;cursor:pointer;color:var(--text);font-size:13px;display:inline-flex;align-items:center;justify-content:center}
.pgbtn:hover:not(:disabled){border-color:var(--accent);color:var(--accent)}
.pgbtn:disabled{opacity:.4;cursor:default}
.colbtn{background:var(--panel);border:1px solid var(--line);border-radius:6px;padding:5px 10px;font-size:12px;cursor:pointer;color:var(--muted)}
.colbtn:hover{border-color:var(--accent);color:var(--accent)}
.ctxitem.chk::before{content:"✓";display:inline-block;width:14px;margin-right:7px;color:transparent}
.ctxitem.chk.on::before{color:var(--accent)}
/* copy control */
.copybtn{background:none;border:1px solid var(--line);border-radius:6px;padding:3px 8px;font-size:11px;font-weight:600;cursor:pointer;color:var(--muted);display:inline-flex;align-items:center;gap:5px;line-height:1}
.copybtn:hover{border-color:var(--accent);color:var(--accent)}
.copybtn.ok{color:var(--accent);border-color:var(--accent)}
.copybtn.icon{padding:3px 8px;font-size:13px;line-height:1}
.copywrap{position:relative}.copywrap textarea{width:100%;box-sizing:border-box;padding-right:44px}
.copywrap .fieldcopy{position:absolute;top:6px;right:8px;background:var(--panel,var(--bg));z-index:1}
/* password and key fields: an eye button inside the field's end edge toggles the value visible */
.pwwrap{position:relative;display:flex;min-width:0}
.pwwrap input{flex:1;min-width:0;padding-inline-end:40px}
.pwwrap input::-ms-reveal{display:none}
.pwreveal{position:absolute;inset-inline-end:5px;top:50%;transform:translateY(-50%);width:30px;height:28px;padding:0;display:inline-flex;align-items:center;justify-content:center;background:none;border:0;border-radius:5px;color:var(--muted);cursor:pointer}
.pwreveal:hover{color:var(--accent);background:var(--panel-2)}
.pwreveal:focus-visible{outline:2px solid var(--accent);outline-offset:0}
.pwreveal svg{width:17px;height:17px;display:block}
.langsel{background:var(--panel-2);border:1px solid var(--line);border-radius:6px;padding:4px 8px;font-size:12px;font-weight:600;color:var(--muted);cursor:pointer;font-family:inherit;line-height:1;max-width:150px}
.langsel:hover{border-color:var(--accent);color:var(--text)}
.langsel:focus{outline:2px solid var(--accent);outline-offset:1px}
/* RTL (Arabic): mirror the accent bar, tip callouts, and menu anchoring */
[dir="rtl"] .nav-item.active::before{left:auto;right:-10px;border-radius:3px 0 0 3px}
[dir="rtl"] .stattip,[dir="rtl"] .tooltip{direction:rtl}
[dir="rtl"] .disclaimer,[dir="rtl"] .hint,[dir="rtl"] .desc{text-align:right}
/* mobile drawer navigation */
.hamburger{display:inline-flex;align-items:center;justify-content:center;flex:none;background:none;border:1px solid var(--line);border-radius:7px;width:34px;height:34px;cursor:pointer;color:var(--text);font-size:17px;align-items:center;justify-content:center}
.navscrim{display:none}
@media(min-width:821px){.app.navcollapsed{grid-template-columns:0 minmax(0,1fr)}.app.navcollapsed .sidebar{visibility:hidden}}
@media(max-width:820px){
  .hamburger{display:inline-flex;align-items:center;justify-content:center}
  .sidebar{display:flex;position:fixed;left:0;top:0;bottom:0;width:252px;z-index:120;transform:translateX(-100%);transition:transform .2s,box-shadow .2s;box-shadow:none}
  .app.navopen .sidebar{transform:none;box-shadow:0 0 40px rgba(0,0,0,.45)}
  .navscrim{display:block;position:fixed;inset:0;background:rgba(0,0,0,.45);z-index:110;opacity:0;pointer-events:none;transition:opacity .2s}
  .app.navopen .navscrim{opacity:1;pointer-events:auto}
  .padw{padding:16px 14px 40px}.pad{padding:16px 14px}
  .topbar{padding:0 14px;gap:10px}
  .topbar h1{flex:1 1 auto;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
  .topbar .right{flex:none;gap:6px}
}
/* The header keeps health, language, and palette at every width; the server facts drop out first on narrow screens
   (they stay on Home), so the page title keeps its room. */
@media(max-width:1180px){
  #badgeUptime,#serverUrl,#copyUrlBtn{display:none!important}
  .topbar .langsel{max-width:112px}
}
@media(max-width:480px){
  #badgeVersion,.topbar a.iconbtn{display:none!important}
  .topbar{padding:0 10px}
  .topbar .langsel{max-width:96px}
}
</style>
</head>
<body>
<div class="app" id="app">
  <div class="navscrim" id="navscrim"></div>
  <aside class="sidebar">
    <div class="brand"><img id="brandLogo" src="__LOGO_LIGHT__" alt="mux"><span>mux</span></div>
    <nav class="nav-group" aria-label="Home">
      <button class="nav-item active" data-view="home" title="Overview: a summary of your configuration, server health, and recent sessions">🏠 <span data-i18n="nav.home">Home</span></button>
      <button class="nav-item" data-view="chat" title="Chat with any configured model (a plain, tool-free conversation)">💬 <span data-i18n="nav.chat">Chat</span></button>
    </nav>
    <nav class="nav-group" aria-label="Configuration">
      <div class="nav-label" data-i18n="grp.config">Configuration</div>
      <button class="nav-item" data-view="endpoints" title="Manage model endpoints: the local and cloud LLMs mux can talk to">🔌 <span data-i18n="nav.endpoints">Endpoints</span></button>
      <button class="nav-item" data-view="mcp" title="Manage MCP tool servers that expose extra tools to the agent">🧩 <span data-i18n="nav.mcp">MCP Servers</span></button>
      <button class="nav-item" data-view="prompts" title="Manage system-prompt profiles that shape the agent's behavior">📝 <span data-i18n="nav.prompts">Prompts</span></button>
      <button class="nav-item" data-view="subagents" title="Manage named subagents the model can delegate scoped tasks to">🤖 <span data-i18n="nav.subagents">Subagents</span></button>
      <button class="nav-item" data-view="hooks" title="Manage event hooks that run out-of-process on session events">🪝 <span data-i18n="nav.hooks">Hooks</span></button>
      <button class="nav-item" data-view="commands" title="Manage custom /slash commands backed by external programs">⚡ <span data-i18n="nav.commands">Commands</span></button>
      <button class="nav-item" data-view="keybindings" title="Override the keyboard shortcuts for mux commands">⌨️ <span data-i18n="nav.keybindings">Keybindings</span></button>
      <button class="nav-item" data-view="skills" title="Manage skills: reusable Markdown-plus-code capabilities">🛠️ <span data-i18n="nav.skills">Skills</span></button>
    </nav>
    <nav class="nav-group" aria-label="Observability">
      <div class="nav-label" data-i18n="grp.observability">Observability</div>
      <button class="nav-item" data-view="usage" title="Usage analytics: token spend, cost, latency, and time-to-first-token over time">📊 <span data-i18n="nav.usage">Usage</span></button>
      <button class="nav-item" data-view="pricing" title="Edit per-model pricing used to derive usage cost">💲 <span data-i18n="nav.pricing">Pricing</span></button>
    </nav>
    <nav class="nav-group" aria-label="System">
      <div class="nav-label" data-i18n="grp.system">System</div>
      <button class="nav-item" data-view="sessions" title="Browse, preview, export, and delete saved chat sessions">🗂️ <span data-i18n="nav.sessions">Sessions</span></button>
      <button class="nav-item" data-view="settings" title="Edit global mux settings and the REST server configuration">⚙️ <span data-i18n="nav.settings">Settings</span></button>
    </nav>
    <div class="sidebar-foot">mux v__MUX_VERSION__</div>
  </aside>
  <main class="main">
    <header class="topbar">
      <button class="hamburger" id="hamburger" title="Hide navigation" aria-label="Hide navigation" aria-expanded="true">☰</button>
      <h1 id="viewTitle">Home</h1>
      <div class="right">
        <span class="badge status" id="statusPill" title="Live health of the mux REST server, polled every few seconds">…</span>
        <span class="badge" id="badgeVersion" title="The version of mux running this server"></span>
        <span class="badge" id="badgeUptime" title="How long this server process has been running"></span>
        <span class="badge mono" id="serverUrl" title="The host and port this dashboard is served from"></span>
        <button class="copybtn icon" id="copyUrlBtn" title="Copy the server URL to the clipboard">⧉</button>
        <select class="langsel" id="langSel" aria-label="Language" title="Choose the dashboard display language">
          <option value="en">English</option>
          <option value="es">Español</option>
          <option value="pt">Português</option>
          <option value="fr">Français</option>
          <option value="it">Italiano</option>
          <option value="de">Deutsch</option>
          <option value="zh">中文</option>
          <option value="ar">العربية</option>
          <option value="ru">Русский</option>
          <option value="ms">Bahasa Melayu</option>
          <option value="hi">हिन्दी</option>
        </select>
        <a class="iconbtn icononly" href="https://github.com/jchristn/Mux" target="_blank" rel="noopener" title="GitHub" aria-label="GitHub">
          <svg viewBox="0 0 16 16" width="16" height="16" fill="currentColor" aria-hidden="true"><path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.01 8.01 0 0016 8c0-4.42-3.58-8-8-8z"/></svg>
        </a>
        <a class="iconbtn icononly" href="https://discord.gg/tRAN8HgvK5" target="_blank" rel="noopener" title="Join the mux Discord" aria-label="Join the mux Discord">
          <svg viewBox="0 0 16 16" width="16" height="16" fill="currentColor" aria-hidden="true"><path d="M13.545 2.907a13.23 13.23 0 0 0-3.257-1.011.05.05 0 0 0-.052.025c-.141.25-.297.577-.406.833a12.19 12.19 0 0 0-3.658 0 8.26 8.26 0 0 0-.412-.833.05.05 0 0 0-.052-.025c-1.125.194-2.22.534-3.257 1.011a.04.04 0 0 0-.021.018C.356 6.024-.213 9.047.066 12.032c.001.014.01.028.021.037a13.28 13.28 0 0 0 3.995 2.02.05.05 0 0 0 .056-.019c.308-.42.582-.863.818-1.329a.05.05 0 0 0-.028-.069 8.75 8.75 0 0 1-1.248-.595.05.05 0 0 1-.005-.084c.084-.063.168-.129.248-.195a.05.05 0 0 1 .051-.007c2.619 1.196 5.454 1.196 8.041 0a.05.05 0 0 1 .053.006c.08.066.164.133.248.196a.05.05 0 0 1-.004.084c-.399.233-.813.43-1.249.594a.05.05 0 0 0-.027.07c.24.465.515.909.817 1.329a.05.05 0 0 0 .056.019 13.24 13.24 0 0 0 4.001-2.02.05.05 0 0 0 .021-.037c.334-3.451-.559-6.449-2.366-9.107a.04.04 0 0 0-.02-.018ZM5.347 10.215c-.789 0-1.438-.724-1.438-1.612 0-.889.637-1.613 1.438-1.613.807 0 1.45.73 1.438 1.613 0 .888-.637 1.612-1.438 1.612Zm5.316 0c-.788 0-1.438-.724-1.438-1.612 0-.889.637-1.613 1.438-1.613.807 0 1.451.73 1.438 1.613 0 .888-.631 1.612-1.438 1.612Z"/></svg>
        </a>
        <button class="iconbtn icononly" id="themeBtn" title="Choose a color palette (shared with the terminal, desktop app, and VS Code)" aria-label="Color palette"><span id="themeIcon">🎨</span></button>
      </div>
    </header>

    <!-- Home --><div class="view active" id="view-home"><div class="padw">
      <div id="home_notices"></div>
      <div class="kpis" id="home_kpis"></div>
      <div class="homegrid">
        <div class="card"><h2 data-i18n="home.default">Default endpoint</h2><p class="hint" data-i18n="home.defaultHint">The model used when none is specified.</p><div id="home_default" class="dep"></div></div>
        <div class="card"><h2 data-i18n="home.env">Environment</h2><p class="hint" data-i18n="home.envHint">This server and its active configuration.</p><table class="info" id="home_env"><tbody></tbody></table></div>
      </div>
      <div class="card"><div class="row" style="justify-content:space-between;align-items:center"><h2 style="margin:0" data-i18n="home.recent">Recent sessions</h2><button class="btn secondary" data-goto="sessions" title="Go to the Sessions page" data-i18n="act.allsessions">All sessions</button></div><div id="home_recent" style="margin-top:8px"></div></div>
      <div class="card"><h2 data-i18n="home.quick">Quick actions</h2><div class="quickacts" id="home_quick"></div></div>
      <div class="card" id="home_ext_card"><h2 data-i18n="ext.title">External services</h2><p class="hint" data-i18n="ext.hint">Observability tools from docker/compose.yaml. Credentials are local development defaults: change them before sharing the stack.</p><div id="home_ext"></div></div>
    </div></div>

    <!-- Chat -->
    <div class="view" id="view-chat">
      <div class="chatwrap">
        <aside class="convos">
          <div class="convos-head">
            <button class="btn" id="newChatBtn" title="Start a fresh conversation">+ New</button>
            <button class="btn secondary" id="delMultiBtn" title="Select conversations to delete several at once (or Ctrl/Cmd-click a conversation)">☐ Select</button>
            <button class="btn secondary icon" id="refreshConvosBtn" title="Refresh the conversation list">⟳</button>
          </div>
          <div class="convo-selbar" id="convoSelBar">
            <span class="cnt" id="convoSelCount">0 selected</span>
            <button class="btn secondary" id="convoSelAll" title="Select every conversation (click again to clear)">All</button>
            <button class="btn danger" id="convoSelDelete" title="Delete the selected conversations, after a confirmation" disabled>Delete</button>
            <button class="btn secondary" id="convoSelCancel" title="Leave selection mode (Esc)">Cancel</button>
          </div>
          <div class="convo-list" id="convoList"></div>
          <div class="convo-resizer" id="convoResizer" role="separator" aria-orientation="vertical" aria-label="Resize the conversation list" tabindex="0" title="Drag to resize the conversation list (double-click to reset)"></div>
        </aside>
        <div class="chat">
          <div class="chat-toolbar">
            <span><label title="The model endpoint this chat runs against" data-i18n="chat.endpoint">Endpoint</label></span>
            <select id="endpointSelect" style="min-width:260px" title="Choose which configured model endpoint answers your messages"></select>
            <span id="modelStatus" class="model-status" title="Whether the selected model is loaded and ready"></span>
            <span class="cwd-group"><label for="cwdInput" title="The folder this conversation's tools run in" data-i18n="chat.folder">Folder</label>
            <input id="cwdInput" list="cwdList" class="cwd-input" autocomplete="off" spellcheck="false" placeholder="Default folder" data-i18n-ph="chat.folder.ph" data-i18n-title="chat.folder.tip" title="Pick a recent folder or type any folder path on this machine for a new conversation. An open conversation keeps the folder it started in.">
            <datalist id="cwdList"></datalist></span>
            <label class="autoapprove" id="autoApproveWrap"><input type="checkbox" id="autoApprove"><span data-i18n="chat.autoApprove">Auto-approve tools</span></label>
            <span class="grow"></span>
            <span id="chatTitle" class="chat-title" title="The current conversation"></span>
          </div>
          <div class="messages" id="messages">
            <div class="empty" id="chatEmpty" data-i18n="chat.empty">Pick an endpoint and start chatting with your model.</div>
          </div>
          <div>
            <div class="autoapprove-note" id="autoApproveNote" hidden data-i18n="chat.autoApprove.on">Auto-approve is on: tools run without asking.</div>
            <div class="composer">
              <div id="slash-completions" class="slash-completion" hidden></div>
              <textarea id="composer" rows="1" placeholder="Message your model… (Enter to send, Shift+Enter for newline)" title="Type a message. Enter sends it; Shift+Enter inserts a newline."></textarea>
              <button class="btn send" id="sendBtn" title="Send this message to the model">➤</button>
            </div>
            <div class="disclaimer" data-i18n="chat.disclaimer">mux is using the specified model.  Verify important results.</div>
          </div>
        </div>
      </div>
    </div>

    <!-- Endpoints --><div class="view" id="view-endpoints"><div class="padw">
      <div class="pagehead"><div class="desc">Model endpoints in <code>endpoints.json</code>. Secrets are never shown; leave a secret blank to keep it.</div>
        <div class="row"><button class="btn secondary" id="endpoints_setup" title="Run the guided first-run setup wizard">🧭 Setup wizard</button><button class="btn secondary" id="endpoints_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="endpoints_add" title="Create a new endpoint">+ <span data-i18n="add.endpoint">Add endpoint</span></button></div></div>
      <div id="endpoints_list"></div></div></div>

    <!-- MCP --><div class="view" id="view-mcp"><div class="padw">
      <div class="pagehead"><div class="desc">MCP tool servers in <code>mcp-servers.json</code>. Auth secrets are never shown; leave blank to keep.</div>
        <div class="row"><button class="btn secondary" id="mcp_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="mcp_add" title="Create a new server">+ <span data-i18n="add.server">Add server</span></button></div></div>
      <div id="mcp_list"></div></div></div>

    <!-- Prompts --><div class="view" id="view-prompts"><div class="padw">
      <div class="pagehead"><div class="desc">Prompt profiles in <code>prompts.json</code>. A blank system prompt inherits the built-in default.</div>
        <div class="row"><button class="btn secondary" id="prompts_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="prompts_add" title="Create a new profile">+ <span data-i18n="add.profile">Add profile</span></button></div></div>
      <div id="prompts_list"></div>
      <div class="pagehead" style="margin-top:24px"><div class="desc"><span data-i18n="prompts.catalogHead">Operational prompts</span> — every other prompt the model reads, grouped by kind. Edit or reset any; a blank override restores the built-in default. Persona rows (system, tools-disabled) are edited in the active profile above.</div>
        <div class="row"><button class="btn secondary" id="catalog_reload" title="Reload the catalog from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button></div></div>
      <div id="catalog_list"></div>
      <p class="hint" style="margin-top:12px">Subagent personas are prompts too, but they live with their subagents — edit them in the <button class="btn secondary" data-goto="subagents" style="padding:2px 8px" data-i18n="nav.subagents">Subagents</button> view.</p></div></div>

    <!-- Subagents --><div class="view" id="view-subagents"><div class="padw">
      <div class="pagehead"><div class="desc">Subagents in <code>subagents.json</code> the model can delegate to via <code>spawn_subagent</code>.</div>
        <div class="row"><button class="btn secondary" id="subagents_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="subagents_add" title="Create a new subagent">+ <span data-i18n="add.subagent">Add subagent</span></button></div></div>
      <div id="subagents_list"></div></div></div>

    <!-- Hooks --><div class="view" id="view-hooks"><div class="padw">
      <div class="pagehead"><div class="desc">Event hooks in <code>hooks.json</code>, run out-of-process on lifecycle events (session start, prompt submit, session end).</div>
        <div class="row"><button class="btn secondary" id="hooks_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="hooks_add" title="Create a new hook">+ <span data-i18n="add.hook">Add hook</span></button></div></div>
      <div id="hooks_list"></div></div></div>

    <!-- Commands --><div class="view" id="view-commands"><div class="padw">
      <div class="pagehead"><div class="desc">Custom slash commands in <code>hooks.json</code>, surfaced as <code>/name</code> in the interactive shell and run out-of-process.</div>
        <div class="row"><button class="btn secondary" id="commands_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="cmds_add" title="Create a new command">+ <span data-i18n="add.command">Add command</span></button></div></div>
      <div id="cmds_list"></div></div></div>

    <!-- Keybindings --><div class="view" id="view-keybindings"><div class="padw">
      <div class="pagehead"><div class="desc">Command key-chord overrides in <code>keybindings.json</code>. Blank chord unbinds the command.</div>
        <div class="row"><button class="btn secondary" id="keybindings_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn" id="keybindings_add" title="Create a new binding">+ <span data-i18n="add.binding">Add binding</span></button></div></div>
      <div id="keybindings_list"></div></div></div>

    <!-- Skills --><div class="view" id="view-skills"><div class="padw">
      <div class="pagehead"><div class="desc">Skills under the skills directory — versioned Markdown-plus-code capabilities. Create, edit, enable/disable, view, or delete them.</div>
        <div class="row"><select id="sk_cat" title="Show only skills in one category"><option value="">All categories</option></select><button class="btn secondary" id="skills_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button><button class="btn secondary" id="skills_packs" title="Browse, install, and remove the opt-in skill packs shipped with mux">&#9635; <span data-i18n="act.packs">Skill packs</span></button><button class="btn" id="skills_add" title="Create a new skill">+ <span data-i18n="add.skill">Add skill</span></button></div></div>
      <div id="skills_list"></div></div></div>

    <!-- Sessions --><div class="view" id="view-sessions"><div class="padw">
      <div class="pagehead"><div class="desc">Saved sessions under <code>~/.mux/sessions</code>. Export to HTML/Markdown or delete.</div>
        <div class="row"><button class="btn secondary" id="sessions_delmulti" title="Pick several sessions and delete them at once">Delete multiple…</button><button class="btn secondary" id="sessions_reload" title="Reload this list from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button></div></div>
      <div id="sessions_list"></div></div></div>

    <!-- Settings -->
    <!-- Usage --><div class="view" id="view-usage"><div class="padw">
      <div class="pagehead"><div class="desc">Token usage, cost, latency, and time-to-first-token across your model calls. Reads the shared usage database (<code>~/.mux/usage.db</code>) written by every mux instance.</div>
        <div class="row"><button class="btn secondary" id="usage_refresh" title="Reload usage data for the current window">Refresh</button></div></div>
      <div class="usebar">
        <label data-i18n="us.range">Range</label>
        <div class="useg" id="us_range" role="group">
          <button data-range="hour" data-i18n="us.r.hour" data-i18n-title="us.r.hour.tip" title="Last hour">Hour</button>
          <button data-range="day" class="active" data-i18n="us.r.day" data-i18n-title="us.r.day.tip" title="Last 24 hours">Day</button>
          <button data-range="week" data-i18n="us.r.week" data-i18n-title="us.r.week.tip" title="Last 7 days">Week</button>
          <button data-range="month" data-i18n="us.r.month" data-i18n-title="us.r.month.tip" title="Last 30 days">Month</button>
          <button data-range="quarter" data-i18n="us.r.quarter" data-i18n-title="us.r.quarter.tip" title="Last 13 weeks">Quarter</button>
          <button data-range="year" data-i18n="us.r.year" data-i18n-title="us.r.year.tip" title="Last 52 weeks">Year</button>
          <button data-range="all" data-i18n="us.r.all" data-i18n-title="us.r.all.tip" title="Everything recorded">All</button>
        </div>
        <label data-i18n="us.endpoint">Endpoint</label><select id="us_endpoint" data-i18n-title="us.endpoint.tip" title="Filter to one endpoint"><option value="">All endpoints</option></select>
        <label data-i18n="us.model">Model</label><select id="us_model" data-i18n-title="us.model.tip" title="Filter to one model"><option value="">All models</option></select>
        <label data-i18n="us.label">Label</label><select id="us_label" data-i18n-title="us.label.tip" title="Filter to one label"><option value="">All labels</option></select>
        <label data-i18n="us.tag">Tag</label><select id="us_tag" data-i18n-title="us.tag.tip" title="Filter to one tag"><option value="">All tags</option></select>
      </div>
      <div id="us_disabled" style="display:none" class="empty"><div class="eicon">📊</div><div>Usage telemetry is disabled or empty. Run a turn in the CLI, or enable telemetry in settings.</div></div>
      <div class="kpis" id="us_kpis"></div>
      <div class="chartpanel">
        <div class="ustabs" id="us_tabs">
          <button data-tab="calls" data-i18n="us.t.calls">Calls</button>
          <button data-tab="tokens" class="active" data-i18n="us.t.tokens">Tokens</button>
          <button data-tab="split" id="us_tab_split">Tokens by Model</button>
          <button data-tab="cost" data-i18n="us.t.cost">Cost</button>
          <button data-tab="latency" data-i18n="us.t.latency">Latency</button>
          <button data-tab="ttft" data-i18n="us.t.ttft">TTFT</button>
          <button data-tab="stream" data-i18n="us.t.stream">Streaming</button>
          <button data-tab="throughput" data-i18n="us.t.throughput">Throughput</button>
          <button data-tab="breakdown" id="us_tab_breakdown">Usage by Model</button>
          <button data-tab="heatmap" data-i18n="us.t.heatmap">Heatmap</button>
          <span class="usdim" id="us_dimbar" style="display:none"><label for="us_metric" data-i18n="us.metric">Metric</label><select id="us_metric" data-i18n-title="us.metric.tip" title="What the by-dimension charts measure: tokens, calls, or cost">
            <option value="tokens" data-i18n="us.m.tokens">Tokens</option><option value="calls" data-i18n="us.m.calls">Calls</option><option value="cost" data-i18n="us.m.cost">Cost</option></select><label for="us_dim" data-i18n="us.dim">Group by</label><select id="us_dim" data-i18n-title="us.dim.tip" title="Dimension for the Tokens by and Usage by charts">
            <option value="model" data-i18n="us.dim.model">Model</option><option value="endpoint" data-i18n="us.dim.endpoint">Endpoint</option><option value="provider" data-i18n="us.dim.provider">Provider</option><option value="callkind" data-i18n="us.dim.callkind">Call kind</option></select></span>
        </div>
        <div class="ustool" id="us_tool"><span class="useg" id="us_mode" role="group" data-i18n-title="us.mode.tip" title="Draw stacked bars or one line per series"><button type="button" data-mode="bars" class="active" aria-pressed="true" data-i18n="us.mode.bars">Bars</button><button type="button" data-mode="lines" aria-pressed="false" data-i18n="us.mode.lines">Lines</button></span>
          <button type="button" class="btn secondary" id="us_csv" data-i18n="us.exp.csv" data-i18n-title="us.exp.csv.tip" title="Download this chart's data as a CSV file">Export CSV</button><button type="button" class="btn secondary" id="us_png" data-i18n="us.exp.png" data-i18n-title="us.exp.png.tip" title="Download this chart as a PNG image">Save PNG</button></div>
        <div class="chartbody" id="us_chart"></div>
      </div>
      <div class="pagehead" id="us_histhead" style="margin-top:28px"><div class="desc">Per-call history for the selected window. Click a row to inspect it; sort, filter, and choose columns from the table controls.</div><div class="udrill" id="us_drill"></div></div>
      <div id="usage_history_list"></div>
    </div></div>

    <!-- Pricing --><div class="view" id="view-pricing"><div class="padw">
      <div class="pagehead"><div class="desc">Per-model rates in <code>pricing.json</code>, in US dollars per million tokens. Cost is derived from these at read time, so correcting a rate re-values history. Unknown models cost nothing until you add a rate.</div>
        <div class="row"><button class="btn secondary" id="pricing_reload" title="Reload pricing from disk, discarding unsaved changes">Reload</button><button class="btn" id="pricing_add" title="Add a model rate">+ <span>Add model</span></button></div></div>
      <div id="pricing_list"></div>
    </div></div>

    <div class="view" id="view-settings">
      <div class="pad">
        <div class="card">
          <h2 data-i18n="set.agent">Agent</h2>
          <p class="hint">Run limits and approval behavior for the agent loop.</p>
          <div class="field"><label>Tool auto-approve seconds (0 = off)</label><input id="s_toolAutoApproveSeconds" type="number" min="0" step="1"></div>
          <div class="field"><label>Default approval policy</label>
            <select id="s_defaultApprovalPolicy" title="How tool calls are approved by default: ask (prompt for mutating tools), auto (approve all), or deny (block all)."><option>ask</option><option>auto</option><option>deny</option></select></div>
          <div class="field"><label>Max agent iterations <span class="sub">(1–1024)</span></label><input type="number" id="s_maxAgentIterations" title="Maximum number of model turns in a single run before mux stops (1-1024)." min="1" max="1024"></div>
          <div class="field"><label>Max concurrency <span class="sub">(1–32)</span></label><input type="number" id="s_maxConcurrency" title="Maximum number of jobs that may run at the same time (1-32)." min="1" max="32"></div>
          <div class="field"><label>Default enqueue behavior</label>
            <select id="s_defaultEnqueueBehavior" title="What happens when you submit a prompt while another turn is already running."><option>ask</option><option>run_now</option><option>queue_after</option><option>add_to_focused</option></select></div>
          <div class="field"><label>Tool timeout (ms)</label><input type="number" id="s_toolTimeoutMs" title="How long a built-in tool may run before timing out, in milliseconds."></div>
          <div class="field"><label>Process timeout (ms)</label><input type="number" id="s_processTimeoutMs" title="How long a spawned process (run_process) may run before timing out, in milliseconds."></div>
        </div>
        <div class="card">
          <h2 data-i18n="set.context">Context</h2>
          <p class="hint">Automatic compaction and context-pressure handling.</p>
          <div class="field"><label>Auto-compact</label><input type="checkbox" id="s_autoCompactEnabled" title="Automatically summarize old conversation history when the context window fills up."></div>
          <div class="field"><label>Compaction strategy</label>
            <select id="s_compactionStrategy" title="How history is compacted: 'summary' condenses it; 'trim' drops the oldest turns."><option>summary</option><option>trim</option></select></div>
          <div class="field"><label>Preserve turns <span class="sub">(1–10)</span></label><input type="number" id="s_compactionPreserveTurns" title="How many recent user turns to always keep uncompacted (1-10)." min="1" max="10"></div>
          <div class="field"><label>Warning threshold % <span class="sub">(50–95)</span></label><input type="number" id="s_contextWarningThresholdPercent" title="Warn about context pressure once usage passes this percent of the budget (50-95)." min="50" max="95"></div>
          <div class="field"><label>Large-file mode</label>
            <select id="s_largeFileMode" title="How a file over the inline threshold becomes context: map (structural outline with line ranges), summarize (map-reduce summary with pointers), or truncate (head slice / strict cap)."><option>map</option><option>summarize</option><option>truncate</option></select></div>
          <div class="field"><label>Inline context-window fraction <span class="sub">(0.05–0.9)</span></label><input type="number" id="s_inlineContextWindowFraction" title="Fraction of the selected endpoint's context window a file may occupy before it is mapped or summarized. When the endpoint reports a context window this scales the inline threshold to the model; otherwise the byte threshold below applies." step="0.05" min="0.05" max="0.9"></div>
          <div class="field"><label>Inline threshold <span class="sub">(bytes, fallback)</span></label><input type="number" id="s_inlineThresholdBytes" title="Inline size gate used when the endpoint reports no context window; files at or below it are inlined whole, larger files follow the large-file mode." min="1024"></div>
          <div class="field"><label>Summary chunk lines</label><input type="number" id="s_summaryChunkLines" title="Lines per chunk when summarizing a large file." min="50"></div>
          <div class="field"><label>Summary cache</label><input type="checkbox" id="s_summaryCacheEnabled" title="Cache large-file summaries by content hash so an unchanged file is not re-summarized every turn."></div>
          <div class="field"><label>Summary cache retention <span class="sub">(days)</span></label><input type="number" id="s_summaryCacheRetentionDays" title="How long summary-cache entries are kept before a periodic cleanup deletes them." min="1" max="365"></div>
        </div>
        <div class="card">
          <h2 data-i18n="set.features">Features</h2>
          <div class="field"><label>Skills enabled</label><input type="checkbox" id="s_skillsEnabled" title="Whether user-authored skills are loaded and offered to the model."></div>
          <div class="field"><label>Task planning</label><input type="checkbox" id="s_taskPlanningEnabled" title="Whether the model may break work into a tracked task plan."></div>
          <div class="field"><label>Task parallelism</label><input type="checkbox" id="s_taskParallelismEnabled" title="Whether independent tasks may run as parallel jobs (advanced; off by default)."></div>
          <div class="field"><label>Ignore cert errors</label><input type="checkbox" id="s_ignoreCertErrors" title="Disable TLS certificate validation for mux network requests (for intercepting proxies)."></div>
          <div class="field"><label>Show boundary lines</label><input type="checkbox" id="s_showBoundaryLines" title="Draw thin boundary rules between regions in the interactive shell."></div>
        </div>
        <div class="card">
          <h2><span data-i18n="set.rest">REST server</span> <span class="pill" data-i18n="set.restReq">restart required</span></h2>
          <p class="hint">Host/port/SSL changes take effect on the next <code>mux serve</code>. The API key is masked; leave blank to keep the current key.</p>
          <div class="field"><label>Hostname</label><input type="text" id="s_rest_hostname" title="The address the REST server binds to. 127.0.0.1 keeps it local-only. Restart required."></div>
          <div class="field"><label>Port</label><input type="number" id="s_rest_port" title="The TCP port the REST server listens on (1-65535). Restart required." min="1" max="65535"></div>
          <div class="field"><label>SSL</label><input type="checkbox" id="s_rest_ssl" title="Serve over HTTPS instead of HTTP. Restart required."></div>
          <div class="field"><label>CORS allow-origin</label><input type="text" id="s_rest_corsAllowOrigin" title="One more browser origin allowed to call the API cross-origin (CORS is closed by default; '*' is ignored). Prefer rest.allowedOrigins in settings.json."></div>
          <div class="field"><label>API key <span class="sub" id="apiKeyState"></span></label><div class="pwwrap"><input type="password" id="s_rest_apiKey" title="The bearer token required by the API. Never shown; leave blank to keep the current key." placeholder="(unchanged)" autocomplete="off" spellcheck="false"><button type="button" class="pwreveal" data-pw-kind="key"></button></div></div>
        </div>
        <div class="card" id="cloudCard">
          <h2 data-i18n="cloud.title">Mux Cloud</h2>
          <p class="hint" data-i18n="cloud.desc">Use this machine from a browser on another computer or from your phone. Conversations stay on this machine; Mux Cloud passes them through.</p>
          <p class="hint cloud-notice" data-i18n="cloud.notice">Anyone signed in to this Mux Cloud account can use this machine remotely, as if they were at it, including approving tools that edit files and run commands. To keep remote use read-only for those tools, turn off remote tool approval after signing in.</p>
          <div class="field"><label data-i18n="cloud.statusLbl">Status</label><div class="cloud-status"><span id="cloud_status" class="badge status"></span><span id="cloud_reason" class="cloud-reason"></span></div></div>
          <div id="cloud_signedOut" hidden>
            <div class="field"><label data-i18n="cloud.email">Email</label><input type="email" id="cloud_email" autocomplete="username"></div>
            <div class="field"><label data-i18n="cloud.password">Password</label><div class="pwwrap"><input type="password" id="cloud_password" autocomplete="current-password"><button type="button" class="pwreveal" data-pw-kind="password"></button></div></div>
            <div class="field"><label data-i18n="cloud.server">Server</label><input type="text" id="cloud_server" title="The Mux Cloud server, https://app.usemux.ai unless you run your own."></div>
            <div class="field"><label data-i18n="cloud.machineName">Machine name</label><input type="text" id="cloud_machineName" title="How this machine is listed in Mux Cloud."></div>
            <div class="row"><button class="btn" id="cloudSignInBtn" data-i18n="cloud.signIn">Sign in</button></div>
            <p class="hint cloud-signup"><span data-i18n="cloud.noAccount">No account yet?</span> <a id="cloud_signup" href="https://app.usemux.ai/signup" target="_blank" rel="noopener">app.usemux.ai/signup</a></p>
          </div>
          <div id="cloud_signedIn" hidden>
            <div class="field"><label data-i18n="cloud.account">Account</label><span id="cloud_account"></span></div>
            <div class="field"><label data-i18n="cloud.machine">Machine</label><span id="cloud_machine"></span></div>
            <div class="field"><label for="cloud_remoteApproval" data-i18n="cloud.remoteApprovalShort">Remote tool approval</label><input type="checkbox" id="cloud_remoteApproval" data-i18n-title="cloud.remoteApproval" title="Allow remote users to approve tools on this machine"></div>
            <p class="hint" data-i18n="cloud.remoteApprovalHint">When off, runs started through Mux Cloud deny tools that edit files or run commands.</p>
            <div class="row"><a class="btn secondary cloud-link" id="cloud_open" target="_blank" rel="noopener" data-i18n="cloud.open">Open Mux Cloud</a><button class="btn danger" id="cloudSignOutBtn" data-i18n="cloud.signOut">Sign out</button></div>
          </div>
        </div>
        <div class="row"><button class="btn" id="saveSettingsBtn" title="Save these settings to settings.json. Run-affecting values apply next turn; REST changes need a restart." data-i18n="act.savesettings">Save settings</button><button class="btn secondary" id="reloadSettingsBtn" title="Reload settings from disk, discarding unsaved changes" data-i18n="act.reload">Reload</button></div>
      </div>
    </div>

  </main>
</div>
<div class="modal-overlay" id="modalOverlay"><div class="modal" id="modalBox">
  <div class="modal-head"><h3 id="modalTitle"></h3><button class="modal-x" id="modalX">×</button></div>
  <div class="modal-body" id="modalBody"></div>
  <div class="modal-foot" id="modalFoot"></div>
</div></div>
<div class="toast" id="toast"></div>
<script>
__SLASH_COMPLETION_JS__

var BASE="__MUX_BASE_PATH__";
__MUX_AUTH_JS__
var I18N={
en:{
"cloud.remoteApprovalShort":"Remote tool approval","cloud.remoteApprovalHint":"When off, runs started through Mux Cloud deny tools that edit files or run commands.",
"cloud.state.unavailable":"Unavailable","cloud.state.not_signed_in":"Not signed in","cloud.state.off":"Off","cloud.state.connecting":"Connecting","cloud.state.connected":"Connected","cloud.state.reconnecting":"Reconnecting","cloud.state.signed_out":"Signed out","cloud.state.removed":"Removed","cloud.reason.not_signed_in":"This machine is not signed in to Mux Cloud.","cloud.reason.turned_off":"The Mux Cloud connection is turned off on this machine.","cloud.reason.agent_not_running":"The mux agent is not running. The connection starts when it runs.","cloud.reason.another_process":"Another mux process on this machine runs the Mux Cloud connection.","cloud.reason.clock_skew":"This machine's clock is off by more than 2 minutes. Fix the clock and mux will reconnect.","cloud.reason.credential_rejected":"Mux Cloud no longer accepts this machine's sign-in. Sign in again.","cloud.reason.removed":"This machine was removed from Mux Cloud. Sign in again to reconnect it.","cloud.reason.upgrade_required":"Mux Cloud needs a newer version of mux. Upgrade mux, then reconnect.","cloud.reason.unreachable":"Mux Cloud cannot be reached. mux keeps trying.","cloud.reason.connection_dropped":"The connection to Mux Cloud dropped. mux keeps trying.","cloud.reason.heartbeat_timeout":"The connection to Mux Cloud stopped responding. mux keeps trying.","cloud.reason.replaced":"Another connection for this machine replaced this one.","cloud.reason.server_restarting":"Mux Cloud is restarting. mux reconnects when it is back.","cloud.reason.rate_limited":"Too many failed attempts. mux waits before trying again.","cloud.reason.handshake_rejected":"Mux Cloud did not accept the connection. mux keeps trying.","cloud.reason.not_hosted_here":"Another mux process on this machine runs the Mux Cloud connection.","cloud.title":"Mux Cloud","cloud.desc":"Use this machine from a browser on another computer or from your phone. Conversations stay on this machine; Mux Cloud passes them through.","cloud.notice":"Anyone signed in to this Mux Cloud account can use this machine remotely, as if they were at it, including approving tools that edit files and run commands. To keep remote use read-only for those tools, turn off remote tool approval after signing in.","cloud.email":"Email","cloud.password":"Password","cloud.server":"Server","cloud.machineName":"Machine name","cloud.signIn":"Sign in","cloud.signingIn":"Signing in…","cloud.signOut":"Sign out","cloud.statusLbl":"Status","cloud.account":"Account","cloud.machine":"Machine","cloud.remoteApproval":"Allow remote users to approve tools on this machine","cloud.open":"Open Mux Cloud","cloud.failed":"Sign-in failed: ","cloud.required":"Enter your email and password.","cloud.noAccount":"No account yet?","cloud.createAccountAt":"Create one at {url}",
"chat.folder":"Folder","chat.folder.ph":"Default folder","chat.folder.tip":"Pick a recent folder or type any folder path on this machine for a new conversation. An open conversation keeps the folder it started in.","chat.autoApprove":"Auto-approve tools","chat.autoApprove.tip":"Run tools that edit files or run commands without asking for approval. Saved in this browser.","chat.autoApprove.on":"Auto-approve is on: tools run without asking.","chat.autoApprove.offRemote":"Unavailable: this machine's owner does not allow tool approvals through Mux Cloud.","chat.autoApprove.offReadOnly":"Unavailable: this mux server denies tools that edit files or run commands.",
"pal.title":"Color palette","pal.system":"System (follow OS)","pal.custom":"custom","pal.new":"New palette…","pal.edit":"Edit palette","pal.delete":"Delete palette","pal.deleteConfirm":"Delete the palette “{name}”?","pal.saved":"Palette saved","pal.hint":"Palettes and the active choice are shared with the terminal UI, the desktop app, and VS Code.","pal.id":"Id","pal.idTip":"Lowercase kebab-case, for example my-palette.","pal.name":"Name","pal.dark":"Dark palette","pal.base":"Base palette","pal.baseTip":"Supplies any color left blank.","pal.colors":"Colors (hex)","ep.import":"Import models…","ep.importTitle":"Import models from {name}","ep.importHint":"Each model you pick becomes its own endpoint with this endpoint's settings and credentials.","ep.importBtn":"Import","ep.importNone":"No new models found.","ep.importFailed":"The backend did not list its models.","ep.importAdded":"Added {n} endpoint(s).","ep.importQuerying":"Asking {name} for its models…",
"us.endpoint":"Endpoint","us.model":"Model","us.label":"Label","us.tag":"Tag","us.endpoint.tip":"Filter to one endpoint","us.model.tip":"Filter to one model","us.label.tip":"Filter usage to sessions carrying this label","us.tag.tip":"Filter usage to sessions carrying this tag","us.allEndpoints":"All endpoints","us.allModels":"All models","us.allLabels":"All labels","us.allTags":"All tags","sess.labels":"Labels","sess.tags":"Tags","sess.editLabels":"Edit labels","sess.editTags":"Edit tags","sess.labelsPh":"Labels (comma-separated)","sess.tagsPh":"Tags (key: value, comma-separated)","sess.metaSaved":"Metadata updated",
"nav.home":"Home","nav.chat":"Chat","nav.endpoints":"Endpoints","nav.mcp":"MCP Servers","nav.prompts":"Prompts","nav.subagents":"Subagents","nav.hooks":"Hooks","nav.commands":"Commands","nav.keybindings":"Keybindings","nav.skills":"Skills","nav.sessions":"Sessions","nav.settings":"Settings","grp.observability":"Observability","nav.usage":"Usage","nav.pricing":"Pricing",
"grp.config":"Configuration","grp.system":"System",
"vt.mcp":"MCP Servers","vt.hooks":"Event Hooks","vt.commands":"Custom Commands",
"act.validate":"Validate","mcp.val.running":"Connecting…","mcp.val.connected":"Connected","mcp.val.failed":"Failed","mcp.val.tools":"Tools","mcp.val.copy":"Copy details","act.reload":"Reload","act.save":"Save","act.cancel":"Cancel","act.close":"Close","act.delete":"Delete","act.edit":"Edit","act.duplicate":"Duplicate","act.viewjson":"View JSON","act.copyjson":"Copy JSON","act.copyskill":"⧉ Copy SKILL.md","act.showPassword":"Show password","act.hidePassword":"Hide password","act.showKey":"Show key","act.hideKey":"Hide key","act.copy":"Copy","act.retry":"Retry","act.view":"View","act.enable":"Enable","act.disable":"Disable","act.confirm":"Confirm","act.savesettings":"Save settings","act.allsessions":"All sessions","act.reset":"Reset","col.kind":"Kind","col.value":"Value","tag.custom":"Custom","prompts.catalogHead":"Operational prompts",
"add.endpoint":"Add endpoint","add.server":"Add server","add.profile":"Add profile","add.subagent":"Add subagent","add.hook":"Add hook","add.command":"Add command","add.binding":"Add binding","add.skill":"Add skill","act.packs":"Skill packs","pack.none":"No skill packs are bundled with this build.","pack.install":"Install","pack.remove":"Remove","pack.installAll":"Install all","pack.removeAll":"Remove installed","pack.installed":"Installed","pack.removed":"Removed","pack.skipped":"skipped","act.newchat":"New chat",
"tbl.rows":"Rows","tbl.columns":"Columns","tbl.filter":"Filter…","tbl.norows":"No rows match the current filters.","tbl.record":"record","tbl.records":"records","tbl.loading":"Loading…","tbl.failed":"Failed to load.","tbl.showing":"Showing {a}–{b} of {n}",
"toast.saved":"Saved","toast.deleted":"Deleted","toast.created":"Created","toast.copied":"Copied to clipboard","toast.nameReq":"Name is required","toast.exported":"Exported",
"modal.confirm":"Please confirm",
"empty.endpoints":"No endpoints configured yet.","empty.mcp":"No MCP servers configured yet.","empty.prompts":"No prompt profiles yet.","empty.subagents":"No subagents defined yet.","empty.hooks":"No event hooks configured.","empty.commands":"No custom commands configured.","empty.keybindings":"No keybinding overrides. Defaults are in effect.","empty.skills":"No skills found in the skills directory.","empty.sessions":"No saved sessions yet.",
"home.default":"Default endpoint","home.defaultHint":"The model used when none is specified.","home.env":"Environment","home.envHint":"This server and its active configuration.","home.recent":"Recent sessions","home.quick":"Quick actions","home.version":"Version","home.uptime":"Uptime","home.activePrompt":"Active prompt","home.auth":"Auth","home.configDir":"Configuration directory","home.authOn":"required (bearer token)","home.authOff":"disabled","home.noDefault":"No default endpoint is set.","home.manageEp":"Manage endpoints","home.msg":"msg",
"kpi.endpoints":"Endpoints","kpi.mcp":"MCP servers","kpi.prompts":"Prompts","kpi.subagents":"Subagents","kpi.skills":"Skills","kpi.hookscmds":"Hooks & commands","kpi.keybindings":"Keybindings","kpi.sessions":"Sessions","kpi.totalMsg":"Total messages",
"quick.newchat":"New chat","quick.addep":"Add endpoint","quick.sessions":"Sessions","quick.settings":"Settings",
"ext.title":"External services","ext.hint":"Observability tools from docker/compose.yaml. Credentials are local development defaults: change them before sharing the stack.","ext.on":"Telemetry export is on: reporting as {svc} to {ep}.","ext.off":"Telemetry export is off. Set observability.enabled in settings.json (or MUX_OBSERVABILITY_ENABLED=true), start docker/compose.yaml, and restart mux to fill these tools.","ext.open":"Open","ext.noauth":"no login","ext.grafana":"Dashboards (Mux folder)","ext.prometheus":"Metrics and alert rules","ext.tempo":"Traces API","ext.loki":"Logs API","ext.scrape":"This process's Prometheus endpoint",
"chat.endpoint":"Endpoint","chat.disclaimer":"mux is using the specified model. Verify important results.","chat.empty":"Pick an endpoint and start chatting with your model.","chat.thinking":"Thinking",
"col.category":"Category","act.setcategory":"Set category…","sk.allcategories":"All categories","sk.categoryhelp":"Pick a category or type your own (kebab-case). Leave blank to use the category in SKILL.md.","toast.categorySaved":"Category updated.","col.name":"Name","col.adapter":"Adapter","col.model":"Model","col.auth":"Auth","col.transport":"Transport","col.target":"Target","col.systemPrompt":"System prompt","col.description":"Description","col.tools":"Tools","col.event":"Event","col.command":"Command","col.blocking":"Blocking","col.commandId":"Command id","col.chord":"Chord","col.cmds":"Cmds","col.state":"State","col.title":"Title","col.updated":"Updated",
"tag.default":"default","tag.active":"active","tag.enabled":"enabled","tag.disabled":"disabled","tag.invalid":"invalid","tag.yes":"yes","tag.no":"no",
"set.agent":"Agent","set.context":"Context","set.features":"Features","set.rest":"REST server","set.restReq":"restart required",
"us.range":"Range","us.r.hour":"Hour","us.r.day":"Day","us.r.week":"Week","us.r.month":"Month","us.r.quarter":"Quarter","us.r.year":"Year","us.r.all":"All","us.r.hour.tip":"Last hour","us.r.day.tip":"Last 24 hours","us.r.week.tip":"Last 7 days","us.r.month.tip":"Last 30 days","us.r.quarter.tip":"Last 13 weeks","us.r.year.tip":"Last 52 weeks","us.r.all.tip":"Everything recorded","us.t.calls":"Calls","us.t.tokens":"Tokens","us.t.split":"Tokens by {dim}","us.t.cost":"Cost","us.t.latency":"Latency","us.t.ttft":"TTFT","us.t.stream":"Streaming","us.t.throughput":"Throughput","us.t.breakdown":"Usage by {dim}","us.t.heatmap":"Heatmap","us.dim":"Group by","us.dim.tip":"Dimension for the Tokens by and Usage by charts","us.dim.model":"Model","us.dim.endpoint":"Endpoint","us.dim.provider":"Provider","us.dim.callkind":"Call kind","us.other":"Other","us.s.succeeded":"Succeeded","us.s.failed":"Failed","us.s.prompt":"Prompt","us.s.cached":"Cached","us.s.output":"Output","us.s.cost":"Cost","us.errorRate":"Error rate","us.total":"Total","us.calls":"Calls","us.failures":"Failure reasons","us.hm.none":"No usage","us.hm.less":"Less","us.hm.more":"More","us.hm.quartile":"shades by quartile","us.hm.axes":"Columns: {cols} · Rows: {rows}","us.hm.x.5m":"5 minutes starting","us.hm.x.1h":"hour of day","us.hm.x.1d":"day","us.hm.x.halfday":"day of the week (AM, PM)","us.hm.x.1w":"week starting","us.hm.x.month":"week (by month)","us.hm.x.period":"period starting","us.hm.y.minute":"minutes after the column start","us.hm.y.minuteofhour":"minute of the hour","us.hm.y.hours":"hours after the column start","us.hm.y.clock":"time of day","us.hm.y.weekday":"day of the week","us.hm.y.week":"week starting","us.hm.y.weeks":"weeks after the column start","us.hm.hint":"Click a cell to list its calls below.","us.noFailures":"No failures in this range.","us.empty":"No usage in this range.","us.bd.line":"{tok} tokens · {cost} · {calls} calls","us.drill":"Calls {range}","us.drill.clear":"Clear the bucket filter","us.drill.hint":"Click a column to list its calls below.","us.chart.aria":"{chart}: use Left and Right to pick a column, Enter to list its calls.","us.t.by":"{metric} by {dim}","us.metric":"Metric","us.metric.tip":"What the by-dimension charts measure: tokens, calls, or cost","us.m.tokens":"Tokens","us.m.calls":"Calls","us.m.cost":"Cost","us.mode.tip":"Draw stacked bars or one line per series","us.mode.bars":"Bars","us.mode.lines":"Lines","us.exp.csv":"Export CSV","us.exp.csv.tip":"Download this chart's data as a CSV file","us.exp.png":"Save PNG","us.exp.png.tip":"Download this chart as a PNG image","us.exp.none":"This chart has no data to export.","us.exp.saved":"Downloaded {file}",
"lang.label":"Language"
},
es:{
"cloud.remoteApprovalShort":"Aprobación remota de herramientas","cloud.remoteApprovalHint":"Si está desactivada, las ejecuciones iniciadas desde Mux Cloud rechazan las herramientas que editan archivos o ejecutan comandos.",
"cloud.state.unavailable":"No disponible","cloud.state.not_signed_in":"Sin iniciar sesión","cloud.state.off":"Desactivado","cloud.state.connecting":"Conectando","cloud.state.connected":"Conectado","cloud.state.reconnecting":"Reconectando","cloud.state.signed_out":"Sesión cerrada","cloud.state.removed":"Eliminada","cloud.reason.not_signed_in":"Esta máquina no ha iniciado sesión en Mux Cloud.","cloud.reason.turned_off":"La conexión con Mux Cloud está desactivada en esta máquina.","cloud.reason.agent_not_running":"El agente de mux no se está ejecutando. La conexión se inicia cuando se ejecute.","cloud.reason.another_process":"Otro proceso de mux en esta máquina gestiona la conexión con Mux Cloud.","cloud.reason.clock_skew":"El reloj de esta máquina tiene un desfase de más de 2 minutos. Corrige la hora y mux volverá a conectarse.","cloud.reason.credential_rejected":"Mux Cloud ya no acepta el inicio de sesión de esta máquina. Vuelve a iniciar sesión.","cloud.reason.removed":"Esta máquina se eliminó de Mux Cloud. Vuelve a iniciar sesión para conectarla de nuevo.","cloud.reason.upgrade_required":"Mux Cloud necesita una versión más reciente de mux. Actualiza mux y vuelve a conectarte.","cloud.reason.unreachable":"No se puede contactar con Mux Cloud. mux sigue intentándolo.","cloud.reason.connection_dropped":"Se perdió la conexión con Mux Cloud. mux sigue intentándolo.","cloud.reason.heartbeat_timeout":"La conexión con Mux Cloud dejó de responder. mux sigue intentándolo.","cloud.reason.replaced":"Otra conexión de esta máquina reemplazó a esta.","cloud.reason.server_restarting":"Mux Cloud se está reiniciando. mux volverá a conectarse cuando esté disponible.","cloud.reason.rate_limited":"Demasiados intentos fallidos. mux espera antes de volver a intentarlo.","cloud.reason.handshake_rejected":"Mux Cloud no aceptó la conexión. mux sigue intentándolo.","cloud.reason.not_hosted_here":"Otro proceso de mux en esta máquina gestiona la conexión con Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"Usa esta máquina desde un navegador en otro equipo o desde tu teléfono. Las conversaciones se quedan en esta máquina; Mux Cloud solo las transmite.","cloud.notice":"Cualquier persona que inicie sesión en esta cuenta de Mux Cloud puede usar esta máquina de forma remota, como si estuviera frente a ella, incluso aprobar herramientas que editan archivos y ejecutan comandos. Para que el uso remoto sea de solo lectura con esas herramientas, desactiva la aprobación remota de herramientas después de iniciar sesión.","cloud.email":"Correo electrónico","cloud.password":"Contraseña","cloud.server":"Servidor","cloud.machineName":"Nombre de la máquina","cloud.signIn":"Iniciar sesión","cloud.signingIn":"Iniciando sesión…","cloud.signOut":"Cerrar sesión","cloud.statusLbl":"Estado","cloud.account":"Cuenta","cloud.machine":"Máquina","cloud.remoteApproval":"Permitir que usuarios remotos aprueben herramientas en esta máquina","cloud.open":"Abrir Mux Cloud","cloud.failed":"Error al iniciar sesión: ","cloud.required":"Introduce tu correo electrónico y tu contraseña.","cloud.noAccount":"¿Aún no tienes cuenta?","cloud.createAccountAt":"Crea una en {url}",
"chat.folder":"Carpeta","chat.folder.ph":"Carpeta predeterminada","chat.folder.tip":"Elige una carpeta reciente o escribe cualquier ruta de carpeta de esta máquina para una conversación nueva. Una conversación abierta conserva la carpeta en la que empezó.","chat.autoApprove":"Aprobar auto.","chat.autoApprove.tip":"Ejecuta sin pedir aprobación las herramientas que editan archivos o ejecutan comandos. Se guarda en este navegador.","chat.autoApprove.on":"La aprobación automática está activada: las herramientas se ejecutan sin preguntar.","chat.autoApprove.offRemote":"No disponible: el propietario de esta máquina no permite aprobar herramientas a través de Mux Cloud.","chat.autoApprove.offReadOnly":"No disponible: este servidor de mux rechaza las herramientas que editan archivos o ejecutan comandos.",
"pal.title":"Paleta de colores","pal.system":"Sistema (seguir el SO)","pal.custom":"personalizada","pal.new":"Nueva paleta…","pal.edit":"Editar paleta","pal.delete":"Eliminar paleta","pal.deleteConfirm":"¿Eliminar la paleta “{name}”?","pal.saved":"Paleta guardada","pal.hint":"Las paletas y la elección activa se comparten con la interfaz de terminal, la app de escritorio y VS Code.","pal.id":"Id","pal.idTip":"Minúsculas en kebab-case, por ejemplo my-palette.","pal.name":"Nombre","pal.dark":"Paleta oscura","pal.base":"Paleta base","pal.baseTip":"Aporta los colores que se dejen en blanco.","pal.colors":"Colores (hex)","ep.import":"Importar modelos…","ep.importTitle":"Importar modelos de {name}","ep.importHint":"Cada modelo elegido se convierte en su propio endpoint con la configuración y credenciales de este.","ep.importBtn":"Importar","ep.importNone":"No se encontraron modelos nuevos.","ep.importFailed":"El backend no listó sus modelos.","ep.importAdded":"Se añadieron {n} endpoint(s).","ep.importQuerying":"Consultando los modelos de {name}…",
"nav.home":"Inicio","nav.chat":"Chat","nav.endpoints":"Endpoints","nav.mcp":"Servidores MCP","nav.prompts":"Prompts","nav.subagents":"Subagentes","nav.hooks":"Hooks","nav.commands":"Comandos","nav.keybindings":"Atajos de teclado","nav.skills":"Habilidades","nav.sessions":"Sesiones","nav.settings":"Ajustes",
"grp.config":"Configuración","grp.system":"Sistema",
"vt.mcp":"Servidores MCP","vt.hooks":"Hooks de eventos","vt.commands":"Comandos personalizados",
"act.validate":"Validar","mcp.val.running":"Conectando…","mcp.val.connected":"Conectado","mcp.val.failed":"Error","mcp.val.tools":"Herramientas","mcp.val.copy":"Copiar detalles","act.reload":"Recargar","act.save":"Guardar","act.cancel":"Cancelar","act.close":"Cerrar","act.delete":"Eliminar","act.edit":"Editar","act.duplicate":"Duplicar","act.viewjson":"Ver JSON","act.copyjson":"Copiar JSON","act.copyskill":"⧉ Copiar SKILL.md","act.showPassword":"Mostrar contraseña","act.hidePassword":"Ocultar contraseña","act.showKey":"Mostrar clave","act.hideKey":"Ocultar clave","act.copy":"Copiar","act.retry":"Reintentar","act.view":"Ver","act.enable":"Activar","act.disable":"Desactivar","act.confirm":"Confirmar","act.savesettings":"Guardar ajustes","act.allsessions":"Todas las sesiones",
"add.endpoint":"Añadir endpoint","add.server":"Añadir servidor","add.profile":"Añadir perfil","add.subagent":"Añadir subagente","add.hook":"Añadir hook","add.command":"Añadir comando","add.binding":"Añadir atajo","add.skill":"Añadir habilidad","act.packs":"Paquetes de habilidades","pack.none":"Esta versión no incluye paquetes de habilidades.","pack.install":"Instalar","pack.remove":"Quitar","pack.installAll":"Instalar todo","pack.removeAll":"Quitar instalados","pack.installed":"Instalados","pack.removed":"Quitados","pack.skipped":"omitidos","act.newchat":"Nuevo chat",
"tbl.rows":"Filas","tbl.columns":"Columnas","tbl.filter":"Filtrar…","tbl.norows":"Ninguna fila coincide con los filtros.","tbl.record":"registro","tbl.records":"registros","tbl.loading":"Cargando…","tbl.failed":"Error al cargar.","tbl.showing":"Mostrando {a}–{b} de {n}",
"toast.saved":"Guardado","toast.deleted":"Eliminado","toast.created":"Creado","toast.copied":"Copiado al portapapeles","toast.nameReq":"El nombre es obligatorio","toast.exported":"Exportado",
"modal.confirm":"Confirme por favor",
"empty.endpoints":"Aún no hay endpoints configurados.","empty.mcp":"Aún no hay servidores MCP configurados.","empty.prompts":"Aún no hay perfiles de prompt.","empty.subagents":"Aún no hay subagentes definidos.","empty.hooks":"No hay hooks de eventos configurados.","empty.commands":"No hay comandos personalizados configurados.","empty.keybindings":"Sin atajos personalizados. Se usan los predeterminados.","empty.skills":"No se encontraron habilidades en el directorio.","empty.sessions":"Aún no hay sesiones guardadas.",
"home.default":"Endpoint predeterminado","home.defaultHint":"El modelo usado cuando no se especifica ninguno.","home.env":"Entorno","home.envHint":"Este servidor y su configuración activa.","home.recent":"Sesiones recientes","home.quick":"Acciones rápidas","home.version":"Versión","home.uptime":"Tiempo activo","home.activePrompt":"Prompt activo","home.auth":"Autenticación","home.configDir":"Directorio de configuración","home.authOn":"requerida (token bearer)","home.authOff":"desactivada","home.noDefault":"No hay endpoint predeterminado.","home.manageEp":"Gestionar endpoints","home.msg":"msj",
"kpi.endpoints":"Endpoints","kpi.mcp":"Servidores MCP","kpi.prompts":"Prompts","kpi.subagents":"Subagentes","kpi.skills":"Habilidades","kpi.hookscmds":"Hooks y comandos","kpi.keybindings":"Atajos de teclado","kpi.sessions":"Sesiones","kpi.totalMsg":"Mensajes totales",
"quick.newchat":"Nuevo chat","quick.addep":"Añadir endpoint","quick.sessions":"Sesiones","quick.settings":"Ajustes",
"ext.title":"Servicios externos","ext.hint":"Herramientas de observabilidad de docker/compose.yaml. Las credenciales son valores predeterminados de desarrollo local: cámbielas antes de compartir el stack.","ext.on":"La exportación de telemetría está activa: se informa como {svc} a {ep}.","ext.off":"La exportación de telemetría está desactivada. Configure observability.enabled en settings.json (o MUX_OBSERVABILITY_ENABLED=true), inicie docker/compose.yaml y reinicie mux para llenar estas herramientas.","ext.open":"Abrir","ext.noauth":"sin inicio de sesión","ext.grafana":"Paneles (carpeta Mux)","ext.prometheus":"Métricas y reglas de alerta","ext.tempo":"API de trazas","ext.loki":"API de registros","ext.scrape":"Endpoint de Prometheus de este proceso",
"chat.endpoint":"Endpoint","chat.disclaimer":"mux está usando el modelo especificado. Verifique los resultados importantes.","chat.empty":"Elige un endpoint y empieza a chatear con tu modelo.",
"col.category":"Categoría","act.setcategory":"Asignar categoría…","sk.allcategories":"Todas las categorías","sk.categoryhelp":"Elija una categoría o escriba la suya (kebab-case). Déjela vacía para usar la categoría de SKILL.md.","toast.categorySaved":"Categoría actualizada.","col.name":"Nombre","col.adapter":"Adaptador","col.model":"Modelo","col.auth":"Autenticación","col.transport":"Transporte","col.target":"Destino","col.systemPrompt":"Prompt del sistema","col.description":"Descripción","col.tools":"Herramientas","col.event":"Evento","col.command":"Comando","col.blocking":"Bloqueante","col.commandId":"ID de comando","col.chord":"Combinación","col.cmds":"Cmds","col.state":"Estado","col.title":"Título","col.updated":"Actualizado",
"tag.default":"predeterminado","tag.active":"activo","tag.enabled":"activado","tag.disabled":"desactivado","tag.invalid":"no válido","tag.yes":"sí","tag.no":"no",
"set.agent":"Agente","set.context":"Contexto","set.features":"Funciones","set.rest":"Servidor REST","set.restReq":"requiere reinicio",
"us.range":"Rango","us.r.hour":"Hora","us.r.day":"Día","us.r.week":"Semana","us.r.month":"Mes","us.r.quarter":"Trimestre","us.r.year":"Año","us.r.all":"Todo","us.r.hour.tip":"Última hora","us.r.day.tip":"Últimas 24 horas","us.r.week.tip":"Últimos 7 días","us.r.month.tip":"Últimos 30 días","us.r.quarter.tip":"Últimas 13 semanas","us.r.year.tip":"Últimas 52 semanas","us.r.all.tip":"Todo lo registrado","us.t.calls":"Llamadas","us.t.tokens":"Tokens","us.t.split":"Tokens por {dim}","us.t.cost":"Coste","us.t.latency":"Latencia","us.t.ttft":"TTFT","us.t.stream":"Transmisión","us.t.throughput":"Rendimiento","us.t.breakdown":"Uso por {dim}","us.t.heatmap":"Mapa de calor","us.dim":"Agrupar por","us.dim.tip":"Dimensión de los gráficos Tokens por y Uso por","us.dim.model":"Modelo","us.dim.endpoint":"Endpoint","us.dim.provider":"Proveedor","us.dim.callkind":"Tipo de llamada","us.other":"Otros","us.s.succeeded":"Correctas","us.s.failed":"Fallidas","us.s.prompt":"Prompt","us.s.cached":"En caché","us.s.output":"Salida","us.s.cost":"Coste","us.errorRate":"Tasa de error","us.total":"Total","us.calls":"Llamadas","us.failures":"Motivos de fallo","us.hm.none":"Sin uso","us.hm.less":"Menos","us.hm.more":"Más","us.hm.quartile":"tonos por cuartil","us.hm.axes":"Columnas: {cols} · Filas: {rows}","us.hm.x.5m":"5 minutos (inicio)","us.hm.x.1h":"hora del día","us.hm.x.1d":"día","us.hm.x.halfday":"día de la semana (a. m., p. m.)","us.hm.x.1w":"semana (inicio)","us.hm.x.month":"semana (por mes)","us.hm.x.period":"periodo (inicio)","us.hm.y.minute":"minutos desde el inicio de la columna","us.hm.y.minuteofhour":"minuto de la hora","us.hm.y.hours":"horas desde el inicio de la columna","us.hm.y.clock":"hora del día","us.hm.y.weekday":"día de la semana","us.hm.y.week":"semana (inicio)","us.hm.y.weeks":"semanas desde el inicio de la columna","us.hm.hint":"Haz clic en una celda para ver sus llamadas abajo.","us.noFailures":"No hay fallos en este rango.","us.empty":"No hay uso en este rango.","us.bd.line":"{tok} tokens · {cost} · {calls} llamadas","us.drill":"Llamadas {range}","us.drill.clear":"Quitar el filtro del intervalo","us.drill.hint":"Haz clic en una columna para ver sus llamadas abajo.","us.chart.aria":"{chart}: usa Izquierda y Derecha para elegir una columna e Intro para ver sus llamadas.","us.t.by":"{metric} por {dim}","us.metric":"Métrica","us.metric.tip":"Qué miden los gráficos por dimensión: tokens, llamadas o coste","us.m.tokens":"Tokens","us.m.calls":"Llamadas","us.m.cost":"Coste","us.mode.tip":"Dibujar barras apiladas o una línea por serie","us.mode.bars":"Barras","us.mode.lines":"Líneas","us.exp.csv":"Exportar CSV","us.exp.csv.tip":"Descargar los datos de este gráfico como archivo CSV","us.exp.png":"Guardar PNG","us.exp.png.tip":"Descargar este gráfico como imagen PNG","us.exp.none":"Este gráfico no tiene datos para exportar.","us.exp.saved":"Descargado {file}",
"lang.label":"Idioma"
},
pt:{
"cloud.remoteApprovalShort":"Aprovação remota de ferramentas","cloud.remoteApprovalHint":"Quando desativada, as execuções iniciadas pelo Mux Cloud recusam ferramentas que editam arquivos ou executam comandos.",
"cloud.state.unavailable":"Indisponível","cloud.state.not_signed_in":"Sem sessão iniciada","cloud.state.off":"Desativado","cloud.state.connecting":"Conectando","cloud.state.connected":"Conectado","cloud.state.reconnecting":"Reconectando","cloud.state.signed_out":"Sessão encerrada","cloud.state.removed":"Removida","cloud.reason.not_signed_in":"Esta máquina não está conectada a uma conta do Mux Cloud.","cloud.reason.turned_off":"A conexão com o Mux Cloud está desativada nesta máquina.","cloud.reason.agent_not_running":"O agente mux não está em execução. A conexão começa quando ele for executado.","cloud.reason.another_process":"Outro processo do mux nesta máquina mantém a conexão com o Mux Cloud.","cloud.reason.clock_skew":"O relógio desta máquina está mais de 2 minutos fora do horário. Corrija o relógio e o mux se reconectará.","cloud.reason.credential_rejected":"O Mux Cloud não aceita mais o login desta máquina. Entre novamente.","cloud.reason.removed":"Esta máquina foi removida do Mux Cloud. Entre novamente para reconectá-la.","cloud.reason.upgrade_required":"O Mux Cloud precisa de uma versão mais recente do mux. Atualize o mux e reconecte.","cloud.reason.unreachable":"Não é possível acessar o Mux Cloud. O mux continua tentando.","cloud.reason.connection_dropped":"A conexão com o Mux Cloud caiu. O mux continua tentando.","cloud.reason.heartbeat_timeout":"A conexão com o Mux Cloud parou de responder. O mux continua tentando.","cloud.reason.replaced":"Outra conexão desta máquina substituiu esta.","cloud.reason.server_restarting":"O Mux Cloud está reiniciando. O mux se reconecta quando ele voltar.","cloud.reason.rate_limited":"Muitas tentativas com falha. O mux aguarda antes de tentar novamente.","cloud.reason.handshake_rejected":"O Mux Cloud não aceitou a conexão. O mux continua tentando.","cloud.reason.not_hosted_here":"Outro processo do mux nesta máquina mantém a conexão com o Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"Use esta máquina de um navegador em outro computador ou do seu celular. As conversas ficam nesta máquina; o Mux Cloud apenas as repassa.","cloud.notice":"Qualquer pessoa conectada a esta conta do Mux Cloud pode usar esta máquina remotamente, como se estivesse diante dela, inclusive aprovar ferramentas que editam arquivos e executam comandos. Para manter o uso remoto somente leitura nessas ferramentas, desative a aprovação remota de ferramentas depois de entrar.","cloud.email":"E-mail","cloud.password":"Senha","cloud.server":"Servidor","cloud.machineName":"Nome da máquina","cloud.signIn":"Entrar","cloud.signingIn":"Entrando…","cloud.signOut":"Sair","cloud.statusLbl":"Status","cloud.account":"Conta","cloud.machine":"Máquina","cloud.remoteApproval":"Permitir que usuários remotos aprovem ferramentas nesta máquina","cloud.open":"Abrir o Mux Cloud","cloud.failed":"Falha ao entrar: ","cloud.required":"Digite seu e-mail e sua senha.","cloud.noAccount":"Ainda não tem conta?","cloud.createAccountAt":"Crie uma em {url}",
"chat.folder":"Pasta","chat.folder.ph":"Pasta padrão","chat.folder.tip":"Escolha uma pasta recente ou digite qualquer caminho de pasta desta máquina para uma nova conversa. Uma conversa aberta mantém a pasta em que começou.","chat.autoApprove":"Aprovar auto.","chat.autoApprove.tip":"Executa sem pedir aprovação as ferramentas que editam arquivos ou executam comandos. Fica salvo neste navegador.","chat.autoApprove.on":"A aprovação automática está ativada: as ferramentas são executadas sem perguntar.","chat.autoApprove.offRemote":"Indisponível: o dono desta máquina não permite aprovar ferramentas pelo Mux Cloud.","chat.autoApprove.offReadOnly":"Indisponível: este servidor do mux recusa ferramentas que editam arquivos ou executam comandos.",
"pal.title":"Paleta de cores","pal.system":"Sistema (seguir o SO)","pal.custom":"personalizada","pal.new":"Nova paleta…","pal.edit":"Editar paleta","pal.delete":"Excluir paleta","pal.deleteConfirm":"Excluir a paleta “{name}”?","pal.saved":"Paleta salva","pal.hint":"As paletas e a escolha ativa são compartilhadas com a interface de terminal, o app desktop e o VS Code.","pal.id":"Id","pal.idTip":"Minúsculas em kebab-case, por exemplo my-palette.","pal.name":"Nome","pal.dark":"Paleta escura","pal.base":"Paleta base","pal.baseTip":"Fornece as cores deixadas em branco.","pal.colors":"Cores (hex)","ep.import":"Importar modelos…","ep.importTitle":"Importar modelos de {name}","ep.importHint":"Cada modelo escolhido vira um endpoint próprio com as configurações e credenciais deste.","ep.importBtn":"Importar","ep.importNone":"Nenhum modelo novo encontrado.","ep.importFailed":"O backend não listou seus modelos.","ep.importAdded":"{n} endpoint(s) adicionado(s).","ep.importQuerying":"Consultando os modelos de {name}…",
"nav.home":"Início","nav.chat":"Chat","nav.endpoints":"Endpoints","nav.mcp":"Servidores MCP","nav.prompts":"Prompts","nav.subagents":"Subagentes","nav.hooks":"Hooks","nav.commands":"Comandos","nav.keybindings":"Atalhos de teclado","nav.skills":"Habilidades","nav.sessions":"Sessões","nav.settings":"Configurações",
"grp.config":"Configuração","grp.system":"Sistema",
"vt.mcp":"Servidores MCP","vt.hooks":"Hooks de eventos","vt.commands":"Comandos personalizados",
"act.validate":"Validar","mcp.val.running":"Conectando…","mcp.val.connected":"Conectado","mcp.val.failed":"Falhou","mcp.val.tools":"Ferramentas","mcp.val.copy":"Copiar detalhes","act.reload":"Recarregar","act.save":"Salvar","act.cancel":"Cancelar","act.close":"Fechar","act.delete":"Excluir","act.edit":"Editar","act.duplicate":"Duplicar","act.viewjson":"Ver JSON","act.copyjson":"Copiar JSON","act.copyskill":"⧉ Copiar SKILL.md","act.showPassword":"Mostrar senha","act.hidePassword":"Ocultar senha","act.showKey":"Mostrar chave","act.hideKey":"Ocultar chave","act.copy":"Copiar","act.retry":"Tentar novamente","act.view":"Ver","act.enable":"Ativar","act.disable":"Desativar","act.confirm":"Confirmar","act.savesettings":"Salvar configurações","act.allsessions":"Todas as sessões",
"add.endpoint":"Adicionar endpoint","add.server":"Adicionar servidor","add.profile":"Adicionar perfil","add.subagent":"Adicionar subagente","add.hook":"Adicionar hook","add.command":"Adicionar comando","add.binding":"Adicionar atalho","add.skill":"Adicionar habilidade","act.packs":"Pacotes de habilidades","pack.none":"Esta versão não inclui pacotes de habilidades.","pack.install":"Instalar","pack.remove":"Remover","pack.installAll":"Instalar tudo","pack.removeAll":"Remover instalados","pack.installed":"Instalados","pack.removed":"Removidos","pack.skipped":"ignorados","act.newchat":"Novo chat",
"tbl.rows":"Linhas","tbl.columns":"Colunas","tbl.filter":"Filtrar…","tbl.norows":"Nenhuma linha corresponde aos filtros.","tbl.record":"registro","tbl.records":"registros","tbl.loading":"Carregando…","tbl.failed":"Falha ao carregar.","tbl.showing":"Mostrando {a}–{b} de {n}",
"toast.saved":"Salvo","toast.deleted":"Excluído","toast.created":"Criado","toast.copied":"Copiado para a área de transferência","toast.nameReq":"O nome é obrigatório","toast.exported":"Exportado",
"modal.confirm":"Confirme, por favor",
"empty.endpoints":"Nenhum endpoint configurado ainda.","empty.mcp":"Nenhum servidor MCP configurado ainda.","empty.prompts":"Nenhum perfil de prompt ainda.","empty.subagents":"Nenhum subagente definido ainda.","empty.hooks":"Nenhum hook de evento configurado.","empty.commands":"Nenhum comando personalizado configurado.","empty.keybindings":"Sem atalhos personalizados. Os padrões estão em vigor.","empty.skills":"Nenhuma habilidade encontrada no diretório.","empty.sessions":"Nenhuma sessão salva ainda.",
"home.default":"Endpoint padrão","home.defaultHint":"O modelo usado quando nenhum é especificado.","home.env":"Ambiente","home.envHint":"Este servidor e sua configuração ativa.","home.recent":"Sessões recentes","home.quick":"Ações rápidas","home.version":"Versão","home.uptime":"Tempo ativo","home.activePrompt":"Prompt ativo","home.auth":"Autenticação","home.configDir":"Diretório de configuração","home.authOn":"obrigatória (token bearer)","home.authOff":"desativada","home.noDefault":"Nenhum endpoint padrão definido.","home.manageEp":"Gerenciar endpoints","home.msg":"msg",
"kpi.endpoints":"Endpoints","kpi.mcp":"Servidores MCP","kpi.prompts":"Prompts","kpi.subagents":"Subagentes","kpi.skills":"Habilidades","kpi.hookscmds":"Hooks e comandos","kpi.keybindings":"Atalhos de teclado","kpi.sessions":"Sessões","kpi.totalMsg":"Total de mensagens",
"quick.newchat":"Novo chat","quick.addep":"Adicionar endpoint","quick.sessions":"Sessões","quick.settings":"Configurações",
"ext.title":"Serviços externos","ext.hint":"Ferramentas de observabilidade do docker/compose.yaml. As credenciais são padrões de desenvolvimento local: altere-as antes de compartilhar o stack.","ext.on":"A exportação de telemetria está ativa: reportando como {svc} para {ep}.","ext.off":"A exportação de telemetria está desativada. Defina observability.enabled no settings.json (ou MUX_OBSERVABILITY_ENABLED=true), inicie o docker/compose.yaml e reinicie o mux para preencher estas ferramentas.","ext.open":"Abrir","ext.noauth":"sem login","ext.grafana":"Painéis (pasta Mux)","ext.prometheus":"Métricas e regras de alerta","ext.tempo":"API de traces","ext.loki":"API de logs","ext.scrape":"Endpoint Prometheus deste processo",
"chat.endpoint":"Endpoint","chat.disclaimer":"O mux está usando o modelo especificado. Verifique os resultados importantes.","chat.empty":"Escolha um endpoint e comece a conversar com seu modelo.",
"col.category":"Categoria","act.setcategory":"Definir categoria…","sk.allcategories":"Todas as categorias","sk.categoryhelp":"Escolha uma categoria ou digite a sua (kebab-case). Deixe em branco para usar a categoria do SKILL.md.","toast.categorySaved":"Categoria atualizada.","col.name":"Nome","col.adapter":"Adaptador","col.model":"Modelo","col.auth":"Autenticação","col.transport":"Transporte","col.target":"Destino","col.systemPrompt":"Prompt do sistema","col.description":"Descrição","col.tools":"Ferramentas","col.event":"Evento","col.command":"Comando","col.blocking":"Bloqueante","col.commandId":"ID do comando","col.chord":"Combinação","col.cmds":"Cmds","col.state":"Estado","col.title":"Título","col.updated":"Atualizado",
"tag.default":"padrão","tag.active":"ativo","tag.enabled":"ativado","tag.disabled":"desativado","tag.invalid":"inválido","tag.yes":"sim","tag.no":"não",
"set.agent":"Agente","set.context":"Contexto","set.features":"Recursos","set.rest":"Servidor REST","set.restReq":"requer reinício",
"us.range":"Intervalo","us.r.hour":"Hora","us.r.day":"Dia","us.r.week":"Semana","us.r.month":"Mês","us.r.quarter":"Trimestre","us.r.year":"Ano","us.r.all":"Tudo","us.r.hour.tip":"Última hora","us.r.day.tip":"Últimas 24 horas","us.r.week.tip":"Últimos 7 dias","us.r.month.tip":"Últimos 30 dias","us.r.quarter.tip":"Últimas 13 semanas","us.r.year.tip":"Últimas 52 semanas","us.r.all.tip":"Tudo o que foi registrado","us.t.calls":"Chamadas","us.t.tokens":"Tokens","us.t.split":"Tokens por {dim}","us.t.cost":"Custo","us.t.latency":"Latência","us.t.ttft":"TTFT","us.t.stream":"Streaming","us.t.throughput":"Vazão","us.t.breakdown":"Uso por {dim}","us.t.heatmap":"Mapa de calor","us.dim":"Agrupar por","us.dim.tip":"Dimensão dos gráficos Tokens por e Uso por","us.dim.model":"Modelo","us.dim.endpoint":"Endpoint","us.dim.provider":"Provedor","us.dim.callkind":"Tipo de chamada","us.other":"Outros","us.s.succeeded":"Bem-sucedidas","us.s.failed":"Com falha","us.s.prompt":"Prompt","us.s.cached":"Em cache","us.s.output":"Saída","us.s.cost":"Custo","us.errorRate":"Taxa de erro","us.total":"Total","us.calls":"Chamadas","us.failures":"Motivos de falha","us.hm.none":"Sem uso","us.hm.less":"Menos","us.hm.more":"Mais","us.hm.quartile":"tons por quartil","us.hm.axes":"Colunas: {cols} · Linhas: {rows}","us.hm.x.5m":"5 minutos (início)","us.hm.x.1h":"hora do dia","us.hm.x.1d":"dia","us.hm.x.halfday":"dia da semana (manhã, tarde)","us.hm.x.1w":"semana (início)","us.hm.x.month":"semana (por mês)","us.hm.x.period":"período (início)","us.hm.y.minute":"minutos desde o início da coluna","us.hm.y.minuteofhour":"minuto da hora","us.hm.y.hours":"horas desde o início da coluna","us.hm.y.clock":"hora do dia","us.hm.y.weekday":"dia da semana","us.hm.y.week":"semana (início)","us.hm.y.weeks":"semanas desde o início da coluna","us.hm.hint":"Clique em uma célula para ver as chamadas abaixo.","us.noFailures":"Nenhuma falha neste intervalo.","us.empty":"Nenhum uso neste intervalo.","us.bd.line":"{tok} tokens · {cost} · {calls} chamadas","us.drill":"Chamadas {range}","us.drill.clear":"Limpar o filtro do intervalo","us.drill.hint":"Clique em uma coluna para ver as chamadas abaixo.","us.chart.aria":"{chart}: use Esquerda e Direita para escolher uma coluna e Enter para ver as chamadas.","us.t.by":"{metric} por {dim}","us.metric":"Métrica","us.metric.tip":"O que os gráficos por dimensão medem: tokens, chamadas ou custo","us.m.tokens":"Tokens","us.m.calls":"Chamadas","us.m.cost":"Custo","us.mode.tip":"Desenhar barras empilhadas ou uma linha por série","us.mode.bars":"Barras","us.mode.lines":"Linhas","us.exp.csv":"Exportar CSV","us.exp.csv.tip":"Baixar os dados deste gráfico como arquivo CSV","us.exp.png":"Salvar PNG","us.exp.png.tip":"Baixar este gráfico como imagem PNG","us.exp.none":"Este gráfico não tem dados para exportar.","us.exp.saved":"Baixado {file}",
"lang.label":"Idioma"
},
fr:{
"cloud.remoteApprovalShort":"Approbation à distance des outils","cloud.remoteApprovalHint":"Désactivée, les exécutions lancées depuis Mux Cloud refusent les outils qui modifient des fichiers ou exécutent des commandes.",
"cloud.state.unavailable":"Indisponible","cloud.state.not_signed_in":"Non connecté au compte","cloud.state.off":"Désactivé","cloud.state.connecting":"Connexion en cours","cloud.state.connected":"Connecté","cloud.state.reconnecting":"Reconnexion en cours","cloud.state.signed_out":"Session fermée","cloud.state.removed":"Supprimée","cloud.reason.not_signed_in":"Cette machine n'est pas connectée à un compte Mux Cloud.","cloud.reason.turned_off":"La connexion à Mux Cloud est désactivée sur cette machine.","cloud.reason.agent_not_running":"L'agent mux n'est pas en cours d'exécution. La connexion démarre dès qu'il s'exécute.","cloud.reason.another_process":"Un autre processus mux sur cette machine gère la connexion à Mux Cloud.","cloud.reason.clock_skew":"L'horloge de cette machine est décalée de plus de 2 minutes. Corrigez l'heure et mux se reconnectera.","cloud.reason.credential_rejected":"Mux Cloud n'accepte plus la connexion de cette machine. Reconnectez-vous.","cloud.reason.removed":"Cette machine a été supprimée de Mux Cloud. Reconnectez-vous pour la rattacher.","cloud.reason.upgrade_required":"Mux Cloud nécessite une version plus récente de mux. Mettez mux à jour, puis reconnectez-vous.","cloud.reason.unreachable":"Mux Cloud est injoignable. mux continue d'essayer.","cloud.reason.connection_dropped":"La connexion à Mux Cloud a été interrompue. mux continue d'essayer.","cloud.reason.heartbeat_timeout":"La connexion à Mux Cloud ne répond plus. mux continue d'essayer.","cloud.reason.replaced":"Une autre connexion de cette machine a remplacé celle-ci.","cloud.reason.server_restarting":"Mux Cloud redémarre. mux se reconnectera dès son retour.","cloud.reason.rate_limited":"Trop de tentatives échouées. mux patiente avant de réessayer.","cloud.reason.handshake_rejected":"Mux Cloud n'a pas accepté la connexion. mux continue d'essayer.","cloud.reason.not_hosted_here":"Un autre processus mux sur cette machine gère la connexion à Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"Utilisez cette machine depuis un navigateur sur un autre ordinateur ou depuis votre téléphone. Les conversations restent sur cette machine ; Mux Cloud se contente de les relayer.","cloud.notice":"Toute personne connectée à ce compte Mux Cloud peut utiliser cette machine à distance, comme si elle était devant, y compris approuver des outils qui modifient des fichiers et exécutent des commandes. Pour que l'usage à distance reste en lecture seule pour ces outils, désactivez l'approbation à distance des outils une fois connecté.","cloud.email":"E-mail","cloud.password":"Mot de passe","cloud.server":"Serveur","cloud.machineName":"Nom de la machine","cloud.signIn":"Se connecter","cloud.signingIn":"Connexion…","cloud.signOut":"Se déconnecter","cloud.statusLbl":"État","cloud.account":"Compte","cloud.machine":"Machine","cloud.remoteApproval":"Autoriser les utilisateurs distants à approuver des outils sur cette machine","cloud.open":"Ouvrir Mux Cloud","cloud.failed":"Échec de la connexion : ","cloud.required":"Saisissez votre e-mail et votre mot de passe.","cloud.noAccount":"Pas encore de compte ?","cloud.createAccountAt":"Créez-en un sur {url}",
"chat.folder":"Dossier","chat.folder.ph":"Dossier par défaut","chat.folder.tip":"Choisissez un dossier récent ou saisissez le chemin de n'importe quel dossier de cette machine pour une nouvelle conversation. Une conversation ouverte garde le dossier où elle a commencé.","chat.autoApprove":"Approuver auto.","chat.autoApprove.tip":"Exécute sans demander d'approbation les outils qui modifient des fichiers ou exécutent des commandes. Enregistré dans ce navigateur.","chat.autoApprove.on":"L'approbation automatique est activée : les outils s'exécutent sans demander.","chat.autoApprove.offRemote":"Indisponible : le propriétaire de cette machine n'autorise pas l'approbation des outils via Mux Cloud.","chat.autoApprove.offReadOnly":"Indisponible : ce serveur mux refuse les outils qui modifient des fichiers ou exécutent des commandes.",
"pal.title":"Palette de couleurs","pal.system":"Système (suivre l'OS)","pal.custom":"personnalisée","pal.new":"Nouvelle palette…","pal.edit":"Modifier la palette","pal.delete":"Supprimer la palette","pal.deleteConfirm":"Supprimer la palette “{name}” ?","pal.saved":"Palette enregistrée","pal.hint":"Les palettes et le choix actif sont partagés avec l'interface terminal, l'application de bureau et VS Code.","pal.id":"Id","pal.idTip":"Minuscules en kebab-case, par exemple my-palette.","pal.name":"Nom","pal.dark":"Palette sombre","pal.base":"Palette de base","pal.baseTip":"Fournit les couleurs laissées vides.","pal.colors":"Couleurs (hex)","ep.import":"Importer des modèles…","ep.importTitle":"Importer des modèles depuis {name}","ep.importHint":"Chaque modèle choisi devient un point de terminaison avec les paramètres et identifiants de celui-ci.","ep.importBtn":"Importer","ep.importNone":"Aucun nouveau modèle trouvé.","ep.importFailed":"Le backend n'a pas listé ses modèles.","ep.importAdded":"{n} point(s) de terminaison ajouté(s).","ep.importQuerying":"Interrogation des modèles de {name}…",
"nav.home":"Accueil","nav.chat":"Chat","nav.endpoints":"Endpoints","nav.mcp":"Serveurs MCP","nav.prompts":"Prompts","nav.subagents":"Sous-agents","nav.hooks":"Hooks","nav.commands":"Commandes","nav.keybindings":"Raccourcis clavier","nav.skills":"Compétences","nav.sessions":"Sessions","nav.settings":"Paramètres",
"grp.config":"Configuration","grp.system":"Système",
"vt.mcp":"Serveurs MCP","vt.hooks":"Hooks d’événements","vt.commands":"Commandes personnalisées",
"act.validate":"Valider","mcp.val.running":"Connexion…","mcp.val.connected":"Connecté","mcp.val.failed":"Échec","mcp.val.tools":"Outils","mcp.val.copy":"Copier les détails","act.reload":"Recharger","act.save":"Enregistrer","act.cancel":"Annuler","act.close":"Fermer","act.delete":"Supprimer","act.edit":"Modifier","act.duplicate":"Dupliquer","act.viewjson":"Voir le JSON","act.copyjson":"Copier le JSON","act.copyskill":"⧉ Copier SKILL.md","act.showPassword":"Afficher le mot de passe","act.hidePassword":"Masquer le mot de passe","act.showKey":"Afficher la clé","act.hideKey":"Masquer la clé","act.copy":"Copier","act.retry":"Réessayer","act.view":"Voir","act.enable":"Activer","act.disable":"Désactiver","act.confirm":"Confirmer","act.savesettings":"Enregistrer les paramètres","act.allsessions":"Toutes les sessions",
"add.endpoint":"Ajouter un endpoint","add.server":"Ajouter un serveur","add.profile":"Ajouter un profil","add.subagent":"Ajouter un sous-agent","add.hook":"Ajouter un hook","add.command":"Ajouter une commande","add.binding":"Ajouter un raccourci","add.skill":"Ajouter une compétence","act.packs":"Packs de compétences","pack.none":"Aucun pack de compétences n’est inclus dans cette version.","pack.install":"Installer","pack.remove":"Retirer","pack.installAll":"Tout installer","pack.removeAll":"Retirer les installées","pack.installed":"Installées","pack.removed":"Retirées","pack.skipped":"ignorées","act.newchat":"Nouveau chat",
"tbl.rows":"Lignes","tbl.columns":"Colonnes","tbl.filter":"Filtrer…","tbl.norows":"Aucune ligne ne correspond aux filtres.","tbl.record":"enregistrement","tbl.records":"enregistrements","tbl.loading":"Chargement…","tbl.failed":"Échec du chargement.","tbl.showing":"Affichage de {a} à {b} sur {n}",
"toast.saved":"Enregistré","toast.deleted":"Supprimé","toast.created":"Créé","toast.copied":"Copié dans le presse-papiers","toast.nameReq":"Le nom est obligatoire","toast.exported":"Exporté",
"modal.confirm":"Veuillez confirmer",
"empty.endpoints":"Aucun endpoint configuré.","empty.mcp":"Aucun serveur MCP configuré.","empty.prompts":"Aucun profil de prompt.","empty.subagents":"Aucun sous-agent défini.","empty.hooks":"Aucun hook d’événement configuré.","empty.commands":"Aucune commande personnalisée configurée.","empty.keybindings":"Aucun raccourci personnalisé. Les valeurs par défaut s’appliquent.","empty.skills":"Aucune compétence trouvée dans le répertoire.","empty.sessions":"Aucune session enregistrée.",
"home.default":"Endpoint par défaut","home.defaultHint":"Le modèle utilisé quand aucun n’est précisé.","home.env":"Environnement","home.envHint":"Ce serveur et sa configuration active.","home.recent":"Sessions récentes","home.quick":"Actions rapides","home.version":"Version","home.uptime":"Disponibilité","home.activePrompt":"Prompt actif","home.auth":"Authentification","home.configDir":"Répertoire de configuration","home.authOn":"requise (jeton bearer)","home.authOff":"désactivée","home.noDefault":"Aucun endpoint par défaut défini.","home.manageEp":"Gérer les endpoints","home.msg":"msg",
"kpi.endpoints":"Endpoints","kpi.mcp":"Serveurs MCP","kpi.prompts":"Prompts","kpi.subagents":"Sous-agents","kpi.skills":"Compétences","kpi.hookscmds":"Hooks et commandes","kpi.keybindings":"Raccourcis clavier","kpi.sessions":"Sessions","kpi.totalMsg":"Total des messages",
"quick.newchat":"Nouveau chat","quick.addep":"Ajouter un endpoint","quick.sessions":"Sessions","quick.settings":"Paramètres",
"ext.title":"Services externes","ext.hint":"Outils d’observabilité de docker/compose.yaml. Les identifiants sont des valeurs par défaut de développement local : changez-les avant de partager la pile.","ext.on":"L’export de télémétrie est actif : rapport en tant que {svc} vers {ep}.","ext.off":"L’export de télémétrie est désactivé. Définissez observability.enabled dans settings.json (ou MUX_OBSERVABILITY_ENABLED=true), démarrez docker/compose.yaml et redémarrez mux pour alimenter ces outils.","ext.open":"Ouvrir","ext.noauth":"sans connexion","ext.grafana":"Tableaux de bord (dossier Mux)","ext.prometheus":"Métriques et règles d’alerte","ext.tempo":"API des traces","ext.loki":"API des journaux","ext.scrape":"Point de collecte Prometheus de ce processus",
"chat.endpoint":"Endpoint","chat.disclaimer":"mux utilise le modèle spécifié. Vérifiez les résultats importants.","chat.empty":"Choisissez un endpoint et commencez à discuter avec votre modèle.",
"col.category":"Catégorie","act.setcategory":"Définir la catégorie…","sk.allcategories":"Toutes les catégories","sk.categoryhelp":"Choisissez une catégorie ou saisissez la vôtre (kebab-case). Laissez vide pour utiliser la catégorie de SKILL.md.","toast.categorySaved":"Catégorie mise à jour.","col.name":"Nom","col.adapter":"Adaptateur","col.model":"Modèle","col.auth":"Auth","col.transport":"Transport","col.target":"Cible","col.systemPrompt":"Prompt système","col.description":"Description","col.tools":"Outils","col.event":"Événement","col.command":"Commande","col.blocking":"Bloquant","col.commandId":"ID de commande","col.chord":"Combinaison","col.cmds":"Cmds","col.state":"État","col.title":"Titre","col.updated":"Mis à jour",
"tag.default":"par défaut","tag.active":"actif","tag.enabled":"activé","tag.disabled":"désactivé","tag.invalid":"non valide","tag.yes":"oui","tag.no":"non",
"set.agent":"Agent","set.context":"Contexte","set.features":"Fonctionnalités","set.rest":"Serveur REST","set.restReq":"redémarrage requis",
"us.range":"Période","us.r.hour":"Heure","us.r.day":"Jour","us.r.week":"Semaine","us.r.month":"Mois","us.r.quarter":"Trimestre","us.r.year":"Année","us.r.all":"Tout","us.r.hour.tip":"Dernière heure","us.r.day.tip":"Dernières 24 heures","us.r.week.tip":"7 derniers jours","us.r.month.tip":"30 derniers jours","us.r.quarter.tip":"13 dernières semaines","us.r.year.tip":"52 dernières semaines","us.r.all.tip":"Tout l'historique","us.t.calls":"Appels","us.t.tokens":"Jetons","us.t.split":"Jetons par {dim}","us.t.cost":"Coût","us.t.latency":"Latence","us.t.ttft":"TTFT","us.t.stream":"Streaming","us.t.throughput":"Débit","us.t.breakdown":"Utilisation par {dim}","us.t.heatmap":"Carte de chaleur","us.dim":"Grouper par","us.dim.tip":"Dimension des graphiques Jetons par et Utilisation par","us.dim.model":"Modèle","us.dim.endpoint":"Endpoint","us.dim.provider":"Fournisseur","us.dim.callkind":"Type d'appel","us.other":"Autres","us.s.succeeded":"Réussis","us.s.failed":"Échoués","us.s.prompt":"Prompt","us.s.cached":"En cache","us.s.output":"Sortie","us.s.cost":"Coût","us.errorRate":"Taux d'erreur","us.total":"Total","us.calls":"Appels","us.failures":"Causes d'échec","us.hm.none":"Aucune utilisation","us.hm.less":"Moins","us.hm.more":"Plus","us.hm.quartile":"teintes par quartile","us.hm.axes":"Colonnes : {cols} · Lignes : {rows}","us.hm.x.5m":"5 minutes (début)","us.hm.x.1h":"heure de la journée","us.hm.x.1d":"jour","us.hm.x.halfday":"jour de la semaine (matin, après-midi)","us.hm.x.1w":"semaine (début)","us.hm.x.month":"semaine (par mois)","us.hm.x.period":"période (début)","us.hm.y.minute":"minutes depuis le début de la colonne","us.hm.y.minuteofhour":"minute de l'heure","us.hm.y.hours":"heures depuis le début de la colonne","us.hm.y.clock":"heure de la journée","us.hm.y.weekday":"jour de la semaine","us.hm.y.week":"semaine (début)","us.hm.y.weeks":"semaines depuis le début de la colonne","us.hm.hint":"Cliquez sur une case pour lister ses appels ci-dessous.","us.noFailures":"Aucun échec sur cette période.","us.empty":"Aucune utilisation sur cette période.","us.bd.line":"{tok} jetons · {cost} · {calls} appels","us.drill":"Appels {range}","us.drill.clear":"Retirer le filtre de tranche","us.drill.hint":"Cliquez sur une colonne pour lister ses appels ci-dessous.","us.chart.aria":"{chart} : Gauche et Droite pour choisir une colonne, Entrée pour lister ses appels.","us.t.by":"{metric} par {dim}","us.metric":"Mesure","us.metric.tip":"Ce que mesurent les graphiques par dimension : jetons, appels ou coût","us.m.tokens":"Jetons","us.m.calls":"Appels","us.m.cost":"Coût","us.mode.tip":"Barres empilées ou une ligne par série","us.mode.bars":"Barres","us.mode.lines":"Lignes","us.exp.csv":"Exporter en CSV","us.exp.csv.tip":"Télécharger les données de ce graphique au format CSV","us.exp.png":"Enregistrer en PNG","us.exp.png.tip":"Télécharger ce graphique en image PNG","us.exp.none":"Ce graphique n'a aucune donnée à exporter.","us.exp.saved":"{file} téléchargé",
"lang.label":"Langue"
},
it:{
"cloud.remoteApprovalShort":"Approvazione remota degli strumenti","cloud.remoteApprovalHint":"Se disattivata, le esecuzioni avviate da Mux Cloud rifiutano gli strumenti che modificano file o eseguono comandi.",
"cloud.state.unavailable":"Non disponibile","cloud.state.not_signed_in":"Accesso non effettuato","cloud.state.off":"Disattivato","cloud.state.connecting":"Connessione in corso","cloud.state.connected":"Connesso","cloud.state.reconnecting":"Riconnessione in corso","cloud.state.signed_out":"Disconnesso","cloud.state.removed":"Rimossa","cloud.reason.not_signed_in":"Questa macchina non ha effettuato l'accesso a Mux Cloud.","cloud.reason.turned_off":"La connessione a Mux Cloud è disattivata su questa macchina.","cloud.reason.agent_not_running":"L'agente mux non è in esecuzione. La connessione si avvia quando viene eseguito.","cloud.reason.another_process":"Un altro processo mux su questa macchina gestisce la connessione a Mux Cloud.","cloud.reason.clock_skew":"L'orologio di questa macchina è sfasato di oltre 2 minuti. Correggi l'ora e mux si riconnetterà.","cloud.reason.credential_rejected":"Mux Cloud non accetta più l'accesso di questa macchina. Accedi di nuovo.","cloud.reason.removed":"Questa macchina è stata rimossa da Mux Cloud. Accedi di nuovo per ricollegarla.","cloud.reason.upgrade_required":"Mux Cloud richiede una versione più recente di mux. Aggiorna mux, poi riconnettiti.","cloud.reason.unreachable":"Mux Cloud non è raggiungibile. mux continua a riprovare.","cloud.reason.connection_dropped":"La connessione a Mux Cloud si è interrotta. mux continua a riprovare.","cloud.reason.heartbeat_timeout":"La connessione a Mux Cloud ha smesso di rispondere. mux continua a riprovare.","cloud.reason.replaced":"Un'altra connessione di questa macchina ha sostituito questa.","cloud.reason.server_restarting":"Mux Cloud si sta riavviando. mux si riconnetterà quando tornerà disponibile.","cloud.reason.rate_limited":"Troppi tentativi non riusciti. mux attende prima di riprovare.","cloud.reason.handshake_rejected":"Mux Cloud non ha accettato la connessione. mux continua a riprovare.","cloud.reason.not_hosted_here":"Un altro processo mux su questa macchina gestisce la connessione a Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"Usa questa macchina da un browser su un altro computer o dal telefono. Le conversazioni restano su questa macchina; Mux Cloud le inoltra soltanto.","cloud.notice":"Chiunque abbia effettuato l'accesso a questo account Mux Cloud può usare questa macchina da remoto, come se fosse davanti, inclusa l'approvazione di strumenti che modificano file ed eseguono comandi. Per mantenere l'uso remoto in sola lettura per questi strumenti, disattiva l'approvazione remota degli strumenti dopo l'accesso.","cloud.email":"Email","cloud.password":"Password","cloud.server":"Server","cloud.machineName":"Nome della macchina","cloud.signIn":"Accedi","cloud.signingIn":"Accesso in corso…","cloud.signOut":"Esci","cloud.statusLbl":"Stato","cloud.account":"Account","cloud.machine":"Macchina","cloud.remoteApproval":"Consenti agli utenti remoti di approvare strumenti su questa macchina","cloud.open":"Apri Mux Cloud","cloud.failed":"Accesso non riuscito: ","cloud.required":"Inserisci email e password.","cloud.noAccount":"Non hai ancora un account?","cloud.createAccountAt":"Creane uno su {url}",
"chat.folder":"Cartella","chat.folder.ph":"Cartella predefinita","chat.folder.tip":"Scegli una cartella recente o digita il percorso di qualsiasi cartella di questa macchina per una nuova conversazione. Una conversazione aperta mantiene la cartella in cui è iniziata.","chat.autoApprove":"Approva auto.","chat.autoApprove.tip":"Esegue senza chiedere approvazione gli strumenti che modificano file o eseguono comandi. Salvato in questo browser.","chat.autoApprove.on":"L'approvazione automatica è attiva: gli strumenti vengono eseguiti senza chiedere.","chat.autoApprove.offRemote":"Non disponibile: il proprietario di questa macchina non consente di approvare strumenti tramite Mux Cloud.","chat.autoApprove.offReadOnly":"Non disponibile: questo server mux rifiuta gli strumenti che modificano file o eseguono comandi.",
"pal.title":"Tavolozza di colori","pal.system":"Sistema (segui il SO)","pal.custom":"personalizzata","pal.new":"Nuova tavolozza…","pal.edit":"Modifica tavolozza","pal.delete":"Elimina tavolozza","pal.deleteConfirm":"Eliminare la tavolozza “{name}”?","pal.saved":"Tavolozza salvata","pal.hint":"Le tavolozze e la scelta attiva sono condivise con l'interfaccia da terminale, l'app desktop e VS Code.","pal.id":"Id","pal.idTip":"Minuscole in kebab-case, ad esempio my-palette.","pal.name":"Nome","pal.dark":"Tavolozza scura","pal.base":"Tavolozza di base","pal.baseTip":"Fornisce i colori lasciati vuoti.","pal.colors":"Colori (hex)","ep.import":"Importa modelli…","ep.importTitle":"Importa modelli da {name}","ep.importHint":"Ogni modello scelto diventa un endpoint con le impostazioni e le credenziali di questo.","ep.importBtn":"Importa","ep.importNone":"Nessun nuovo modello trovato.","ep.importFailed":"Il backend non ha elencato i suoi modelli.","ep.importAdded":"Aggiunti {n} endpoint.","ep.importQuerying":"Richiesta dei modelli a {name}…",
"nav.home":"Home","nav.chat":"Chat","nav.endpoints":"Endpoint","nav.mcp":"Server MCP","nav.prompts":"Prompt","nav.subagents":"Subagent","nav.hooks":"Hook","nav.commands":"Comandi","nav.keybindings":"Scorciatoie da tastiera","nav.skills":"Competenze","nav.sessions":"Sessioni","nav.settings":"Impostazioni",
"grp.config":"Configurazione","grp.system":"Sistema",
"vt.mcp":"Server MCP","vt.hooks":"Hook di eventi","vt.commands":"Comandi personalizzati",
"act.validate":"Convalida","mcp.val.running":"Connessione…","mcp.val.connected":"Connesso","mcp.val.failed":"Non riuscito","mcp.val.tools":"Strumenti","mcp.val.copy":"Copia dettagli","act.reload":"Ricarica","act.save":"Salva","act.cancel":"Annulla","act.close":"Chiudi","act.delete":"Elimina","act.edit":"Modifica","act.duplicate":"Duplica","act.viewjson":"Vedi JSON","act.copyjson":"Copia JSON","act.copyskill":"⧉ Copia SKILL.md","act.showPassword":"Mostra password","act.hidePassword":"Nascondi password","act.showKey":"Mostra chiave","act.hideKey":"Nascondi chiave","act.copy":"Copia","act.retry":"Riprova","act.view":"Vedi","act.enable":"Abilita","act.disable":"Disabilita","act.confirm":"Conferma","act.savesettings":"Salva impostazioni","act.allsessions":"Tutte le sessioni",
"add.endpoint":"Aggiungi endpoint","add.server":"Aggiungi server","add.profile":"Aggiungi profilo","add.subagent":"Aggiungi subagent","add.hook":"Aggiungi hook","add.command":"Aggiungi comando","add.binding":"Aggiungi scorciatoia","add.skill":"Aggiungi competenza","act.packs":"Pacchetti di competenze","pack.none":"Questa versione non include pacchetti di competenze.","pack.install":"Installa","pack.remove":"Rimuovi","pack.installAll":"Installa tutto","pack.removeAll":"Rimuovi installate","pack.installed":"Installate","pack.removed":"Rimosse","pack.skipped":"saltate","act.newchat":"Nuova chat",
"tbl.rows":"Righe","tbl.columns":"Colonne","tbl.filter":"Filtra…","tbl.norows":"Nessuna riga corrisponde ai filtri.","tbl.record":"record","tbl.records":"record","tbl.loading":"Caricamento…","tbl.failed":"Caricamento non riuscito.","tbl.showing":"Visualizzati {a}–{b} di {n}",
"toast.saved":"Salvato","toast.deleted":"Eliminato","toast.created":"Creato","toast.copied":"Copiato negli appunti","toast.nameReq":"Il nome è obbligatorio","toast.exported":"Esportato",
"modal.confirm":"Conferma",
"empty.endpoints":"Nessun endpoint configurato.","empty.mcp":"Nessun server MCP configurato.","empty.prompts":"Nessun profilo di prompt.","empty.subagents":"Nessun subagent definito.","empty.hooks":"Nessun hook di evento configurato.","empty.commands":"Nessun comando personalizzato configurato.","empty.keybindings":"Nessuna scorciatoia personalizzata. Valgono i valori predefiniti.","empty.skills":"Nessuna competenza trovata nella cartella.","empty.sessions":"Nessuna sessione salvata.",
"home.default":"Endpoint predefinito","home.defaultHint":"Il modello usato quando non ne viene specificato uno.","home.env":"Ambiente","home.envHint":"Questo server e la sua configurazione attiva.","home.recent":"Sessioni recenti","home.quick":"Azioni rapide","home.version":"Versione","home.uptime":"Tempo di attività","home.activePrompt":"Prompt attivo","home.auth":"Autenticazione","home.configDir":"Cartella di configurazione","home.authOn":"richiesta (token bearer)","home.authOff":"disabilitata","home.noDefault":"Nessun endpoint predefinito impostato.","home.manageEp":"Gestisci endpoint","home.msg":"msg",
"kpi.endpoints":"Endpoint","kpi.mcp":"Server MCP","kpi.prompts":"Prompt","kpi.subagents":"Subagent","kpi.skills":"Competenze","kpi.hookscmds":"Hook e comandi","kpi.keybindings":"Scorciatoie","kpi.sessions":"Sessioni","kpi.totalMsg":"Messaggi totali",
"quick.newchat":"Nuova chat","quick.addep":"Aggiungi endpoint","quick.sessions":"Sessioni","quick.settings":"Impostazioni",
"ext.title":"Servizi esterni","ext.hint":"Strumenti di osservabilità di docker/compose.yaml. Le credenziali sono valori predefiniti di sviluppo locale: cambiale prima di condividere lo stack.","ext.on":"L’esportazione della telemetria è attiva: segnalazione come {svc} verso {ep}.","ext.off":"L’esportazione della telemetria è disattivata. Imposta observability.enabled in settings.json (o MUX_OBSERVABILITY_ENABLED=true), avvia docker/compose.yaml e riavvia mux per popolare questi strumenti.","ext.open":"Apri","ext.noauth":"nessun accesso","ext.grafana":"Dashboard (cartella Mux)","ext.prometheus":"Metriche e regole di avviso","ext.tempo":"API delle tracce","ext.loki":"API dei log","ext.scrape":"Endpoint Prometheus di questo processo",
"chat.endpoint":"Endpoint","chat.disclaimer":"mux sta usando il modello specificato. Verifica i risultati importanti.","chat.empty":"Scegli un endpoint e inizia a chattare con il tuo modello.",
"col.category":"Categoria","act.setcategory":"Imposta categoria…","sk.allcategories":"Tutte le categorie","sk.categoryhelp":"Scegli una categoria o scrivine una (kebab-case). Lascia vuoto per usare la categoria di SKILL.md.","toast.categorySaved":"Categoria aggiornata.","col.name":"Nome","col.adapter":"Adattatore","col.model":"Modello","col.auth":"Auth","col.transport":"Trasporto","col.target":"Destinazione","col.systemPrompt":"Prompt di sistema","col.description":"Descrizione","col.tools":"Strumenti","col.event":"Evento","col.command":"Comando","col.blocking":"Bloccante","col.commandId":"ID comando","col.chord":"Combinazione","col.cmds":"Cmd","col.state":"Stato","col.title":"Titolo","col.updated":"Aggiornato",
"tag.default":"predefinito","tag.active":"attivo","tag.enabled":"abilitato","tag.disabled":"disabilitato","tag.invalid":"non valido","tag.yes":"sì","tag.no":"no",
"set.agent":"Agente","set.context":"Contesto","set.features":"Funzioni","set.rest":"Server REST","set.restReq":"riavvio richiesto",
"us.range":"Intervallo","us.r.hour":"Ora","us.r.day":"Giorno","us.r.week":"Settimana","us.r.month":"Mese","us.r.quarter":"Trimestre","us.r.year":"Anno","us.r.all":"Tutto","us.r.hour.tip":"Ultima ora","us.r.day.tip":"Ultime 24 ore","us.r.week.tip":"Ultimi 7 giorni","us.r.month.tip":"Ultimi 30 giorni","us.r.quarter.tip":"Ultime 13 settimane","us.r.year.tip":"Ultime 52 settimane","us.r.all.tip":"Tutto lo storico","us.t.calls":"Chiamate","us.t.tokens":"Token","us.t.split":"Token per {dim}","us.t.cost":"Costo","us.t.latency":"Latenza","us.t.ttft":"TTFT","us.t.stream":"Streaming","us.t.throughput":"Velocità","us.t.breakdown":"Utilizzo per {dim}","us.t.heatmap":"Mappa di calore","us.dim":"Raggruppa per","us.dim.tip":"Dimensione dei grafici Token per e Utilizzo per","us.dim.model":"Modello","us.dim.endpoint":"Endpoint","us.dim.provider":"Fornitore","us.dim.callkind":"Tipo di chiamata","us.other":"Altro","us.s.succeeded":"Riuscite","us.s.failed":"Non riuscite","us.s.prompt":"Prompt","us.s.cached":"In cache","us.s.output":"Output","us.s.cost":"Costo","us.errorRate":"Tasso di errore","us.total":"Totale","us.calls":"Chiamate","us.failures":"Cause di errore","us.hm.none":"Nessun utilizzo","us.hm.less":"Meno","us.hm.more":"Più","us.hm.quartile":"tonalità per quartile","us.hm.axes":"Colonne: {cols} · Righe: {rows}","us.hm.x.5m":"5 minuti (inizio)","us.hm.x.1h":"ora del giorno","us.hm.x.1d":"giorno","us.hm.x.halfday":"giorno della settimana (mattina, pomeriggio)","us.hm.x.1w":"settimana (inizio)","us.hm.x.month":"settimana (per mese)","us.hm.x.period":"periodo (inizio)","us.hm.y.minute":"minuti dall'inizio della colonna","us.hm.y.minuteofhour":"minuto dell'ora","us.hm.y.hours":"ore dall'inizio della colonna","us.hm.y.clock":"ora del giorno","us.hm.y.weekday":"giorno della settimana","us.hm.y.week":"settimana (inizio)","us.hm.y.weeks":"settimane dall'inizio della colonna","us.hm.hint":"Fai clic su una cella per elencarne le chiamate qui sotto.","us.noFailures":"Nessun errore in questo intervallo.","us.empty":"Nessun utilizzo in questo intervallo.","us.bd.line":"{tok} token · {cost} · {calls} chiamate","us.drill":"Chiamate {range}","us.drill.clear":"Rimuovi il filtro dell'intervallo","us.drill.hint":"Fai clic su una colonna per elencarne le chiamate qui sotto.","us.chart.aria":"{chart}: usa Sinistra e Destra per scegliere una colonna e Invio per elencarne le chiamate.","us.t.by":"{metric} per {dim}","us.metric":"Metrica","us.metric.tip":"Cosa misurano i grafici per dimensione: token, chiamate o costo","us.m.tokens":"Token","us.m.calls":"Chiamate","us.m.cost":"Costo","us.mode.tip":"Barre impilate o una linea per serie","us.mode.bars":"Barre","us.mode.lines":"Linee","us.exp.csv":"Esporta CSV","us.exp.csv.tip":"Scarica i dati di questo grafico come file CSV","us.exp.png":"Salva PNG","us.exp.png.tip":"Scarica questo grafico come immagine PNG","us.exp.none":"Questo grafico non ha dati da esportare.","us.exp.saved":"Scaricato {file}",
"lang.label":"Lingua"
},
de:{
"cloud.remoteApprovalShort":"Fernfreigabe von Werkzeugen","cloud.remoteApprovalHint":"Wenn aus, lehnen über Mux Cloud gestartete Läufe Werkzeuge ab, die Dateien bearbeiten oder Befehle ausführen.",
"cloud.state.unavailable":"Nicht verfügbar","cloud.state.not_signed_in":"Nicht angemeldet","cloud.state.off":"Aus","cloud.state.connecting":"Verbindung wird hergestellt","cloud.state.connected":"Verbunden","cloud.state.reconnecting":"Verbindung wird wiederhergestellt","cloud.state.signed_out":"Abgemeldet","cloud.state.removed":"Entfernt","cloud.reason.not_signed_in":"Dieser Rechner ist nicht bei Mux Cloud angemeldet.","cloud.reason.turned_off":"Die Mux-Cloud-Verbindung ist auf diesem Rechner ausgeschaltet.","cloud.reason.agent_not_running":"Der mux-Agent läuft nicht. Die Verbindung startet, sobald er läuft.","cloud.reason.another_process":"Ein anderer mux-Prozess auf diesem Rechner hält die Mux-Cloud-Verbindung.","cloud.reason.clock_skew":"Die Uhr dieses Rechners weicht um mehr als 2 Minuten ab. Stellen Sie die Uhr richtig, dann verbindet sich mux erneut.","cloud.reason.credential_rejected":"Mux Cloud akzeptiert die Anmeldung dieses Rechners nicht mehr. Melden Sie sich erneut an.","cloud.reason.removed":"Dieser Rechner wurde aus Mux Cloud entfernt. Melden Sie sich erneut an, um ihn wieder zu verbinden.","cloud.reason.upgrade_required":"Mux Cloud benötigt eine neuere mux-Version. Aktualisieren Sie mux und verbinden Sie sich dann erneut.","cloud.reason.unreachable":"Mux Cloud ist nicht erreichbar. mux versucht es weiter.","cloud.reason.connection_dropped":"Die Verbindung zu Mux Cloud wurde unterbrochen. mux versucht es weiter.","cloud.reason.heartbeat_timeout":"Die Verbindung zu Mux Cloud reagiert nicht mehr. mux versucht es weiter.","cloud.reason.replaced":"Eine andere Verbindung dieses Rechners hat diese ersetzt.","cloud.reason.server_restarting":"Mux Cloud wird neu gestartet. mux verbindet sich erneut, sobald es wieder da ist.","cloud.reason.rate_limited":"Zu viele fehlgeschlagene Versuche. mux wartet, bevor es es erneut versucht.","cloud.reason.handshake_rejected":"Mux Cloud hat die Verbindung nicht angenommen. mux versucht es weiter.","cloud.reason.not_hosted_here":"Ein anderer mux-Prozess auf diesem Rechner hält die Mux-Cloud-Verbindung.","cloud.title":"Mux Cloud","cloud.desc":"Nutzen Sie diesen Rechner im Browser auf einem anderen Computer oder vom Smartphone aus. Unterhaltungen bleiben auf diesem Rechner; Mux Cloud leitet sie nur weiter.","cloud.notice":"Wer bei diesem Mux-Cloud-Konto angemeldet ist, kann diesen Rechner aus der Ferne nutzen, als säße er davor, einschließlich der Freigabe von Werkzeugen, die Dateien bearbeiten und Befehle ausführen. Damit die Fernnutzung für diese Werkzeuge nur lesend bleibt, schalten Sie nach der Anmeldung die Fernfreigabe von Werkzeugen aus.","cloud.email":"E-Mail","cloud.password":"Passwort","cloud.server":"Server","cloud.machineName":"Rechnername","cloud.signIn":"Anmelden","cloud.signingIn":"Anmeldung läuft…","cloud.signOut":"Abmelden","cloud.statusLbl":"Status","cloud.account":"Konto","cloud.machine":"Rechner","cloud.remoteApproval":"Entfernten Benutzern erlauben, Werkzeuge auf diesem Rechner freizugeben","cloud.open":"Mux Cloud öffnen","cloud.failed":"Anmeldung fehlgeschlagen: ","cloud.required":"Geben Sie E-Mail-Adresse und Passwort ein.","cloud.noAccount":"Noch kein Konto?","cloud.createAccountAt":"Erstellen Sie eines unter {url}",
"chat.folder":"Ordner","chat.folder.ph":"Standardordner","chat.folder.tip":"Wählen Sie einen zuletzt verwendeten Ordner oder geben Sie einen beliebigen Ordnerpfad auf diesem Rechner für eine neue Unterhaltung ein. Eine geöffnete Unterhaltung behält ihren Startordner.","chat.autoApprove":"Auto-Freigabe","chat.autoApprove.tip":"Führt Werkzeuge, die Dateien bearbeiten oder Befehle ausführen, ohne Rückfrage aus. Wird in diesem Browser gespeichert.","chat.autoApprove.on":"Automatische Freigabe ist an: Werkzeuge laufen ohne Rückfrage.","chat.autoApprove.offRemote":"Nicht verfügbar: Der Besitzer dieses Rechners erlaubt keine Freigabe von Werkzeugen über Mux Cloud.","chat.autoApprove.offReadOnly":"Nicht verfügbar: Dieser mux-Server lehnt Werkzeuge ab, die Dateien bearbeiten oder Befehle ausführen.",
"pal.title":"Farbpalette","pal.system":"System (dem OS folgen)","pal.custom":"eigene","pal.new":"Neue Palette…","pal.edit":"Palette bearbeiten","pal.delete":"Palette löschen","pal.deleteConfirm":"Palette „{name}“ löschen?","pal.saved":"Palette gespeichert","pal.hint":"Paletten und die aktive Auswahl werden mit der Terminal-Oberfläche, der Desktop-App und VS Code geteilt.","pal.id":"ID","pal.idTip":"Kleinbuchstaben in Kebab-Case, z. B. my-palette.","pal.name":"Name","pal.dark":"Dunkle Palette","pal.base":"Basispalette","pal.baseTip":"Liefert leer gelassene Farben.","pal.colors":"Farben (Hex)","ep.import":"Modelle importieren…","ep.importTitle":"Modelle von {name} importieren","ep.importHint":"Jedes gewählte Modell wird ein eigener Endpunkt mit den Einstellungen und Zugangsdaten dieses Endpunkts.","ep.importBtn":"Importieren","ep.importNone":"Keine neuen Modelle gefunden.","ep.importFailed":"Das Backend hat seine Modelle nicht aufgelistet.","ep.importAdded":"{n} Endpunkt(e) hinzugefügt.","ep.importQuerying":"Frage Modelle von {name} ab…",
"nav.home":"Start","nav.chat":"Chat","nav.endpoints":"Endpunkte","nav.mcp":"MCP-Server","nav.prompts":"Prompts","nav.subagents":"Subagenten","nav.hooks":"Hooks","nav.commands":"Befehle","nav.keybindings":"Tastenkürzel","nav.skills":"Fähigkeiten","nav.sessions":"Sitzungen","nav.settings":"Einstellungen",
"grp.config":"Konfiguration","grp.system":"System",
"vt.mcp":"MCP-Server","vt.hooks":"Ereignis-Hooks","vt.commands":"Benutzerdefinierte Befehle",
"act.validate":"Prüfen","mcp.val.running":"Verbinde…","mcp.val.connected":"Verbunden","mcp.val.failed":"Fehlgeschlagen","mcp.val.tools":"Werkzeuge","mcp.val.copy":"Details kopieren","act.reload":"Neu laden","act.save":"Speichern","act.cancel":"Abbrechen","act.close":"Schließen","act.delete":"Löschen","act.edit":"Bearbeiten","act.duplicate":"Duplizieren","act.viewjson":"JSON anzeigen","act.copyjson":"JSON kopieren","act.copyskill":"⧉ SKILL.md kopieren","act.showPassword":"Passwort anzeigen","act.hidePassword":"Passwort verbergen","act.showKey":"Schlüssel anzeigen","act.hideKey":"Schlüssel verbergen","act.copy":"Kopieren","act.retry":"Wiederholen","act.view":"Ansehen","act.enable":"Aktivieren","act.disable":"Deaktivieren","act.confirm":"Bestätigen","act.savesettings":"Einstellungen speichern","act.allsessions":"Alle Sitzungen",
"add.endpoint":"Endpunkt hinzufügen","add.server":"Server hinzufügen","add.profile":"Profil hinzufügen","add.subagent":"Subagent hinzufügen","add.hook":"Hook hinzufügen","add.command":"Befehl hinzufügen","add.binding":"Tastenkürzel hinzufügen","add.skill":"Fähigkeit hinzufügen","act.packs":"Fähigkeitspakete","pack.none":"Diese Version enthält keine Fähigkeitspakete.","pack.install":"Installieren","pack.remove":"Entfernen","pack.installAll":"Alle installieren","pack.removeAll":"Installierte entfernen","pack.installed":"Installiert","pack.removed":"Entfernt","pack.skipped":"übersprungen","act.newchat":"Neuer Chat",
"tbl.rows":"Zeilen","tbl.columns":"Spalten","tbl.filter":"Filtern…","tbl.norows":"Keine Zeile entspricht den Filtern.","tbl.record":"Eintrag","tbl.records":"Einträge","tbl.loading":"Wird geladen…","tbl.failed":"Laden fehlgeschlagen.","tbl.showing":"{a}–{b} von {n}",
"toast.saved":"Gespeichert","toast.deleted":"Gelöscht","toast.created":"Erstellt","toast.copied":"In die Zwischenablage kopiert","toast.nameReq":"Name ist erforderlich","toast.exported":"Exportiert",
"modal.confirm":"Bitte bestätigen",
"empty.endpoints":"Noch keine Endpunkte konfiguriert.","empty.mcp":"Noch keine MCP-Server konfiguriert.","empty.prompts":"Noch keine Prompt-Profile.","empty.subagents":"Noch keine Subagenten definiert.","empty.hooks":"Keine Ereignis-Hooks konfiguriert.","empty.commands":"Keine benutzerdefinierten Befehle konfiguriert.","empty.keybindings":"Keine eigenen Tastenkürzel. Standardwerte sind aktiv.","empty.skills":"Keine Fähigkeiten im Verzeichnis gefunden.","empty.sessions":"Noch keine gespeicherten Sitzungen.",
"home.default":"Standard-Endpunkt","home.defaultHint":"Das Modell, das verwendet wird, wenn keines angegeben ist.","home.env":"Umgebung","home.envHint":"Dieser Server und seine aktive Konfiguration.","home.recent":"Letzte Sitzungen","home.quick":"Schnellaktionen","home.version":"Version","home.uptime":"Laufzeit","home.activePrompt":"Aktiver Prompt","home.auth":"Authentifizierung","home.configDir":"Konfigurationsverzeichnis","home.authOn":"erforderlich (Bearer-Token)","home.authOff":"deaktiviert","home.noDefault":"Kein Standard-Endpunkt festgelegt.","home.manageEp":"Endpunkte verwalten","home.msg":"Nachr.",
"kpi.endpoints":"Endpunkte","kpi.mcp":"MCP-Server","kpi.prompts":"Prompts","kpi.subagents":"Subagenten","kpi.skills":"Fähigkeiten","kpi.hookscmds":"Hooks & Befehle","kpi.keybindings":"Tastenkürzel","kpi.sessions":"Sitzungen","kpi.totalMsg":"Nachrichten gesamt",
"quick.newchat":"Neuer Chat","quick.addep":"Endpunkt hinzufügen","quick.sessions":"Sitzungen","quick.settings":"Einstellungen",
"ext.title":"Externe Dienste","ext.hint":"Observability-Werkzeuge aus docker/compose.yaml. Die Zugangsdaten sind lokale Entwicklungs-Standardwerte: Ändern Sie sie, bevor Sie den Stack teilen.","ext.on":"Telemetrie-Export ist aktiv: meldet als {svc} an {ep}.","ext.off":"Telemetrie-Export ist aus. Setzen Sie observability.enabled in settings.json (oder MUX_OBSERVABILITY_ENABLED=true), starten Sie docker/compose.yaml und starten Sie mux neu, um diese Werkzeuge zu befüllen.","ext.open":"Öffnen","ext.noauth":"keine Anmeldung","ext.grafana":"Dashboards (Ordner Mux)","ext.prometheus":"Metriken und Alarmregeln","ext.tempo":"Traces-API","ext.loki":"Logs-API","ext.scrape":"Prometheus-Endpunkt dieses Prozesses",
"chat.endpoint":"Endpunkt","chat.disclaimer":"mux verwendet das angegebene Modell. Überprüfen Sie wichtige Ergebnisse.","chat.empty":"Wählen Sie einen Endpunkt und beginnen Sie den Chat mit Ihrem Modell.",
"col.category":"Kategorie","act.setcategory":"Kategorie festlegen…","sk.allcategories":"Alle Kategorien","sk.categoryhelp":"Wähle eine Kategorie oder gib eine eigene ein (kebab-case). Leer lassen, um die Kategorie aus SKILL.md zu verwenden.","toast.categorySaved":"Kategorie aktualisiert.","col.name":"Name","col.adapter":"Adapter","col.model":"Modell","col.auth":"Auth","col.transport":"Transport","col.target":"Ziel","col.systemPrompt":"System-Prompt","col.description":"Beschreibung","col.tools":"Werkzeuge","col.event":"Ereignis","col.command":"Befehl","col.blocking":"Blockierend","col.commandId":"Befehls-ID","col.chord":"Tastenkombi","col.cmds":"Befehle","col.state":"Status","col.title":"Titel","col.updated":"Aktualisiert",
"tag.default":"Standard","tag.active":"aktiv","tag.enabled":"aktiviert","tag.disabled":"deaktiviert","tag.invalid":"ungültig","tag.yes":"ja","tag.no":"nein",
"set.agent":"Agent","set.context":"Kontext","set.features":"Funktionen","set.rest":"REST-Server","set.restReq":"Neustart erforderlich",
"us.range":"Zeitraum","us.r.hour":"Stunde","us.r.day":"Tag","us.r.week":"Woche","us.r.month":"Monat","us.r.quarter":"Quartal","us.r.year":"Jahr","us.r.all":"Alle","us.r.hour.tip":"Letzte Stunde","us.r.day.tip":"Letzte 24 Stunden","us.r.week.tip":"Letzte 7 Tage","us.r.month.tip":"Letzte 30 Tage","us.r.quarter.tip":"Letzte 13 Wochen","us.r.year.tip":"Letzte 52 Wochen","us.r.all.tip":"Alles Aufgezeichnete","us.t.calls":"Aufrufe","us.t.tokens":"Tokens","us.t.split":"Tokens nach {dim}","us.t.cost":"Kosten","us.t.latency":"Latenz","us.t.ttft":"TTFT","us.t.stream":"Streaming","us.t.throughput":"Durchsatz","us.t.breakdown":"Nutzung nach {dim}","us.t.heatmap":"Heatmap","us.dim":"Gruppieren nach","us.dim.tip":"Dimension für die Diagramme Tokens nach und Nutzung nach","us.dim.model":"Modell","us.dim.endpoint":"Endpunkt","us.dim.provider":"Anbieter","us.dim.callkind":"Aufrufart","us.other":"Sonstige","us.s.succeeded":"Erfolgreich","us.s.failed":"Fehlgeschlagen","us.s.prompt":"Prompt","us.s.cached":"Zwischengespeichert","us.s.output":"Ausgabe","us.s.cost":"Kosten","us.errorRate":"Fehlerquote","us.total":"Gesamt","us.calls":"Aufrufe","us.failures":"Fehlerursachen","us.hm.none":"Keine Nutzung","us.hm.less":"Weniger","us.hm.more":"Mehr","us.hm.quartile":"Abstufung nach Quartil","us.hm.axes":"Spalten: {cols} · Zeilen: {rows}","us.hm.x.5m":"5 Minuten (Beginn)","us.hm.x.1h":"Stunde des Tages","us.hm.x.1d":"Tag","us.hm.x.halfday":"Wochentag (vormittags, nachmittags)","us.hm.x.1w":"Woche (Beginn)","us.hm.x.month":"Woche (nach Monat)","us.hm.x.period":"Zeitraum (Beginn)","us.hm.y.minute":"Minuten ab Spaltenbeginn","us.hm.y.minuteofhour":"Minute der Stunde","us.hm.y.hours":"Stunden ab Spaltenbeginn","us.hm.y.clock":"Uhrzeit","us.hm.y.weekday":"Wochentag","us.hm.y.week":"Woche (Beginn)","us.hm.y.weeks":"Wochen ab Spaltenbeginn","us.hm.hint":"Klicken Sie auf eine Zelle, um ihre Aufrufe unten aufzulisten.","us.noFailures":"Keine Fehler in diesem Zeitraum.","us.empty":"Keine Nutzung in diesem Zeitraum.","us.bd.line":"{tok} Tokens · {cost} · {calls} Aufrufe","us.drill":"Aufrufe {range}","us.drill.clear":"Intervallfilter entfernen","us.drill.hint":"Klicken Sie auf eine Spalte, um ihre Aufrufe unten aufzulisten.","us.chart.aria":"{chart}: Mit Links und Rechts eine Spalte wählen, mit Eingabe ihre Aufrufe auflisten.","us.t.by":"{metric} nach {dim}","us.metric":"Kennzahl","us.metric.tip":"Was die Diagramme nach Dimension messen: Tokens, Aufrufe oder Kosten","us.m.tokens":"Tokens","us.m.calls":"Aufrufe","us.m.cost":"Kosten","us.mode.tip":"Gestapelte Balken oder eine Linie pro Reihe","us.mode.bars":"Balken","us.mode.lines":"Linien","us.exp.csv":"CSV exportieren","us.exp.csv.tip":"Die Daten dieses Diagramms als CSV-Datei herunterladen","us.exp.png":"PNG speichern","us.exp.png.tip":"Dieses Diagramm als PNG-Bild herunterladen","us.exp.none":"Dieses Diagramm hat keine Daten zum Exportieren.","us.exp.saved":"{file} heruntergeladen",
"lang.label":"Sprache"
},
zh:{
"cloud.remoteApprovalShort":"远程工具批准","cloud.remoteApprovalHint":"关闭后，通过 Mux Cloud 启动的运行会拒绝编辑文件或运行命令的工具。",
"cloud.state.unavailable":"不可用","cloud.state.not_signed_in":"未登录","cloud.state.off":"已关闭","cloud.state.connecting":"正在连接","cloud.state.connected":"已连接","cloud.state.reconnecting":"正在重新连接","cloud.state.signed_out":"已退出登录","cloud.state.removed":"已移除","cloud.reason.not_signed_in":"此计算机尚未登录 Mux Cloud。","cloud.reason.turned_off":"此计算机上的 Mux Cloud 连接已关闭。","cloud.reason.agent_not_running":"mux 代理未运行。它运行后连接会自动开始。","cloud.reason.another_process":"此计算机上的另一个 mux 进程正在维持 Mux Cloud 连接。","cloud.reason.clock_skew":"此计算机的时钟偏差超过 2 分钟。校正时钟后，mux 会重新连接。","cloud.reason.credential_rejected":"Mux Cloud 不再接受此计算机的登录。请重新登录。","cloud.reason.removed":"此计算机已从 Mux Cloud 中移除。请重新登录以重新连接。","cloud.reason.upgrade_required":"Mux Cloud 需要更新版本的 mux。请升级 mux 后重新连接。","cloud.reason.unreachable":"无法连接 Mux Cloud。mux 会继续尝试。","cloud.reason.connection_dropped":"与 Mux Cloud 的连接已断开。mux 会继续尝试。","cloud.reason.heartbeat_timeout":"与 Mux Cloud 的连接已停止响应。mux 会继续尝试。","cloud.reason.replaced":"此计算机的另一个连接已取代当前连接。","cloud.reason.server_restarting":"Mux Cloud 正在重启。恢复后 mux 会重新连接。","cloud.reason.rate_limited":"失败次数过多。mux 会等待一段时间后再试。","cloud.reason.handshake_rejected":"Mux Cloud 未接受连接。mux 会继续尝试。","cloud.reason.not_hosted_here":"此计算机上的另一个 mux 进程正在维持 Mux Cloud 连接。","cloud.title":"Mux Cloud","cloud.desc":"在另一台计算机的浏览器或手机上使用此计算机。对话保留在此计算机上，Mux Cloud 仅负责转发。","cloud.notice":"任何登录此 Mux Cloud 帐户的人都可以远程使用这台计算机，就像坐在它前面一样，包括批准编辑文件和运行命令的工具。若要让这些工具的远程使用保持只读，请在登录后关闭远程工具批准。","cloud.email":"电子邮件","cloud.password":"密码","cloud.server":"服务器","cloud.machineName":"计算机名称","cloud.signIn":"登录","cloud.signingIn":"正在登录…","cloud.signOut":"退出登录","cloud.statusLbl":"状态","cloud.account":"帐户","cloud.machine":"计算机","cloud.remoteApproval":"允许远程用户在此计算机上批准工具","cloud.open":"打开 Mux Cloud","cloud.failed":"登录失败：","cloud.required":"请输入电子邮件和密码。","cloud.noAccount":"还没有帐户？","cloud.createAccountAt":"在 {url} 创建一个",
"chat.folder":"文件夹","chat.folder.ph":"默认文件夹","chat.folder.tip":"为新对话选择最近使用的文件夹，或输入此计算机上的任意文件夹路径。已打开的对话保留其开始时的文件夹。","chat.autoApprove":"自动批准","chat.autoApprove.tip":"无需确认即可运行会编辑文件或执行命令的工具。保存在此浏览器中。","chat.autoApprove.on":"自动批准已开启：工具会直接运行，不再询问。","chat.autoApprove.offRemote":"不可用：此机器的所有者不允许通过 Mux Cloud 批准工具。","chat.autoApprove.offReadOnly":"不可用：此 mux 服务器拒绝会编辑文件或执行命令的工具。",
"pal.title":"调色板","pal.system":"系统（跟随操作系统）","pal.custom":"自定义","pal.new":"新建调色板…","pal.edit":"编辑调色板","pal.delete":"删除调色板","pal.deleteConfirm":"删除调色板“{name}”？","pal.saved":"调色板已保存","pal.hint":"调色板和当前选择会与终端界面、桌面应用和 VS Code 共享。","pal.id":"ID","pal.idTip":"小写 kebab-case，例如 my-palette。","pal.name":"名称","pal.dark":"深色调色板","pal.base":"基础调色板","pal.baseTip":"为留空的颜色提供取值。","pal.colors":"颜色（十六进制）","ep.import":"导入模型…","ep.importTitle":"从 {name} 导入模型","ep.importHint":"所选的每个模型都会成为一个独立端点，沿用此端点的设置和凭据。","ep.importBtn":"导入","ep.importNone":"未发现新模型。","ep.importFailed":"后端未列出其模型。","ep.importAdded":"已添加 {n} 个端点。","ep.importQuerying":"正在向 {name} 查询模型…",
"nav.home":"主页","nav.chat":"聊天","nav.endpoints":"端点","nav.mcp":"MCP 服务器","nav.prompts":"提示词","nav.subagents":"子代理","nav.hooks":"钩子","nav.commands":"命令","nav.keybindings":"快捷键","nav.skills":"技能","nav.sessions":"会话","nav.settings":"设置",
"grp.config":"配置","grp.system":"系统",
"vt.mcp":"MCP 服务器","vt.hooks":"事件钩子","vt.commands":"自定义命令",
"act.validate":"验证","mcp.val.running":"正在连接…","mcp.val.connected":"已连接","mcp.val.failed":"失败","mcp.val.tools":"工具","mcp.val.copy":"复制详细信息","act.reload":"重新加载","act.save":"保存","act.cancel":"取消","act.close":"关闭","act.delete":"删除","act.edit":"编辑","act.duplicate":"复制","act.viewjson":"查看 JSON","act.copyjson":"复制 JSON","act.copyskill":"⧉ 复制 SKILL.md","act.showPassword":"显示密码","act.hidePassword":"隐藏密码","act.showKey":"显示密钥","act.hideKey":"隐藏密钥","act.copy":"复制","act.retry":"重试","act.view":"查看","act.enable":"启用","act.disable":"停用","act.confirm":"确认","act.savesettings":"保存设置","act.allsessions":"所有会话",
"add.endpoint":"添加端点","add.server":"添加服务器","add.profile":"添加配置","add.subagent":"添加子代理","add.hook":"添加钩子","add.command":"添加命令","add.binding":"添加快捷键","add.skill":"添加技能","act.packs":"技能包","pack.none":"此版本未包含技能包。","pack.install":"安装","pack.remove":"移除","pack.installAll":"全部安装","pack.removeAll":"移除已安装","pack.installed":"已安装","pack.removed":"已移除","pack.skipped":"已跳过","act.newchat":"新建聊天",
"tbl.rows":"行数","tbl.columns":"列","tbl.filter":"筛选…","tbl.norows":"没有符合筛选条件的行。","tbl.record":"条","tbl.records":"条","tbl.loading":"加载中…","tbl.failed":"加载失败。","tbl.showing":"显示第 {a}–{b} 项，共 {n} 项",
"toast.saved":"已保存","toast.deleted":"已删除","toast.created":"已创建","toast.copied":"已复制到剪贴板","toast.nameReq":"名称为必填项","toast.exported":"已导出",
"modal.confirm":"请确认",
"empty.endpoints":"尚未配置端点。","empty.mcp":"尚未配置 MCP 服务器。","empty.prompts":"尚无提示词配置。","empty.subagents":"尚未定义子代理。","empty.hooks":"未配置事件钩子。","empty.commands":"未配置自定义命令。","empty.keybindings":"没有自定义快捷键，正在使用默认设置。","empty.skills":"技能目录中未找到技能。","empty.sessions":"尚无已保存的会话。",
"home.default":"默认端点","home.defaultHint":"未指定端点时使用的模型。","home.env":"环境","home.envHint":"此服务器及其当前配置。","home.recent":"最近会话","home.quick":"快捷操作","home.version":"版本","home.uptime":"运行时间","home.activePrompt":"当前提示词","home.auth":"认证","home.configDir":"配置目录","home.authOn":"需要（Bearer 令牌）","home.authOff":"已禁用","home.noDefault":"未设置默认端点。","home.manageEp":"管理端点","home.msg":"条消息",
"kpi.endpoints":"端点","kpi.mcp":"MCP 服务器","kpi.prompts":"提示词","kpi.subagents":"子代理","kpi.skills":"技能","kpi.hookscmds":"钩子和命令","kpi.keybindings":"快捷键","kpi.sessions":"会话","kpi.totalMsg":"消息总数",
"quick.newchat":"新建聊天","quick.addep":"添加端点","quick.sessions":"会话","quick.settings":"设置",
"ext.title":"外部服务","ext.hint":"来自 docker/compose.yaml 的可观测性工具。凭据为本地开发默认值：共享此栈前请先更改。","ext.on":"遥测导出已开启：以 {svc} 身份上报到 {ep}。","ext.off":"遥测导出已关闭。在 settings.json 中设置 observability.enabled（或 MUX_OBSERVABILITY_ENABLED=true），启动 docker/compose.yaml，然后重启 mux 以填充这些工具。","ext.open":"打开","ext.noauth":"无需登录","ext.grafana":"仪表板（Mux 文件夹）","ext.prometheus":"指标与告警规则","ext.tempo":"链路追踪 API","ext.loki":"日志 API","ext.scrape":"此进程的 Prometheus 端点",
"chat.endpoint":"端点","chat.disclaimer":"mux 正在使用指定的模型。请核实重要结果。","chat.empty":"选择一个端点，开始与您的模型聊天。",
"col.category":"类别","act.setcategory":"设置类别…","sk.allcategories":"所有类别","sk.categoryhelp":"选择一个类别或输入自定义类别（kebab-case）。留空则使用 SKILL.md 中的类别。","toast.categorySaved":"类别已更新。","col.name":"名称","col.adapter":"适配器","col.model":"模型","col.auth":"认证","col.transport":"传输","col.target":"目标","col.systemPrompt":"系统提示词","col.description":"描述","col.tools":"工具","col.event":"事件","col.command":"命令","col.blocking":"阻断","col.commandId":"命令 ID","col.chord":"组合键","col.cmds":"命令数","col.state":"状态","col.title":"标题","col.updated":"更新时间",
"tag.default":"默认","tag.active":"活动","tag.enabled":"已启用","tag.disabled":"已停用","tag.invalid":"无效","tag.yes":"是","tag.no":"否",
"set.agent":"代理","set.context":"上下文","set.features":"功能","set.rest":"REST 服务器","set.restReq":"需要重启",
"us.range":"范围","us.r.hour":"小时","us.r.day":"天","us.r.week":"周","us.r.month":"月","us.r.quarter":"季度","us.r.year":"年","us.r.all":"全部","us.r.hour.tip":"最近一小时","us.r.day.tip":"最近 24 小时","us.r.week.tip":"最近 7 天","us.r.month.tip":"最近 30 天","us.r.quarter.tip":"最近 13 周","us.r.year.tip":"最近 52 周","us.r.all.tip":"全部记录","us.t.calls":"调用","us.t.tokens":"令牌","us.t.split":"按{dim}的令牌","us.t.cost":"成本","us.t.latency":"延迟","us.t.ttft":"TTFT","us.t.stream":"流式传输","us.t.throughput":"吞吐量","us.t.breakdown":"按{dim}的用量","us.t.heatmap":"热力图","us.dim":"分组依据","us.dim.tip":"“按…的令牌”和“按…的用量”图表使用的维度","us.dim.model":"模型","us.dim.endpoint":"端点","us.dim.provider":"提供商","us.dim.callkind":"调用类型","us.other":"其他","us.s.succeeded":"成功","us.s.failed":"失败","us.s.prompt":"提示","us.s.cached":"缓存","us.s.output":"输出","us.s.cost":"成本","us.errorRate":"错误率","us.total":"合计","us.calls":"调用","us.failures":"失败原因","us.hm.none":"无使用","us.hm.less":"较少","us.hm.more":"较多","us.hm.quartile":"按四分位着色","us.hm.axes":"列：{cols} · 行：{rows}","us.hm.x.5m":"5 分钟（起始）","us.hm.x.1h":"一天中的小时","us.hm.x.1d":"天","us.hm.x.halfday":"星期几（上午、下午）","us.hm.x.1w":"周（起始）","us.hm.x.month":"周（按月）","us.hm.x.period":"时段（起始）","us.hm.y.minute":"距列起始的分钟数","us.hm.y.minuteofhour":"小时内的分钟","us.hm.y.hours":"距列起始的小时数","us.hm.y.clock":"一天中的时间","us.hm.y.weekday":"星期几","us.hm.y.week":"周（起始）","us.hm.y.weeks":"距列起始的周数","us.hm.hint":"点击某个单元格，在下方列出其调用。","us.noFailures":"此范围内没有失败。","us.empty":"此范围内没有用量。","us.bd.line":"{tok} 令牌 · {cost} · {calls} 次调用","us.drill":"调用 {range}","us.drill.clear":"清除时段筛选","us.drill.hint":"点击某一列，在下方列出其调用。","us.chart.aria":"{chart}：用左右方向键选择列，按 Enter 列出其调用。","us.t.by":"按{dim}的{metric}","us.metric":"指标","us.metric.tip":"按维度图表衡量的内容：令牌、调用或成本","us.m.tokens":"令牌","us.m.calls":"调用","us.m.cost":"成本","us.mode.tip":"绘制堆叠柱状图或每个系列一条折线","us.mode.bars":"柱状","us.mode.lines":"折线","us.exp.csv":"导出 CSV","us.exp.csv.tip":"将此图表的数据下载为 CSV 文件","us.exp.png":"保存 PNG","us.exp.png.tip":"将此图表下载为 PNG 图片","us.exp.none":"此图表没有可导出的数据。","us.exp.saved":"已下载 {file}",
"lang.label":"语言"
},
ar:{
"cloud.remoteApprovalShort":"الموافقة على الأدوات عن بُعد","cloud.remoteApprovalHint":"عند إيقافها، ترفض العمليات التي تبدأ عبر Mux Cloud الأدوات التي تعدّل الملفات أو تشغّل الأوامر.",
"cloud.state.unavailable":"غير متاح","cloud.state.not_signed_in":"لم يتم تسجيل الدخول","cloud.state.off":"متوقف","cloud.state.connecting":"جارٍ الاتصال","cloud.state.connected":"متصل","cloud.state.reconnecting":"جارٍ إعادة الاتصال","cloud.state.signed_out":"تم تسجيل الخروج","cloud.state.removed":"تمت الإزالة","cloud.reason.not_signed_in":"هذا الجهاز غير مسجّل الدخول إلى Mux Cloud.","cloud.reason.turned_off":"الاتصال بـ Mux Cloud متوقف على هذا الجهاز.","cloud.reason.agent_not_running":"وكيل mux لا يعمل. يبدأ الاتصال عند تشغيله.","cloud.reason.another_process":"عملية mux أخرى على هذا الجهاز تتولى الاتصال بـ Mux Cloud.","cloud.reason.clock_skew":"ساعة هذا الجهاز منحرفة بأكثر من دقيقتين. اضبط الساعة وسيعيد mux الاتصال.","cloud.reason.credential_rejected":"لم يعد Mux Cloud يقبل تسجيل دخول هذا الجهاز. سجّل الدخول مرة أخرى.","cloud.reason.removed":"تمت إزالة هذا الجهاز من Mux Cloud. سجّل الدخول مرة أخرى لإعادة توصيله.","cloud.reason.upgrade_required":"يحتاج Mux Cloud إلى إصدار أحدث من mux. حدّث mux ثم أعد الاتصال.","cloud.reason.unreachable":"تعذّر الوصول إلى Mux Cloud. يواصل mux المحاولة.","cloud.reason.connection_dropped":"انقطع الاتصال بـ Mux Cloud. يواصل mux المحاولة.","cloud.reason.heartbeat_timeout":"توقف الاتصال بـ Mux Cloud عن الاستجابة. يواصل mux المحاولة.","cloud.reason.replaced":"حلّ اتصال آخر لهذا الجهاز محل هذا الاتصال.","cloud.reason.server_restarting":"يُعاد تشغيل Mux Cloud. سيعيد mux الاتصال عند عودته.","cloud.reason.rate_limited":"محاولات فاشلة كثيرة جدًا. ينتظر mux قبل المحاولة مرة أخرى.","cloud.reason.handshake_rejected":"لم يقبل Mux Cloud الاتصال. يواصل mux المحاولة.","cloud.reason.not_hosted_here":"عملية mux أخرى على هذا الجهاز تتولى الاتصال بـ Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"استخدم هذا الجهاز من متصفح على حاسوب آخر أو من هاتفك. تبقى المحادثات على هذا الجهاز، وMux Cloud يمررها فقط.","cloud.notice":"يمكن لأي شخص مسجّل الدخول إلى حساب Mux Cloud هذا استخدام هذا الجهاز عن بُعد كأنه أمامه، بما في ذلك الموافقة على أدوات تعدّل الملفات وتشغّل الأوامر. لإبقاء الاستخدام عن بُعد للقراءة فقط لهذه الأدوات، أوقف الموافقة على الأدوات عن بُعد بعد تسجيل الدخول.","cloud.email":"البريد الإلكتروني","cloud.password":"كلمة المرور","cloud.server":"الخادم","cloud.machineName":"اسم الجهاز","cloud.signIn":"تسجيل الدخول","cloud.signingIn":"جارٍ تسجيل الدخول…","cloud.signOut":"تسجيل الخروج","cloud.statusLbl":"الحالة","cloud.account":"الحساب","cloud.machine":"الجهاز","cloud.remoteApproval":"السماح للمستخدمين عن بُعد بالموافقة على الأدوات على هذا الجهاز","cloud.open":"فتح Mux Cloud","cloud.failed":"فشل تسجيل الدخول: ","cloud.required":"أدخل بريدك الإلكتروني وكلمة المرور.","cloud.noAccount":"ليس لديك حساب بعد؟","cloud.createAccountAt":"أنشئ حسابًا على {url}",
"chat.folder":"المجلد","chat.folder.ph":"المجلد الافتراضي","chat.folder.tip":"اختر مجلدًا حديثًا أو اكتب مسار أي مجلد على هذا الجهاز لمحادثة جديدة. تحتفظ المحادثة المفتوحة بالمجلد الذي بدأت فيه.","chat.autoApprove":"موافقة تلقائية","chat.autoApprove.tip":"تشغيل الأدوات التي تعدّل الملفات أو تنفّذ الأوامر دون طلب موافقة. يُحفظ في هذا المتصفح.","chat.autoApprove.on":"الموافقة التلقائية مفعّلة: تعمل الأدوات دون سؤال.","chat.autoApprove.offRemote":"غير متاح: مالك هذا الجهاز لا يسمح بالموافقة على الأدوات عبر Mux Cloud.","chat.autoApprove.offReadOnly":"غير متاح: يرفض خادم mux هذا الأدوات التي تعدّل الملفات أو تنفّذ الأوامر.",
"pal.title":"لوحة الألوان","pal.system":"النظام (اتباع نظام التشغيل)","pal.custom":"مخصّصة","pal.new":"لوحة جديدة…","pal.edit":"تعديل اللوحة","pal.delete":"حذف اللوحة","pal.deleteConfirm":"حذف اللوحة «{name}»؟","pal.saved":"تم حفظ اللوحة","pal.hint":"تُشارك اللوحات والاختيار النشط مع واجهة الطرفية وتطبيق سطح المكتب وVS Code.","pal.id":"المعرّف","pal.idTip":"أحرف صغيرة بصيغة kebab-case، مثل my-palette.","pal.name":"الاسم","pal.dark":"لوحة داكنة","pal.base":"اللوحة الأساسية","pal.baseTip":"توفّر الألوان المتروكة فارغة.","pal.colors":"الألوان (ست عشري)","ep.import":"استيراد النماذج…","ep.importTitle":"استيراد النماذج من {name}","ep.importHint":"يصبح كل نموذج تختاره نقطة نهاية مستقلة بإعدادات نقطة النهاية هذه وبيانات اعتمادها.","ep.importBtn":"استيراد","ep.importNone":"لم يُعثر على نماذج جديدة.","ep.importFailed":"لم يعرض الخادم نماذجه.","ep.importAdded":"أُضيفت {n} نقطة نهاية.","ep.importQuerying":"جارٍ سؤال {name} عن نماذجه…",
"nav.home":"الرئيسية","nav.chat":"الدردشة","nav.endpoints":"نقاط النهاية","nav.mcp":"خوادم MCP","nav.prompts":"التوجيهات","nav.subagents":"الوكلاء الفرعيون","nav.hooks":"الخطافات","nav.commands":"الأوامر","nav.keybindings":"اختصارات المفاتيح","nav.skills":"المهارات","nav.sessions":"الجلسات","nav.settings":"الإعدادات",
"grp.config":"الإعداد","grp.system":"النظام",
"vt.mcp":"خوادم MCP","vt.hooks":"خطافات الأحداث","vt.commands":"أوامر مخصصة",
"act.validate":"تحقق","mcp.val.running":"جارٍ الاتصال…","mcp.val.connected":"متصل","mcp.val.failed":"فشل","mcp.val.tools":"الأدوات","mcp.val.copy":"نسخ التفاصيل","act.reload":"إعادة تحميل","act.save":"حفظ","act.cancel":"إلغاء","act.close":"إغلاق","act.delete":"حذف","act.edit":"تعديل","act.duplicate":"تكرار","act.viewjson":"عرض JSON","act.copyjson":"نسخ JSON","act.copyskill":"⧉ نسخ SKILL.md","act.showPassword":"إظهار كلمة المرور","act.hidePassword":"إخفاء كلمة المرور","act.showKey":"إظهار المفتاح","act.hideKey":"إخفاء المفتاح","act.copy":"نسخ","act.retry":"إعادة المحاولة","act.view":"عرض","act.enable":"تفعيل","act.disable":"تعطيل","act.confirm":"تأكيد","act.savesettings":"حفظ الإعدادات","act.allsessions":"كل الجلسات",
"add.endpoint":"إضافة نقطة نهاية","add.server":"إضافة خادم","add.profile":"إضافة ملف تعريف","add.subagent":"إضافة وكيل فرعي","add.hook":"إضافة خطاف","add.command":"إضافة أمر","add.binding":"إضافة اختصار","add.skill":"إضافة مهارة","act.packs":"حزم المهارات","pack.none":"لا يتضمن هذا الإصدار حزم مهارات.","pack.install":"تثبيت","pack.remove":"إزالة","pack.installAll":"تثبيت الكل","pack.removeAll":"إزالة المثبتة","pack.installed":"تم التثبيت","pack.removed":"تمت الإزالة","pack.skipped":"تم التخطي","act.newchat":"دردشة جديدة",
"tbl.rows":"الصفوف","tbl.columns":"الأعمدة","tbl.filter":"تصفية…","tbl.norows":"لا توجد صفوف مطابقة للمرشحات.","tbl.record":"سجل","tbl.records":"سجلات","tbl.loading":"جارٍ التحميل…","tbl.failed":"فشل التحميل.","tbl.showing":"عرض {a}–{b} من {n}",
"toast.saved":"تم الحفظ","toast.deleted":"تم الحذف","toast.created":"تم الإنشاء","toast.copied":"تم النسخ إلى الحافظة","toast.nameReq":"الاسم مطلوب","toast.exported":"تم التصدير",
"modal.confirm":"يرجى التأكيد",
"empty.endpoints":"لا توجد نقاط نهاية مُعدّة بعد.","empty.mcp":"لا توجد خوادم MCP مُعدّة بعد.","empty.prompts":"لا توجد ملفات توجيه بعد.","empty.subagents":"لم يتم تعريف وكلاء فرعيين بعد.","empty.hooks":"لا توجد خطافات أحداث مُعدّة.","empty.commands":"لا توجد أوامر مخصصة مُعدّة.","empty.keybindings":"لا اختصارات مخصصة. يتم استخدام الافتراضية.","empty.skills":"لم يتم العثور على مهارات في المجلد.","empty.sessions":"لا توجد جلسات محفوظة بعد.",
"home.default":"نقطة النهاية الافتراضية","home.defaultHint":"النموذج المُستخدم عند عدم تحديد أي نموذج.","home.env":"البيئة","home.envHint":"هذا الخادم وإعداده النشط.","home.recent":"الجلسات الأخيرة","home.quick":"إجراءات سريعة","home.version":"الإصدار","home.uptime":"مدة التشغيل","home.activePrompt":"التوجيه النشط","home.auth":"المصادقة","home.configDir":"مجلد الإعداد","home.authOn":"مطلوبة (رمز Bearer)","home.authOff":"معطّلة","home.noDefault":"لم يتم تعيين نقطة نهاية افتراضية.","home.manageEp":"إدارة نقاط النهاية","home.msg":"رسالة",
"kpi.endpoints":"نقاط النهاية","kpi.mcp":"خوادم MCP","kpi.prompts":"التوجيهات","kpi.subagents":"الوكلاء الفرعيون","kpi.skills":"المهارات","kpi.hookscmds":"الخطافات والأوامر","kpi.keybindings":"اختصارات المفاتيح","kpi.sessions":"الجلسات","kpi.totalMsg":"إجمالي الرسائل",
"quick.newchat":"دردشة جديدة","quick.addep":"إضافة نقطة نهاية","quick.sessions":"الجلسات","quick.settings":"الإعدادات",
"ext.title":"الخدمات الخارجية","ext.hint":"أدوات المراقبة من docker/compose.yaml. بيانات الاعتماد هي إعدادات تطوير محلية افتراضية: غيّرها قبل مشاركة الحزمة.","ext.on":"تصدير القياس عن بُعد مفعّل: الإبلاغ باسم {svc} إلى {ep}.","ext.off":"تصدير القياس عن بُعد متوقف. اضبط observability.enabled في settings.json (أو MUX_OBSERVABILITY_ENABLED=true)، وشغّل docker/compose.yaml، ثم أعد تشغيل mux لملء هذه الأدوات.","ext.open":"فتح","ext.noauth":"بدون تسجيل دخول","ext.grafana":"لوحات المعلومات (مجلد Mux)","ext.prometheus":"المقاييس وقواعد التنبيه","ext.tempo":"واجهة التتبعات","ext.loki":"واجهة السجلات","ext.scrape":"نقطة Prometheus لهذه العملية",
"chat.endpoint":"نقطة النهاية","chat.disclaimer":"يستخدم mux النموذج المحدد. تحقق من النتائج المهمة.","chat.empty":"اختر نقطة نهاية وابدأ الدردشة مع نموذجك.",
"col.category":"الفئة","act.setcategory":"تعيين الفئة…","sk.allcategories":"كل الفئات","sk.categoryhelp":"اختر فئة أو اكتب فئتك (kebab-case). اتركها فارغة لاستخدام الفئة في SKILL.md.","toast.categorySaved":"تم تحديث الفئة.","col.name":"الاسم","col.adapter":"المحوّل","col.model":"النموذج","col.auth":"المصادقة","col.transport":"النقل","col.target":"الهدف","col.systemPrompt":"توجيه النظام","col.description":"الوصف","col.tools":"الأدوات","col.event":"الحدث","col.command":"الأمر","col.blocking":"حاجب","col.commandId":"معرّف الأمر","col.chord":"تركيبة المفاتيح","col.cmds":"الأوامر","col.state":"الحالة","col.title":"العنوان","col.updated":"آخر تحديث",
"tag.default":"افتراضي","tag.active":"نشط","tag.enabled":"مُفعّل","tag.disabled":"مُعطّل","tag.invalid":"غير صالح","tag.yes":"نعم","tag.no":"لا",
"set.agent":"الوكيل","set.context":"السياق","set.features":"الميزات","set.rest":"خادم REST","set.restReq":"يتطلب إعادة تشغيل",
"us.range":"النطاق","us.r.hour":"ساعة","us.r.day":"يوم","us.r.week":"أسبوع","us.r.month":"شهر","us.r.quarter":"ربع سنة","us.r.year":"سنة","us.r.all":"الكل","us.r.hour.tip":"آخر ساعة","us.r.day.tip":"آخر 24 ساعة","us.r.week.tip":"آخر 7 أيام","us.r.month.tip":"آخر 30 يومًا","us.r.quarter.tip":"آخر 13 أسبوعًا","us.r.year.tip":"آخر 52 أسبوعًا","us.r.all.tip":"كل ما سُجّل","us.t.calls":"الاستدعاءات","us.t.tokens":"الرموز","us.t.split":"الرموز حسب {dim}","us.t.cost":"التكلفة","us.t.latency":"زمن الاستجابة","us.t.ttft":"TTFT","us.t.stream":"البث","us.t.throughput":"الإنتاجية","us.t.breakdown":"الاستخدام حسب {dim}","us.t.heatmap":"خريطة حرارية","us.dim":"التجميع حسب","us.dim.tip":"البُعد المستخدم في مخططي الرموز حسب والاستخدام حسب","us.dim.model":"النموذج","us.dim.endpoint":"نقطة النهاية","us.dim.provider":"المزوّد","us.dim.callkind":"نوع الاستدعاء","us.other":"أخرى","us.s.succeeded":"ناجحة","us.s.failed":"فاشلة","us.s.prompt":"الموجّه","us.s.cached":"مخزّنة مؤقتًا","us.s.output":"المخرجات","us.s.cost":"التكلفة","us.errorRate":"معدل الأخطاء","us.total":"الإجمالي","us.calls":"الاستدعاءات","us.failures":"أسباب الفشل","us.hm.none":"لا استخدام","us.hm.less":"أقل","us.hm.more":"أكثر","us.hm.quartile":"درجات حسب الربيع","us.hm.axes":"الأعمدة: {cols} · الصفوف: {rows}","us.hm.x.5m":"5 دقائق (البداية)","us.hm.x.1h":"ساعة اليوم","us.hm.x.1d":"يوم","us.hm.x.halfday":"يوم الأسبوع (ص، م)","us.hm.x.1w":"أسبوع (البداية)","us.hm.x.month":"أسبوع (حسب الشهر)","us.hm.x.period":"فترة (البداية)","us.hm.y.minute":"دقائق منذ بداية العمود","us.hm.y.minuteofhour":"دقيقة من الساعة","us.hm.y.hours":"ساعات منذ بداية العمود","us.hm.y.clock":"وقت اليوم","us.hm.y.weekday":"يوم الأسبوع","us.hm.y.week":"أسبوع (البداية)","us.hm.y.weeks":"أسابيع منذ بداية العمود","us.hm.hint":"انقر على خلية لعرض استدعاءاتها أدناه.","us.noFailures":"لا توجد حالات فشل في هذا النطاق.","us.empty":"لا يوجد استخدام في هذا النطاق.","us.bd.line":"{tok} رمز · {cost} · {calls} استدعاء","us.drill":"الاستدعاءات {range}","us.drill.clear":"إزالة عامل تصفية الفترة","us.drill.hint":"انقر على عمود لعرض استدعاءاته أدناه.","us.chart.aria":"{chart}: استخدم السهمين الأيسر والأيمن لاختيار عمود وEnter لعرض استدعاءاته.","us.t.by":"{metric} حسب {dim}","us.metric":"المقياس","us.metric.tip":"ما تقيسه المخططات حسب البُعد: الرموز أو الاستدعاءات أو التكلفة","us.m.tokens":"الرموز","us.m.calls":"الاستدعاءات","us.m.cost":"التكلفة","us.mode.tip":"رسم أعمدة مكدسة أو خط لكل سلسلة","us.mode.bars":"أعمدة","us.mode.lines":"خطوط","us.exp.csv":"تصدير CSV","us.exp.csv.tip":"تنزيل بيانات هذا المخطط كملف CSV","us.exp.png":"حفظ PNG","us.exp.png.tip":"تنزيل هذا المخطط كصورة PNG","us.exp.none":"لا توجد بيانات لتصديرها في هذا المخطط.","us.exp.saved":"تم تنزيل {file}",
"lang.label":"اللغة"
},
ru:{
"cloud.remoteApprovalShort":"Удалённое одобрение инструментов","cloud.remoteApprovalHint":"Если отключено, запуски из Mux Cloud отклоняют инструменты, которые изменяют файлы или выполняют команды.",
"cloud.state.unavailable":"Недоступно","cloud.state.not_signed_in":"Вход не выполнен","cloud.state.off":"Выключено","cloud.state.connecting":"Подключение","cloud.state.connected":"Подключено","cloud.state.reconnecting":"Переподключение","cloud.state.signed_out":"Выполнен выход","cloud.state.removed":"Удалено","cloud.reason.not_signed_in":"Этот компьютер не выполнил вход в Mux Cloud.","cloud.reason.turned_off":"Подключение к Mux Cloud на этом компьютере выключено.","cloud.reason.agent_not_running":"Агент mux не запущен. Подключение начнётся, когда он запустится.","cloud.reason.another_process":"Подключением к Mux Cloud управляет другой процесс mux на этом компьютере.","cloud.reason.clock_skew":"Часы этого компьютера отклоняются более чем на 2 минуты. Исправьте время, и mux переподключится.","cloud.reason.credential_rejected":"Mux Cloud больше не принимает вход этого компьютера. Войдите снова.","cloud.reason.removed":"Этот компьютер удалён из Mux Cloud. Войдите снова, чтобы подключить его.","cloud.reason.upgrade_required":"Mux Cloud требуется более новая версия mux. Обновите mux и подключитесь снова.","cloud.reason.unreachable":"Mux Cloud недоступен. mux продолжает попытки.","cloud.reason.connection_dropped":"Соединение с Mux Cloud прервалось. mux продолжает попытки.","cloud.reason.heartbeat_timeout":"Соединение с Mux Cloud перестало отвечать. mux продолжает попытки.","cloud.reason.replaced":"Другое подключение этого компьютера заменило текущее.","cloud.reason.server_restarting":"Mux Cloud перезапускается. mux переподключится, когда он снова станет доступен.","cloud.reason.rate_limited":"Слишком много неудачных попыток. mux подождёт перед следующей.","cloud.reason.handshake_rejected":"Mux Cloud не принял подключение. mux продолжает попытки.","cloud.reason.not_hosted_here":"Подключением к Mux Cloud управляет другой процесс mux на этом компьютере.","cloud.title":"Mux Cloud","cloud.desc":"Работайте с этим компьютером из браузера на другом устройстве или с телефона. Разговоры остаются на этом компьютере; Mux Cloud только передаёт их.","cloud.notice":"Любой, кто вошёл в эту учётную запись Mux Cloud, может пользоваться этим компьютером удалённо, как если бы сидел за ним, в том числе одобрять инструменты, которые изменяют файлы и выполняют команды. Чтобы удалённая работа с этими инструментами оставалась только для чтения, отключите удалённое одобрение инструментов после входа.","cloud.email":"Эл. почта","cloud.password":"Пароль","cloud.server":"Сервер","cloud.machineName":"Имя компьютера","cloud.signIn":"Войти","cloud.signingIn":"Вход…","cloud.signOut":"Выйти","cloud.statusLbl":"Статус","cloud.account":"Учётная запись","cloud.machine":"Компьютер","cloud.remoteApproval":"Разрешить удалённым пользователям одобрять инструменты на этом компьютере","cloud.open":"Открыть Mux Cloud","cloud.failed":"Не удалось войти: ","cloud.required":"Введите адрес эл. почты и пароль.","cloud.noAccount":"Ещё нет учётной записи?","cloud.createAccountAt":"Создайте её на {url}",
"chat.folder":"Папка","chat.folder.ph":"Папка по умолчанию","chat.folder.tip":"Выберите недавнюю папку или введите путь к любой папке на этом компьютере для нового разговора. Открытый разговор сохраняет папку, в которой он начался.","chat.autoApprove":"Автоодобрение","chat.autoApprove.tip":"Запускать без подтверждения инструменты, которые изменяют файлы или выполняют команды. Сохраняется в этом браузере.","chat.autoApprove.on":"Автоодобрение включено: инструменты запускаются без вопросов.","chat.autoApprove.offRemote":"Недоступно: владелец этой машины не разрешает одобрять инструменты через Mux Cloud.","chat.autoApprove.offReadOnly":"Недоступно: этот сервер mux отклоняет инструменты, которые изменяют файлы или выполняют команды.",
"pal.title":"Цветовая палитра","pal.system":"Системная (как в ОС)","pal.custom":"своя","pal.new":"Новая палитра…","pal.edit":"Изменить палитру","pal.delete":"Удалить палитру","pal.deleteConfirm":"Удалить палитру «{name}»?","pal.saved":"Палитра сохранена","pal.hint":"Палитры и текущий выбор общие для терминального интерфейса, настольного приложения и VS Code.","pal.id":"ID","pal.idTip":"Строчные буквы в kebab-case, например my-palette.","pal.name":"Название","pal.dark":"Тёмная палитра","pal.base":"Базовая палитра","pal.baseTip":"Задаёт незаполненные цвета.","pal.colors":"Цвета (hex)","ep.import":"Импорт моделей…","ep.importTitle":"Импорт моделей из {name}","ep.importHint":"Каждая выбранная модель станет отдельной конечной точкой с настройками и учётными данными этой.","ep.importBtn":"Импортировать","ep.importNone":"Новых моделей не найдено.","ep.importFailed":"Бэкенд не вернул список моделей.","ep.importAdded":"Добавлено конечных точек: {n}.","ep.importQuerying":"Запрашиваю модели у {name}…",
"nav.home":"Главная","nav.chat":"Чат","nav.endpoints":"Эндпоинты","nav.mcp":"Серверы MCP","nav.prompts":"Промпты","nav.subagents":"Субагенты","nav.hooks":"Хуки","nav.commands":"Команды","nav.keybindings":"Горячие клавиши","nav.skills":"Навыки","nav.sessions":"Сессии","nav.settings":"Настройки",
"grp.config":"Конфигурация","grp.system":"Система",
"vt.mcp":"Серверы MCP","vt.hooks":"Хуки событий","vt.commands":"Пользовательские команды",
"act.validate":"Проверить","mcp.val.running":"Подключение…","mcp.val.connected":"Подключено","mcp.val.failed":"Ошибка","mcp.val.tools":"Инструменты","mcp.val.copy":"Копировать подробности","act.reload":"Обновить","act.save":"Сохранить","act.cancel":"Отмена","act.close":"Закрыть","act.delete":"Удалить","act.edit":"Изменить","act.duplicate":"Дублировать","act.viewjson":"Показать JSON","act.copyjson":"Копировать JSON","act.copyskill":"⧉ Копировать SKILL.md","act.showPassword":"Показать пароль","act.hidePassword":"Скрыть пароль","act.showKey":"Показать ключ","act.hideKey":"Скрыть ключ","act.copy":"Копировать","act.retry":"Повторить","act.view":"Просмотр","act.enable":"Включить","act.disable":"Выключить","act.confirm":"Подтвердить","act.savesettings":"Сохранить настройки","act.allsessions":"Все сессии",
"add.endpoint":"Добавить эндпоинт","add.server":"Добавить сервер","add.profile":"Добавить профиль","add.subagent":"Добавить субагента","add.hook":"Добавить хук","add.command":"Добавить команду","add.binding":"Добавить сочетание","add.skill":"Добавить навык","act.packs":"Пакеты навыков","pack.none":"В эту сборку не входят пакеты навыков.","pack.install":"Установить","pack.remove":"Удалить","pack.installAll":"Установить все","pack.removeAll":"Удалить установленные","pack.installed":"Установлено","pack.removed":"Удалено","pack.skipped":"пропущено","act.newchat":"Новый чат",
"tbl.rows":"Строки","tbl.columns":"Столбцы","tbl.filter":"Фильтр…","tbl.norows":"Нет строк, соответствующих фильтрам.","tbl.record":"запись","tbl.records":"записей","tbl.loading":"Загрузка…","tbl.failed":"Не удалось загрузить.","tbl.showing":"Показаны {a}–{b} из {n}",
"toast.saved":"Сохранено","toast.deleted":"Удалено","toast.created":"Создано","toast.copied":"Скопировано в буфер обмена","toast.nameReq":"Имя обязательно","toast.exported":"Экспортировано",
"modal.confirm":"Подтвердите действие",
"empty.endpoints":"Эндпоинты ещё не настроены.","empty.mcp":"Серверы MCP ещё не настроены.","empty.prompts":"Профилей промптов пока нет.","empty.subagents":"Субагенты ещё не определены.","empty.hooks":"Хуки событий не настроены.","empty.commands":"Пользовательские команды не настроены.","empty.keybindings":"Нет своих сочетаний. Действуют значения по умолчанию.","empty.skills":"В каталоге навыков ничего не найдено.","empty.sessions":"Сохранённых сессий пока нет.",
"home.default":"Эндпоинт по умолчанию","home.defaultHint":"Модель, используемая, если ни одна не указана.","home.env":"Окружение","home.envHint":"Этот сервер и его активная конфигурация.","home.recent":"Недавние сессии","home.quick":"Быстрые действия","home.version":"Версия","home.uptime":"Время работы","home.activePrompt":"Активный промпт","home.auth":"Аутентификация","home.configDir":"Каталог конфигурации","home.authOn":"требуется (токен Bearer)","home.authOff":"отключена","home.noDefault":"Эндпоинт по умолчанию не задан.","home.manageEp":"Управление эндпоинтами","home.msg":"сообщ.",
"kpi.endpoints":"Эндпоинты","kpi.mcp":"Серверы MCP","kpi.prompts":"Промпты","kpi.subagents":"Субагенты","kpi.skills":"Навыки","kpi.hookscmds":"Хуки и команды","kpi.keybindings":"Горячие клавиши","kpi.sessions":"Сессии","kpi.totalMsg":"Всего сообщений",
"quick.newchat":"Новый чат","quick.addep":"Добавить эндпоинт","quick.sessions":"Сессии","quick.settings":"Настройки",
"ext.title":"Внешние сервисы","ext.hint":"Инструменты наблюдаемости из docker/compose.yaml. Учётные данные являются значениями по умолчанию для локальной разработки: смените их, прежде чем делиться стеком.","ext.on":"Экспорт телеметрии включён: отправка как {svc} в {ep}.","ext.off":"Экспорт телеметрии выключен. Задайте observability.enabled в settings.json (или MUX_OBSERVABILITY_ENABLED=true), запустите docker/compose.yaml и перезапустите mux, чтобы наполнить эти инструменты.","ext.open":"Открыть","ext.noauth":"без входа","ext.grafana":"Дашборды (папка Mux)","ext.prometheus":"Метрики и правила оповещений","ext.tempo":"API трассировок","ext.loki":"API логов","ext.scrape":"Эндпоинт Prometheus этого процесса",
"chat.endpoint":"Эндпоинт","chat.disclaimer":"mux использует указанную модель. Проверяйте важные результаты.","chat.empty":"Выберите эндпоинт и начните общаться с вашей моделью.",
"col.category":"Категория","act.setcategory":"Задать категорию…","sk.allcategories":"Все категории","sk.categoryhelp":"Выберите категорию или введите свою (kebab-case). Оставьте пустым, чтобы использовать категорию из SKILL.md.","toast.categorySaved":"Категория обновлена.","col.name":"Имя","col.adapter":"Адаптер","col.model":"Модель","col.auth":"Аутент.","col.transport":"Транспорт","col.target":"Цель","col.systemPrompt":"Системный промпт","col.description":"Описание","col.tools":"Инструменты","col.event":"Событие","col.command":"Команда","col.blocking":"Блокирующий","col.commandId":"ID команды","col.chord":"Сочетание","col.cmds":"Команды","col.state":"Состояние","col.title":"Заголовок","col.updated":"Обновлено",
"tag.default":"по умолчанию","tag.active":"активный","tag.enabled":"включён","tag.disabled":"выключен","tag.invalid":"недопустимый","tag.yes":"да","tag.no":"нет",
"set.agent":"Агент","set.context":"Контекст","set.features":"Функции","set.rest":"REST-сервер","set.restReq":"требуется перезапуск",
"us.range":"Период","us.r.hour":"Час","us.r.day":"День","us.r.week":"Неделя","us.r.month":"Месяц","us.r.quarter":"Квартал","us.r.year":"Год","us.r.all":"Всё","us.r.hour.tip":"Последний час","us.r.day.tip":"Последние 24 часа","us.r.week.tip":"Последние 7 дней","us.r.month.tip":"Последние 30 дней","us.r.quarter.tip":"Последние 13 недель","us.r.year.tip":"Последние 52 недели","us.r.all.tip":"Всё записанное","us.t.calls":"Вызовы","us.t.tokens":"Токены","us.t.split":"Токены: {dim}","us.t.cost":"Стоимость","us.t.latency":"Задержка","us.t.ttft":"TTFT","us.t.stream":"Потоковая передача","us.t.throughput":"Пропускная способность","us.t.breakdown":"Использование: {dim}","us.t.heatmap":"Тепловая карта","us.dim":"Группировать по","us.dim.tip":"Измерение для графиков токенов и использования по группам","us.dim.model":"Модель","us.dim.endpoint":"Конечная точка","us.dim.provider":"Провайдер","us.dim.callkind":"Тип вызова","us.other":"Другое","us.s.succeeded":"Успешные","us.s.failed":"Неудачные","us.s.prompt":"Промпт","us.s.cached":"Из кэша","us.s.output":"Вывод","us.s.cost":"Стоимость","us.errorRate":"Доля ошибок","us.total":"Итого","us.calls":"Вызовы","us.failures":"Причины сбоев","us.hm.none":"Нет использования","us.hm.less":"Меньше","us.hm.more":"Больше","us.hm.quartile":"оттенки по квартилям","us.hm.axes":"Столбцы: {cols} · Строки: {rows}","us.hm.x.5m":"5 минут (начало)","us.hm.x.1h":"час суток","us.hm.x.1d":"день","us.hm.x.halfday":"день недели (до полудня, после полудня)","us.hm.x.1w":"неделя (начало)","us.hm.x.month":"неделя (по месяцам)","us.hm.x.period":"период (начало)","us.hm.y.minute":"минуты от начала столбца","us.hm.y.minuteofhour":"минута часа","us.hm.y.hours":"часы от начала столбца","us.hm.y.clock":"время суток","us.hm.y.weekday":"день недели","us.hm.y.week":"неделя (начало)","us.hm.y.weeks":"недели от начала столбца","us.hm.hint":"Нажмите на ячейку, чтобы показать её вызовы ниже.","us.noFailures":"В этом периоде сбоев нет.","us.empty":"В этом периоде нет использования.","us.bd.line":"{tok} токенов · {cost} · {calls} вызовов","us.drill":"Вызовы {range}","us.drill.clear":"Снять фильтр интервала","us.drill.hint":"Нажмите на столбец, чтобы показать его вызовы ниже.","us.chart.aria":"{chart}: стрелки влево и вправо выбирают столбец, Enter показывает его вызовы.","us.t.by":"{metric}: {dim}","us.metric":"Показатель","us.metric.tip":"Что измеряют графики по группам: токены, вызовы или стоимость","us.m.tokens":"Токены","us.m.calls":"Вызовы","us.m.cost":"Стоимость","us.mode.tip":"Столбцы с накоплением или по линии на ряд","us.mode.bars":"Столбцы","us.mode.lines":"Линии","us.exp.csv":"Экспорт CSV","us.exp.csv.tip":"Скачать данные этого графика в файле CSV","us.exp.png":"Сохранить PNG","us.exp.png.tip":"Скачать этот график как изображение PNG","us.exp.none":"На этом графике нет данных для экспорта.","us.exp.saved":"Скачано: {file}",
"lang.label":"Язык"
},
ms:{
"cloud.remoteApprovalShort":"Kelulusan alat jauh","cloud.remoteApprovalHint":"Apabila dimatikan, larian yang dimulakan melalui Mux Cloud menolak alat yang menyunting fail atau menjalankan arahan.",
"cloud.state.unavailable":"Tidak tersedia","cloud.state.not_signed_in":"Belum log masuk","cloud.state.off":"Dimatikan","cloud.state.connecting":"Menyambung","cloud.state.connected":"Disambungkan","cloud.state.reconnecting":"Menyambung semula","cloud.state.signed_out":"Telah log keluar","cloud.state.removed":"Dibuang","cloud.reason.not_signed_in":"Mesin ini belum log masuk ke Mux Cloud.","cloud.reason.turned_off":"Sambungan Mux Cloud dimatikan pada mesin ini.","cloud.reason.agent_not_running":"Ejen mux tidak berjalan. Sambungan bermula apabila ia berjalan.","cloud.reason.another_process":"Satu lagi proses mux pada mesin ini menjalankan sambungan Mux Cloud.","cloud.reason.clock_skew":"Jam mesin ini tersasar lebih daripada 2 minit. Betulkan jam dan mux akan menyambung semula.","cloud.reason.credential_rejected":"Mux Cloud tidak lagi menerima log masuk mesin ini. Log masuk semula.","cloud.reason.removed":"Mesin ini telah dibuang daripada Mux Cloud. Log masuk semula untuk menyambungkannya kembali.","cloud.reason.upgrade_required":"Mux Cloud memerlukan versi mux yang lebih baharu. Naik taraf mux, kemudian sambung semula.","cloud.reason.unreachable":"Mux Cloud tidak dapat dihubungi. mux terus mencuba.","cloud.reason.connection_dropped":"Sambungan ke Mux Cloud terputus. mux terus mencuba.","cloud.reason.heartbeat_timeout":"Sambungan ke Mux Cloud berhenti bertindak balas. mux terus mencuba.","cloud.reason.replaced":"Sambungan lain bagi mesin ini telah menggantikan sambungan ini.","cloud.reason.server_restarting":"Mux Cloud sedang dimulakan semula. mux akan menyambung semula apabila ia kembali.","cloud.reason.rate_limited":"Terlalu banyak percubaan gagal. mux menunggu sebelum mencuba lagi.","cloud.reason.handshake_rejected":"Mux Cloud tidak menerima sambungan. mux terus mencuba.","cloud.reason.not_hosted_here":"Satu lagi proses mux pada mesin ini menjalankan sambungan Mux Cloud.","cloud.title":"Mux Cloud","cloud.desc":"Gunakan mesin ini dari pelayar pada komputer lain atau dari telefon anda. Perbualan kekal pada mesin ini; Mux Cloud hanya menyalurkannya.","cloud.notice":"Sesiapa yang log masuk ke akaun Mux Cloud ini boleh menggunakan mesin ini dari jauh, seolah-olah berada di hadapannya, termasuk meluluskan alat yang menyunting fail dan menjalankan arahan. Untuk mengekalkan penggunaan jauh baca sahaja bagi alat tersebut, matikan kelulusan alat jauh selepas log masuk.","cloud.email":"E-mel","cloud.password":"Kata laluan","cloud.server":"Pelayan","cloud.machineName":"Nama mesin","cloud.signIn":"Log masuk","cloud.signingIn":"Sedang log masuk…","cloud.signOut":"Log keluar","cloud.statusLbl":"Status","cloud.account":"Akaun","cloud.machine":"Mesin","cloud.remoteApproval":"Benarkan pengguna jauh meluluskan alat pada mesin ini","cloud.open":"Buka Mux Cloud","cloud.failed":"Log masuk gagal: ","cloud.required":"Masukkan e-mel dan kata laluan anda.","cloud.noAccount":"Belum ada akaun?","cloud.createAccountAt":"Cipta satu di {url}",
"chat.folder":"Folder","chat.folder.ph":"Folder lalai","chat.folder.tip":"Pilih folder terkini atau taip mana-mana laluan folder pada mesin ini untuk perbualan baharu. Perbualan yang dibuka mengekalkan folder tempat ia bermula.","chat.autoApprove":"Lulus auto","chat.autoApprove.tip":"Jalankan alat yang mengedit fail atau menjalankan arahan tanpa meminta kelulusan. Disimpan dalam pelayar ini.","chat.autoApprove.on":"Kelulusan automatik dihidupkan: alat dijalankan tanpa bertanya.","chat.autoApprove.offRemote":"Tidak tersedia: pemilik mesin ini tidak membenarkan kelulusan alat melalui Mux Cloud.","chat.autoApprove.offReadOnly":"Tidak tersedia: pelayan mux ini menolak alat yang mengedit fail atau menjalankan arahan.",
"pal.title":"Palet warna","pal.system":"Sistem (ikut OS)","pal.custom":"tersuai","pal.new":"Palet baharu…","pal.edit":"Sunting palet","pal.delete":"Padam palet","pal.deleteConfirm":"Padam palet “{name}”?","pal.saved":"Palet disimpan","pal.hint":"Palet dan pilihan aktif dikongsi dengan UI terminal, aplikasi desktop dan VS Code.","pal.id":"Id","pal.idTip":"Huruf kecil kebab-case, contohnya my-palette.","pal.name":"Nama","pal.dark":"Palet gelap","pal.base":"Palet asas","pal.baseTip":"Membekalkan warna yang dibiarkan kosong.","pal.colors":"Warna (hex)","ep.import":"Import model…","ep.importTitle":"Import model daripada {name}","ep.importHint":"Setiap model yang dipilih menjadi titik akhir sendiri dengan tetapan dan kelayakan titik akhir ini.","ep.importBtn":"Import","ep.importNone":"Tiada model baharu ditemui.","ep.importFailed":"Backend tidak menyenaraikan modelnya.","ep.importAdded":"{n} titik akhir ditambah.","ep.importQuerying":"Bertanya {name} tentang modelnya…",
"nav.home":"Laman Utama","nav.chat":"Sembang","nav.endpoints":"Titik Akhir","nav.mcp":"Pelayan MCP","nav.prompts":"Gesaan","nav.subagents":"Subejen","nav.hooks":"Cangkuk","nav.commands":"Perintah","nav.keybindings":"Pintasan Papan Kekunci","nav.skills":"Kemahiran","nav.sessions":"Sesi","nav.settings":"Tetapan",
"grp.config":"Konfigurasi","grp.system":"Sistem",
"vt.mcp":"Pelayan MCP","vt.hooks":"Cangkuk Peristiwa","vt.commands":"Perintah Tersuai",
"act.validate":"Sahkan","mcp.val.running":"Menyambung…","mcp.val.connected":"Bersambung","mcp.val.failed":"Gagal","mcp.val.tools":"Alat","mcp.val.copy":"Salin butiran","act.reload":"Muat Semula","act.save":"Simpan","act.cancel":"Batal","act.close":"Tutup","act.delete":"Padam","act.edit":"Sunting","act.duplicate":"Salin","act.viewjson":"Lihat JSON","act.copyjson":"Salin JSON","act.copyskill":"⧉ Salin SKILL.md","act.showPassword":"Tunjukkan kata laluan","act.hidePassword":"Sembunyikan kata laluan","act.showKey":"Tunjukkan kunci","act.hideKey":"Sembunyikan kunci","act.copy":"Salin","act.retry":"Cuba semula","act.view":"Lihat","act.enable":"Dayakan","act.disable":"Lumpuhkan","act.confirm":"Sahkan","act.savesettings":"Simpan tetapan","act.allsessions":"Semua sesi",
"add.endpoint":"Tambah titik akhir","add.server":"Tambah pelayan","add.profile":"Tambah profil","add.subagent":"Tambah subejen","add.hook":"Tambah cangkuk","add.command":"Tambah perintah","add.binding":"Tambah pintasan","add.skill":"Tambah kemahiran","act.packs":"Pek kemahiran","pack.none":"Binaan ini tidak menyertakan pek kemahiran.","pack.install":"Pasang","pack.remove":"Buang","pack.installAll":"Pasang semua","pack.removeAll":"Buang yang dipasang","pack.installed":"Dipasang","pack.removed":"Dibuang","pack.skipped":"dilangkau","act.newchat":"Sembang baharu",
"tbl.rows":"Baris","tbl.columns":"Lajur","tbl.filter":"Tapis…","tbl.norows":"Tiada baris sepadan dengan penapis.","tbl.record":"rekod","tbl.records":"rekod","tbl.loading":"Memuatkan…","tbl.failed":"Gagal dimuatkan.","tbl.showing":"Memaparkan {a}–{b} daripada {n}",
"toast.saved":"Disimpan","toast.deleted":"Dipadam","toast.created":"Dicipta","toast.copied":"Disalin ke papan keratan","toast.nameReq":"Nama diperlukan","toast.exported":"Dieksport",
"modal.confirm":"Sila sahkan",
"empty.endpoints":"Belum ada titik akhir dikonfigurasi.","empty.mcp":"Belum ada pelayan MCP dikonfigurasi.","empty.prompts":"Belum ada profil gesaan.","empty.subagents":"Belum ada subejen ditakrifkan.","empty.hooks":"Tiada cangkuk peristiwa dikonfigurasi.","empty.commands":"Tiada perintah tersuai dikonfigurasi.","empty.keybindings":"Tiada pintasan tersuai. Nilai lalai digunakan.","empty.skills":"Tiada kemahiran ditemui dalam direktori.","empty.sessions":"Belum ada sesi disimpan.",
"home.default":"Titik akhir lalai","home.defaultHint":"Model yang digunakan apabila tiada dinyatakan.","home.env":"Persekitaran","home.envHint":"Pelayan ini dan konfigurasi aktifnya.","home.recent":"Sesi terkini","home.quick":"Tindakan pantas","home.version":"Versi","home.uptime":"Masa berjalan","home.activePrompt":"Gesaan aktif","home.auth":"Pengesahan","home.configDir":"Direktori konfigurasi","home.authOn":"diperlukan (token bearer)","home.authOff":"dilumpuhkan","home.noDefault":"Tiada titik akhir lalai ditetapkan.","home.manageEp":"Urus titik akhir","home.msg":"mesej",
"kpi.endpoints":"Titik akhir","kpi.mcp":"Pelayan MCP","kpi.prompts":"Gesaan","kpi.subagents":"Subejen","kpi.skills":"Kemahiran","kpi.hookscmds":"Cangkuk & perintah","kpi.keybindings":"Pintasan","kpi.sessions":"Sesi","kpi.totalMsg":"Jumlah mesej",
"quick.newchat":"Sembang baharu","quick.addep":"Tambah titik akhir","quick.sessions":"Sesi","quick.settings":"Tetapan",
"ext.title":"Perkhidmatan luaran","ext.hint":"Alat kebolehcerapan daripada docker/compose.yaml. Kelayakan ialah lalai pembangunan tempatan: tukarkannya sebelum berkongsi tindanan.","ext.on":"Eksport telemetri dihidupkan: melapor sebagai {svc} ke {ep}.","ext.off":"Eksport telemetri dimatikan. Tetapkan observability.enabled dalam settings.json (atau MUX_OBSERVABILITY_ENABLED=true), mulakan docker/compose.yaml dan mulakan semula mux untuk mengisi alat ini.","ext.open":"Buka","ext.noauth":"tiada log masuk","ext.grafana":"Papan pemuka (folder Mux)","ext.prometheus":"Metrik dan peraturan amaran","ext.tempo":"API surihan","ext.loki":"API log","ext.scrape":"Titik akhir Prometheus proses ini",
"chat.endpoint":"Titik akhir","chat.disclaimer":"mux menggunakan model yang dinyatakan. Sahkan keputusan penting.","chat.empty":"Pilih titik akhir dan mula bersembang dengan model anda.",
"col.category":"Kategori","act.setcategory":"Tetapkan kategori…","sk.allcategories":"Semua kategori","sk.categoryhelp":"Pilih kategori atau taip kategori sendiri (kebab-case). Biarkan kosong untuk guna kategori dalam SKILL.md.","toast.categorySaved":"Kategori dikemas kini.","col.name":"Nama","col.adapter":"Penyesuai","col.model":"Model","col.auth":"Auth","col.transport":"Pengangkutan","col.target":"Sasaran","col.systemPrompt":"Gesaan sistem","col.description":"Perihalan","col.tools":"Alat","col.event":"Peristiwa","col.command":"Perintah","col.blocking":"Menyekat","col.commandId":"ID perintah","col.chord":"Gabungan kekunci","col.cmds":"Perintah","col.state":"Keadaan","col.title":"Tajuk","col.updated":"Dikemas kini",
"tag.default":"lalai","tag.active":"aktif","tag.enabled":"didayakan","tag.disabled":"dilumpuhkan","tag.invalid":"tidak sah","tag.yes":"ya","tag.no":"tidak",
"set.agent":"Ejen","set.context":"Konteks","set.features":"Ciri","set.rest":"Pelayan REST","set.restReq":"perlu dimulakan semula",
"us.range":"Julat","us.r.hour":"Jam","us.r.day":"Hari","us.r.week":"Minggu","us.r.month":"Bulan","us.r.quarter":"Suku tahun","us.r.year":"Tahun","us.r.all":"Semua","us.r.hour.tip":"Satu jam terakhir","us.r.day.tip":"24 jam terakhir","us.r.week.tip":"7 hari terakhir","us.r.month.tip":"30 hari terakhir","us.r.quarter.tip":"13 minggu terakhir","us.r.year.tip":"52 minggu terakhir","us.r.all.tip":"Semua yang direkodkan","us.t.calls":"Panggilan","us.t.tokens":"Token","us.t.split":"Token mengikut {dim}","us.t.cost":"Kos","us.t.latency":"Kependaman","us.t.ttft":"TTFT","us.t.stream":"Penstriman","us.t.throughput":"Daya pemprosesan","us.t.breakdown":"Penggunaan mengikut {dim}","us.t.heatmap":"Peta haba","us.dim":"Kumpulkan mengikut","us.dim.tip":"Dimensi untuk carta Token mengikut dan Penggunaan mengikut","us.dim.model":"Model","us.dim.endpoint":"Titik akhir","us.dim.provider":"Penyedia","us.dim.callkind":"Jenis panggilan","us.other":"Lain-lain","us.s.succeeded":"Berjaya","us.s.failed":"Gagal","us.s.prompt":"Prompt","us.s.cached":"Dicache","us.s.output":"Output","us.s.cost":"Kos","us.errorRate":"Kadar ralat","us.total":"Jumlah","us.calls":"Panggilan","us.failures":"Punca kegagalan","us.hm.none":"Tiada penggunaan","us.hm.less":"Kurang","us.hm.more":"Lebih","us.hm.quartile":"warna mengikut kuartil","us.hm.axes":"Lajur: {cols} · Baris: {rows}","us.hm.x.5m":"5 minit (mula)","us.hm.x.1h":"jam dalam hari","us.hm.x.1d":"hari","us.hm.x.halfday":"hari dalam minggu (PG, PTG)","us.hm.x.1w":"minggu (mula)","us.hm.x.month":"minggu (mengikut bulan)","us.hm.x.period":"tempoh (mula)","us.hm.y.minute":"minit dari permulaan lajur","us.hm.y.minuteofhour":"minit dalam jam","us.hm.y.hours":"jam dari permulaan lajur","us.hm.y.clock":"masa dalam hari","us.hm.y.weekday":"hari dalam minggu","us.hm.y.week":"minggu (mula)","us.hm.y.weeks":"minggu dari permulaan lajur","us.hm.hint":"Klik sel untuk menyenaraikan panggilannya di bawah.","us.noFailures":"Tiada kegagalan dalam julat ini.","us.empty":"Tiada penggunaan dalam julat ini.","us.bd.line":"{tok} token · {cost} · {calls} panggilan","us.drill":"Panggilan {range}","us.drill.clear":"Kosongkan penapis selang","us.drill.hint":"Klik lajur untuk menyenaraikan panggilannya di bawah.","us.chart.aria":"{chart}: gunakan Kiri dan Kanan untuk memilih lajur, Enter untuk menyenaraikan panggilannya.","us.t.by":"{metric} mengikut {dim}","us.metric":"Metrik","us.metric.tip":"Apa yang diukur oleh carta mengikut dimensi: token, panggilan atau kos","us.m.tokens":"Token","us.m.calls":"Panggilan","us.m.cost":"Kos","us.mode.tip":"Lukis bar bertindan atau satu garisan bagi setiap siri","us.mode.bars":"Bar","us.mode.lines":"Garisan","us.exp.csv":"Eksport CSV","us.exp.csv.tip":"Muat turun data carta ini sebagai fail CSV","us.exp.png":"Simpan PNG","us.exp.png.tip":"Muat turun carta ini sebagai imej PNG","us.exp.none":"Carta ini tiada data untuk dieksport.","us.exp.saved":"{file} dimuat turun",
"lang.label":"Bahasa"
},
hi:{
"cloud.remoteApprovalShort":"दूरस्थ टूल मंज़ूरी","cloud.remoteApprovalHint":"बंद होने पर, Mux Cloud से शुरू हुए रन फ़ाइलें बदलने या कमांड चलाने वाले टूल को अस्वीकार करते हैं।",
"cloud.state.unavailable":"उपलब्ध नहीं","cloud.state.not_signed_in":"साइन इन नहीं है","cloud.state.off":"बंद","cloud.state.connecting":"कनेक्ट हो रहा है","cloud.state.connected":"कनेक्ट है","cloud.state.reconnecting":"फिर से कनेक्ट हो रहा है","cloud.state.signed_out":"साइन आउट हो गया","cloud.state.removed":"हटा दी गई","cloud.reason.not_signed_in":"यह मशीन Mux Cloud में साइन इन नहीं है।","cloud.reason.turned_off":"इस मशीन पर Mux Cloud कनेक्शन बंद है।","cloud.reason.agent_not_running":"mux एजेंट नहीं चल रहा है। उसके चलने पर कनेक्शन शुरू हो जाएगा।","cloud.reason.another_process":"इस मशीन पर कोई दूसरी mux प्रोसेस Mux Cloud कनेक्शन चला रही है।","cloud.reason.clock_skew":"इस मशीन की घड़ी 2 मिनट से ज़्यादा आगे या पीछे है। घड़ी ठीक करें, mux फिर से कनेक्ट हो जाएगा।","cloud.reason.credential_rejected":"Mux Cloud अब इस मशीन का साइन-इन स्वीकार नहीं करता। फिर से साइन इन करें।","cloud.reason.removed":"यह मशीन Mux Cloud से हटा दी गई। इसे फिर से जोड़ने के लिए दोबारा साइन इन करें।","cloud.reason.upgrade_required":"Mux Cloud को mux के नए संस्करण की ज़रूरत है। mux अपग्रेड करें, फिर से कनेक्ट करें।","cloud.reason.unreachable":"Mux Cloud तक नहीं पहुँचा जा सका। mux कोशिश करता रहेगा।","cloud.reason.connection_dropped":"Mux Cloud से कनेक्शन टूट गया। mux कोशिश करता रहेगा।","cloud.reason.heartbeat_timeout":"Mux Cloud से कनेक्शन ने जवाब देना बंद कर दिया। mux कोशिश करता रहेगा।","cloud.reason.replaced":"इस मशीन के किसी दूसरे कनेक्शन ने इसकी जगह ले ली।","cloud.reason.server_restarting":"Mux Cloud फिर से शुरू हो रहा है। उसके लौटने पर mux फिर से कनेक्ट हो जाएगा।","cloud.reason.rate_limited":"बहुत सारे प्रयास विफल हुए। mux दोबारा कोशिश करने से पहले रुकेगा।","cloud.reason.handshake_rejected":"Mux Cloud ने कनेक्शन स्वीकार नहीं किया। mux कोशिश करता रहेगा।","cloud.reason.not_hosted_here":"इस मशीन पर कोई दूसरी mux प्रोसेस Mux Cloud कनेक्शन चला रही है।","cloud.title":"Mux Cloud","cloud.desc":"इस मशीन को किसी दूसरे कंप्यूटर के ब्राउज़र या अपने फ़ोन से इस्तेमाल करें। बातचीत इसी मशीन पर रहती है; Mux Cloud सिर्फ़ उसे आगे पहुँचाता है।","cloud.notice":"इस Mux Cloud खाते में साइन इन किया हुआ कोई भी व्यक्ति इस मशीन को दूर से ऐसे इस्तेमाल कर सकता है जैसे वह इसके सामने हो, जिसमें फ़ाइलें बदलने और कमांड चलाने वाले टूल को मंज़ूरी देना भी शामिल है। इन टूल के दूरस्थ इस्तेमाल को सिर्फ़ पढ़ने तक रखने के लिए साइन इन करने के बाद दूरस्थ टूल मंज़ूरी बंद करें।","cloud.email":"ईमेल","cloud.password":"पासवर्ड","cloud.server":"सर्वर","cloud.machineName":"मशीन का नाम","cloud.signIn":"साइन इन करें","cloud.signingIn":"साइन इन हो रहा है…","cloud.signOut":"साइन आउट करें","cloud.statusLbl":"स्थिति","cloud.account":"खाता","cloud.machine":"मशीन","cloud.remoteApproval":"दूरस्थ उपयोगकर्ताओं को इस मशीन पर टूल मंज़ूर करने दें","cloud.open":"Mux Cloud खोलें","cloud.failed":"साइन इन विफल: ","cloud.required":"अपना ईमेल और पासवर्ड डालें।","cloud.noAccount":"अभी तक खाता नहीं है?","cloud.createAccountAt":"{url} पर एक बनाएँ",
"chat.folder":"फ़ोल्डर","chat.folder.ph":"डिफ़ॉल्ट फ़ोल्डर","chat.folder.tip":"नई बातचीत के लिए हाल का फ़ोल्डर चुनें या इस मशीन पर किसी भी फ़ोल्डर का पथ लिखें। खुली बातचीत उसी फ़ोल्डर में रहती है जिसमें वह शुरू हुई थी।","chat.autoApprove":"अपने आप स्वीकृत","chat.autoApprove.tip":"फ़ाइलें बदलने या कमांड चलाने वाले टूल बिना स्वीकृति माँगे चलाएँ। यह इस ब्राउज़र में सहेजा जाता है।","chat.autoApprove.on":"अपने आप स्वीकृति चालू है: टूल बिना पूछे चलते हैं।","chat.autoApprove.offRemote":"उपलब्ध नहीं: इस मशीन के मालिक ने Mux Cloud के ज़रिए टूल स्वीकृत करने की अनुमति नहीं दी है।","chat.autoApprove.offReadOnly":"उपलब्ध नहीं: यह mux सर्वर फ़ाइलें बदलने या कमांड चलाने वाले टूल अस्वीकार करता है।",
"pal.title":"रंग पैलेट","pal.system":"सिस्टम (OS का पालन करें)","pal.custom":"कस्टम","pal.new":"नया पैलेट…","pal.edit":"पैलेट संपादित करें","pal.delete":"पैलेट हटाएँ","pal.deleteConfirm":"पैलेट “{name}” हटाएँ?","pal.saved":"पैलेट सहेजा गया","pal.hint":"पैलेट और सक्रिय चयन टर्मिनल UI, डेस्कटॉप ऐप और VS Code के साथ साझा होते हैं।","pal.id":"आईडी","pal.idTip":"छोटे अक्षरों में kebab-case, जैसे my-palette।","pal.name":"नाम","pal.dark":"गहरा पैलेट","pal.base":"आधार पैलेट","pal.baseTip":"खाली छोड़े गए रंग देता है।","pal.colors":"रंग (hex)","ep.import":"मॉडल आयात करें…","ep.importTitle":"{name} से मॉडल आयात करें","ep.importHint":"चुना गया हर मॉडल इस एंडपॉइंट की सेटिंग और क्रेडेंशियल के साथ अपना एंडपॉइंट बनेगा।","ep.importBtn":"आयात करें","ep.importNone":"कोई नया मॉडल नहीं मिला।","ep.importFailed":"बैकएंड ने अपने मॉडल सूचीबद्ध नहीं किए।","ep.importAdded":"{n} एंडपॉइंट जोड़े गए।","ep.importQuerying":"{name} से मॉडल पूछे जा रहे हैं…",
"nav.home":"होम","nav.chat":"चैट","nav.endpoints":"एंडपॉइंट","nav.mcp":"MCP सर्वर","nav.prompts":"प्रॉम्प्ट","nav.subagents":"सबएजेंट","nav.hooks":"हुक","nav.commands":"कमांड","nav.keybindings":"कीबाइंडिंग","nav.skills":"स्किल","nav.sessions":"सत्र","nav.settings":"सेटिंग्स",
"grp.config":"कॉन्फ़िगरेशन","grp.system":"सिस्टम",
"vt.mcp":"MCP सर्वर","vt.hooks":"इवेंट हुक","vt.commands":"कस्टम कमांड",
"act.validate":"सत्यापित करें","mcp.val.running":"कनेक्ट हो रहा है…","mcp.val.connected":"कनेक्ट हुआ","mcp.val.failed":"विफल","mcp.val.tools":"टूल","mcp.val.copy":"विवरण कॉपी करें","act.reload":"पुनः लोड करें","act.save":"सहेजें","act.cancel":"रद्द करें","act.close":"बंद करें","act.delete":"हटाएँ","act.edit":"संपादित करें","act.duplicate":"डुप्लिकेट","act.viewjson":"JSON देखें","act.copyjson":"JSON कॉपी करें","act.copyskill":"⧉ SKILL.md कॉपी करें","act.showPassword":"पासवर्ड दिखाएँ","act.hidePassword":"पासवर्ड छिपाएँ","act.showKey":"कुंजी दिखाएँ","act.hideKey":"कुंजी छिपाएँ","act.copy":"कॉपी","act.retry":"पुनः प्रयास","act.view":"देखें","act.enable":"सक्षम करें","act.disable":"अक्षम करें","act.confirm":"पुष्टि करें","act.savesettings":"सेटिंग्स सहेजें","act.allsessions":"सभी सत्र",
"add.endpoint":"एंडपॉइंट जोड़ें","add.server":"सर्वर जोड़ें","add.profile":"प्रोफ़ाइल जोड़ें","add.subagent":"सबएजेंट जोड़ें","add.hook":"हुक जोड़ें","add.command":"कमांड जोड़ें","add.binding":"बाइंडिंग जोड़ें","add.skill":"स्किल जोड़ें","act.packs":"स्किल पैक","pack.none":"इस बिल्ड में कोई स्किल पैक शामिल नहीं है।","pack.install":"इंस्टॉल करें","pack.remove":"हटाएँ","pack.installAll":"सभी इंस्टॉल करें","pack.removeAll":"इंस्टॉल किए गए हटाएँ","pack.installed":"इंस्टॉल किए गए","pack.removed":"हटाए गए","pack.skipped":"छोड़े गए","act.newchat":"नई चैट",
"tbl.rows":"पंक्तियाँ","tbl.columns":"कॉलम","tbl.filter":"फ़िल्टर…","tbl.norows":"किसी भी पंक्ति में फ़िल्टर मेल नहीं खाते।","tbl.record":"रिकॉर्ड","tbl.records":"रिकॉर्ड","tbl.loading":"लोड हो रहा है…","tbl.failed":"लोड करने में विफल।","tbl.showing":"{n} में से {a}–{b} दिखा रहे हैं",
"toast.saved":"सहेजा गया","toast.deleted":"हटाया गया","toast.created":"बनाया गया","toast.copied":"क्लिपबोर्ड पर कॉपी किया गया","toast.nameReq":"नाम आवश्यक है","toast.exported":"निर्यात किया गया",
"modal.confirm":"कृपया पुष्टि करें",
"empty.endpoints":"अभी तक कोई एंडपॉइंट कॉन्फ़िगर नहीं है।","empty.mcp":"अभी तक कोई MCP सर्वर कॉन्फ़िगर नहीं है।","empty.prompts":"अभी तक कोई प्रॉम्प्ट प्रोफ़ाइल नहीं।","empty.subagents":"अभी तक कोई सबएजेंट परिभाषित नहीं।","empty.hooks":"कोई इवेंट हुक कॉन्फ़िगर नहीं।","empty.commands":"कोई कस्टम कमांड कॉन्फ़िगर नहीं।","empty.keybindings":"कोई कस्टम कीबाइंडिंग नहीं। डिफ़ॉल्ट लागू हैं।","empty.skills":"स्किल डायरेक्टरी में कोई स्किल नहीं मिली।","empty.sessions":"अभी तक कोई सहेजा गया सत्र नहीं।",
"home.default":"डिफ़ॉल्ट एंडपॉइंट","home.defaultHint":"जब कोई निर्दिष्ट न हो तब उपयोग होने वाला मॉडल।","home.env":"वातावरण","home.envHint":"यह सर्वर और इसका सक्रिय कॉन्फ़िगरेशन।","home.recent":"हाल के सत्र","home.quick":"त्वरित क्रियाएँ","home.version":"संस्करण","home.uptime":"अपटाइम","home.activePrompt":"सक्रिय प्रॉम्प्ट","home.auth":"प्रमाणीकरण","home.configDir":"कॉन्फ़िगरेशन डायरेक्टरी","home.authOn":"आवश्यक (बियरर टोकन)","home.authOff":"अक्षम","home.noDefault":"कोई डिफ़ॉल्ट एंडपॉइंट सेट नहीं है।","home.manageEp":"एंडपॉइंट प्रबंधित करें","home.msg":"संदेश",
"kpi.endpoints":"एंडपॉइंट","kpi.mcp":"MCP सर्वर","kpi.prompts":"प्रॉम्प्ट","kpi.subagents":"सबएजेंट","kpi.skills":"स्किल","kpi.hookscmds":"हुक और कमांड","kpi.keybindings":"कीबाइंडिंग","kpi.sessions":"सत्र","kpi.totalMsg":"कुल संदेश",
"quick.newchat":"नई चैट","quick.addep":"एंडपॉइंट जोड़ें","quick.sessions":"सत्र","quick.settings":"सेटिंग्स",
"ext.title":"बाहरी सेवाएँ","ext.hint":"docker/compose.yaml के ऑब्ज़र्वेबिलिटी टूल। क्रेडेंशियल स्थानीय विकास के डिफ़ॉल्ट हैं: स्टैक साझा करने से पहले इन्हें बदलें।","ext.on":"टेलीमेट्री निर्यात चालू है: {svc} के रूप में {ep} को रिपोर्ट कर रहा है।","ext.off":"टेलीमेट्री निर्यात बंद है। settings.json में observability.enabled सेट करें (या MUX_OBSERVABILITY_ENABLED=true), docker/compose.yaml शुरू करें और इन टूल को भरने के लिए mux पुनः आरंभ करें।","ext.open":"खोलें","ext.noauth":"लॉगिन नहीं","ext.grafana":"डैशबोर्ड (Mux फ़ोल्डर)","ext.prometheus":"मेट्रिक्स और अलर्ट नियम","ext.tempo":"ट्रेस API","ext.loki":"लॉग API","ext.scrape":"इस प्रक्रिया का Prometheus एंडपॉइंट",
"chat.endpoint":"एंडपॉइंट","chat.disclaimer":"mux निर्दिष्ट मॉडल का उपयोग कर रहा है। महत्वपूर्ण परिणाम सत्यापित करें।","chat.empty":"एक एंडपॉइंट चुनें और अपने मॉडल से चैट शुरू करें।",
"col.category":"श्रेणी","act.setcategory":"श्रेणी सेट करें…","sk.allcategories":"सभी श्रेणियाँ","sk.categoryhelp":"कोई श्रेणी चुनें या अपनी लिखें (kebab-case)। SKILL.md की श्रेणी इस्तेमाल करने के लिए खाली छोड़ें।","toast.categorySaved":"श्रेणी अपडेट हुई।","col.name":"नाम","col.adapter":"अडैप्टर","col.model":"मॉडल","col.auth":"प्रमाणीकरण","col.transport":"ट्रांसपोर्ट","col.target":"लक्ष्य","col.systemPrompt":"सिस्टम प्रॉम्प्ट","col.description":"विवरण","col.tools":"टूल","col.event":"इवेंट","col.command":"कमांड","col.blocking":"अवरोधक","col.commandId":"कमांड आईडी","col.chord":"कुंजी संयोजन","col.cmds":"कमांड","col.state":"स्थिति","col.title":"शीर्षक","col.updated":"अपडेट किया गया",
"tag.default":"डिफ़ॉल्ट","tag.active":"सक्रिय","tag.enabled":"सक्षम","tag.disabled":"अक्षम","tag.invalid":"अमान्य","tag.yes":"हाँ","tag.no":"नहीं",
"set.agent":"एजेंट","set.context":"संदर्भ","set.features":"विशेषताएँ","set.rest":"REST सर्वर","set.restReq":"पुनरारंभ आवश्यक",
"us.range":"अवधि","us.r.hour":"घंटा","us.r.day":"दिन","us.r.week":"सप्ताह","us.r.month":"महीना","us.r.quarter":"तिमाही","us.r.year":"वर्ष","us.r.all":"सभी","us.r.hour.tip":"पिछला घंटा","us.r.day.tip":"पिछले 24 घंटे","us.r.week.tip":"पिछले 7 दिन","us.r.month.tip":"पिछले 30 दिन","us.r.quarter.tip":"पिछले 13 सप्ताह","us.r.year.tip":"पिछले 52 सप्ताह","us.r.all.tip":"सारा रिकॉर्ड","us.t.calls":"कॉल","us.t.tokens":"टोकन","us.t.split":"{dim} के अनुसार टोकन","us.t.cost":"लागत","us.t.latency":"विलंबता","us.t.ttft":"TTFT","us.t.stream":"स्ट्रीमिंग","us.t.throughput":"थ्रूपुट","us.t.breakdown":"{dim} के अनुसार उपयोग","us.t.heatmap":"हीटमैप","us.dim":"समूह आधार","us.dim.tip":"टोकन और उपयोग चार्ट के समूह का आयाम","us.dim.model":"मॉडल","us.dim.endpoint":"एंडपॉइंट","us.dim.provider":"प्रदाता","us.dim.callkind":"कॉल प्रकार","us.other":"अन्य","us.s.succeeded":"सफल","us.s.failed":"विफल","us.s.prompt":"प्रॉम्प्ट","us.s.cached":"कैश्ड","us.s.output":"आउटपुट","us.s.cost":"लागत","us.errorRate":"त्रुटि दर","us.total":"कुल","us.calls":"कॉल","us.failures":"विफलता के कारण","us.hm.none":"कोई उपयोग नहीं","us.hm.less":"कम","us.hm.more":"अधिक","us.hm.quartile":"चतुर्थक के अनुसार रंग","us.hm.axes":"कॉलम: {cols} · पंक्तियाँ: {rows}","us.hm.x.5m":"5 मिनट (आरंभ)","us.hm.x.1h":"दिन का घंटा","us.hm.x.1d":"दिन","us.hm.x.halfday":"सप्ताह का दिन (पूर्वाह्न, अपराह्न)","us.hm.x.1w":"सप्ताह (आरंभ)","us.hm.x.month":"सप्ताह (महीने के अनुसार)","us.hm.x.period":"अवधि (आरंभ)","us.hm.y.minute":"कॉलम के आरंभ से मिनट","us.hm.y.minuteofhour":"घंटे का मिनट","us.hm.y.hours":"कॉलम के आरंभ से घंटे","us.hm.y.clock":"दिन का समय","us.hm.y.weekday":"सप्ताह का दिन","us.hm.y.week":"सप्ताह (आरंभ)","us.hm.y.weeks":"कॉलम के आरंभ से सप्ताह","us.hm.hint":"किसी सेल की कॉल नीचे देखने के लिए उस पर क्लिक करें।","us.noFailures":"इस अवधि में कोई विफलता नहीं।","us.empty":"इस अवधि में कोई उपयोग नहीं।","us.bd.line":"{tok} टोकन · {cost} · {calls} कॉल","us.drill":"कॉल {range}","us.drill.clear":"अंतराल फ़िल्टर हटाएँ","us.drill.hint":"किसी कॉलम की कॉल नीचे देखने के लिए उस पर क्लिक करें।","us.chart.aria":"{chart}: कॉलम चुनने के लिए बाएँ और दाएँ, उसकी कॉल देखने के लिए Enter दबाएँ।","us.t.by":"{dim} के अनुसार {metric}","us.metric":"मीट्रिक","us.metric.tip":"आयाम वाले चार्ट क्या मापते हैं: टोकन, कॉल या लागत","us.m.tokens":"टोकन","us.m.calls":"कॉल","us.m.cost":"लागत","us.mode.tip":"स्टैक्ड बार या हर सीरीज़ के लिए एक रेखा बनाएँ","us.mode.bars":"बार","us.mode.lines":"रेखाएँ","us.exp.csv":"CSV निर्यात करें","us.exp.csv.tip":"इस चार्ट का डेटा CSV फ़ाइल के रूप में डाउनलोड करें","us.exp.png":"PNG सहेजें","us.exp.png.tip":"इस चार्ट को PNG छवि के रूप में डाउनलोड करें","us.exp.none":"इस चार्ट में निर्यात करने के लिए कोई डेटा नहीं है।","us.exp.saved":"{file} डाउनलोड हुई",
"lang.label":"भाषा"
}
};
var LOCALE=(function(){try{return localStorage.getItem("mux.lang")||"en";}catch(e){return "en";}})();
if(!I18N[LOCALE])LOCALE="en";
function t(k,p){var s=(I18N[LOCALE]&&I18N[LOCALE][k]!=null)?I18N[LOCALE][k]:(I18N.en[k]!=null?I18N.en[k]:k);if(p)for(var x in p)s=(""+s).split("{"+x+"}").join(p[x]);return s;}
function viewTitle(v){var m={mcp:"vt.mcp",hooks:"vt.hooks",commands:"vt.commands"};return t(m[v]||("nav."+v));}
/* Reveal toggles for password and key fields. Each .pwreveal button sits in a .pwwrap beside its input;
   pwSync sets its icon and translated label from the input's current type, so applyI18n re-labels them. */
var PW_ICON={
 show:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12Z"/><circle cx="12" cy="12" r="3"/></svg>',
 hide:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9.9 4.24A9.1 9.1 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19"/><path d="M6.61 6.61A13.5 13.5 0 0 0 1 12s4 8 11 8a9.7 9.7 0 0 0 5.39-1.61"/><path d="M14.12 14.12a3 3 0 1 1-4.24-4.24"/><path d="M1 1l22 22"/></svg>'
};
function pwHtml(input,kind){return '<div class="pwwrap">'+input+'<button type="button" class="pwreveal" data-pw-kind="'+(kind||"password")+'"></button></div>';}
function pwSync(b){var inp=b.parentNode&&b.parentNode.querySelector("input");if(!inp)return;var shown=inp.type==="text";
  var lbl=t((shown?"act.hide":"act.show")+(b.getAttribute("data-pw-kind")==="key"?"Key":"Password"));
  b.title=lbl;b.setAttribute("aria-label",lbl);b.innerHTML=shown?PW_ICON.hide:PW_ICON.show;}
function pwSyncAll(root){var bs=(root||document).querySelectorAll(".pwreveal");for(var i=0;i<bs.length;i++)pwSync(bs[i]);}
function pwHide(id){var inp=document.getElementById(id);if(!inp||inp.type!=="text")return;inp.type="password";var b=inp.parentNode.querySelector(".pwreveal");if(b)pwSync(b);}
document.addEventListener("mousedown",function(ev){if(ev.target.closest&&ev.target.closest(".pwreveal"))ev.preventDefault();});
document.addEventListener("click",function(ev){var b=ev.target.closest&&ev.target.closest(".pwreveal");if(!b)return;ev.preventDefault();
  var inp=b.parentNode.querySelector("input");if(!inp)return;var pos=inp.value.length;inp.type=inp.type==="password"?"text":"password";pwSync(b);
  if(document.activeElement===inp){try{inp.setSelectionRange(pos,pos);}catch(e){}}});
function applyI18n(){
  var e=document.querySelectorAll("[data-i18n]"),i;for(i=0;i<e.length;i++)e[i].textContent=t(e[i].getAttribute("data-i18n"));
  var a=document.querySelectorAll("[data-i18n-title]");for(i=0;i<a.length;i++)a[i].title=t(a[i].getAttribute("data-i18n-title"));
  var b=document.querySelectorAll("[data-i18n-ph]");for(i=0;i<b.length;i++)b[i].placeholder=t(b[i].getAttribute("data-i18n-ph"));
  pwSyncAll();
  document.documentElement.lang=LOCALE;document.documentElement.dir=(LOCALE==="ar")?"rtl":"ltr";
}
function i18nRerender(){if(typeof applyAutoApproveUi==="function")applyAutoApproveUi();var act=document.querySelector(".nav-item.active");var v=act?act.getAttribute("data-view"):"home";el("viewTitle").textContent=viewTitle(v);document.title="mux · "+viewTitle(v);if(VIEW_LOADERS[v])VIEW_LOADERS[v]();else if(v==="chat")renderMessages();}
function setLocale(l){LOCALE=I18N[l]?l:"en";try{localStorage.setItem("mux.lang",LOCALE);}catch(e){}applyI18n();i18nRerender();}

var messages=[];
var busy=false;
var currentSessionId=null;
var currentModel="";

function el(id){return document.getElementById(id);}
function esc(s){return (s||"").replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;");}

function toast(msg,isErr){var t=el("toast");t.textContent=msg;t.className="toast show"+(isErr?" err":"");setTimeout(function(){t.className="toast";},2600);}

function api(path,method,body){
  return MUX_AUTH.then(function(){return fetch(BASE+path,{method:method||"GET",headers:{"Content-Type":"application/json"},body:body?JSON.stringify(body):undefined});})
    .then(function(r){return r.text().then(function(t){var j=null;try{j=t?JSON.parse(t):null;}catch(e){}
      if(r.status===401)muxSignInAgain();if(!r.ok){var m=(j&&j.Message)||(j&&j.message)||("HTTP "+r.status);var err=new Error(m);err.status=r.status;throw err;}return j;});});
}

/* minimal, safe markdown. Everything is escaped first; block elements (code fences, headings,
   lists, blockquotes, paragraphs) are emitted as real HTML so inline transforms and newline
   handling never leak into a code block. */
function splitRow(s){ var t=s.trim().replace(/^\|/,"").replace(/\|$/,""); return t.split("|").map(function(c){return c.trim();}); }
function inline(s){
  s=esc(s);
  s=s.replace(/`([^`]+)`/g,function(m,c){return "<code>"+c+"</code>";});
  s=s.replace(/\*\*([^*]+)\*\*/g,"<strong>$1</strong>");
  s=s.replace(/(^|[^*])\*([^*\n]+)\*/g,"$1<em>$2</em>");
  s=s.replace(/\[([^\]]+)\]\((https?:[^)\s]+)\)/g,'<a href="$2" target="_blank" rel="noopener">$1</a>');
  return s;
}
function md(text){
  var lines=(text||"").replace(/\r\n/g,"\n").split("\n");
  var html="",para=[],i=0;
  function flush(){ if(para.length){ html+="<p>"+para.map(inline).join("<br>")+"</p>"; para=[]; } }
  while(i<lines.length){
    var line=lines[i];
    /* fenced code block: opening ``` on its own line, contents verbatim, closing ``` */
    if(/^\s*```/.test(line)){
      flush(); i++;
      var code=[];
      while(i<lines.length && !/^\s*```/.test(lines[i])){ code.push(lines[i]); i++; }
      if(i<lines.length) i++;
      html+="<pre><code>"+esc(code.join("\n"))+"</code></pre>";
      continue;
    }
    if(/^\s*$/.test(line)){ flush(); i++; continue; }
    var h=line.match(/^(#{1,6})\s+(.*)$/);
    if(h){ flush(); var lv=h[1].length; html+="<h"+lv+">"+inline(h[2])+"</h"+lv+">"; i++; continue; }
    if(/^\s*[-*+]\s+/.test(line)){ flush(); html+="<ul>"; while(i<lines.length&&/^\s*[-*+]\s+/.test(lines[i])){ html+="<li>"+inline(lines[i].replace(/^\s*[-*+]\s+/,""))+"</li>"; i++; } html+="</ul>"; continue; }
    if(/^\s*\d+\.\s+/.test(line)){ flush(); html+="<ol>"; while(i<lines.length&&/^\s*\d+\.\s+/.test(lines[i])){ html+="<li>"+inline(lines[i].replace(/^\s*\d+\.\s+/,""))+"</li>"; i++; } html+="</ol>"; continue; }
    if(/^\s*>\s?/.test(line)){ flush(); var q=[]; while(i<lines.length&&/^\s*>\s?/.test(lines[i])){ q.push(lines[i].replace(/^\s*>\s?/,"")); i++; } html+="<blockquote>"+q.map(inline).join("<br>")+"</blockquote>"; continue; }
    /* GFM table: a header row containing a pipe, immediately followed by a --- separator row. */
    if(line.indexOf("|")>=0 && i+1<lines.length && /^\s*\|?\s*:?-{1,}:?\s*(\|\s*:?-{1,}:?\s*)+\|?\s*$/.test(lines[i+1])){
      flush();
      var header=splitRow(line); i+=2; var rows=[];
      while(i<lines.length && lines[i].indexOf("|")>=0 && !/^\s*$/.test(lines[i])){ rows.push(splitRow(lines[i])); i++; }
      html+='<table class="mdtable"><thead><tr>'+header.map(function(c){return "<th>"+inline(c)+"</th>";}).join("")+"</tr></thead><tbody>";
      rows.forEach(function(r){ html+="<tr>"+r.map(function(c){return "<td>"+inline(c)+"</td>";}).join("")+"</tr>"; });
      html+="</tbody></table>";
      continue;
    }
    para.push(line); i++;
  }
  flush();
  return html;
}

function fmtMs(n){ if(n==null||n<0)return "—"; return n>=1000?(n/1000).toFixed(2)+" s":n+" ms"; }
function statInfo(s){
  if(!s)return "";
  var rows=""
    +'<div class="r"><span>Time to first token</span><span>'+fmtMs(s.TtftMs)+'</span></div>'
    +'<div class="r"><span>Streaming time</span><span>'+fmtMs(s.StreamingMs)+'</span></div>'
    +'<div class="r"><span>Total time</span><span>'+fmtMs(s.TotalMs)+'</span></div>'
    +'<div class="r"><span>Input tokens</span><span>'+(s.InputTokens||0)+'</span></div>'
    +'<div class="r"><span>Output tokens</span><span>'+(s.OutputTokens||0)+'</span></div>'
    +'<div class="r"><span>Total tokens</span><span>'+(s.TotalTokens||0)+'</span></div>';
  return ' <i class="statinfo" tabindex="0" aria-label="Response telemetry">i<span class="stattip" role="tooltip">'+rows+'</span></i>';
}
// Position telemetry in the visible transcript, including its intersection with the browser viewport.
function statTooltipBounds(box,anchor,width,height){
  var gap=8;
  var left=Math.max(0,box.left)+gap,top=Math.max(0,box.top)+gap;
  var right=Math.max(left,Math.min(window.innerWidth,box.right)-gap);
  var bottom=Math.max(top,Math.min(window.innerHeight,box.bottom)-gap);
  width=Math.min(width,right-left);height=Math.min(height,bottom-top);
  var x=Math.max(left,Math.min(anchor.left,right-width));
  var y=anchor.top-gap-height;
  if(y<top)y=anchor.bottom+gap;
  y=Math.max(top,Math.min(y,bottom-height));
  return {left:x,top:y,width:width,height:height};
}
var statTooltipIcon=null;
function hideStatTooltip(){
  if(statTooltipIcon)statTooltipIcon.classList.remove("tip-open");
  statTooltipIcon=null;
}
function showStatTooltip(icon){
  var box=el("messages"),tip=icon&&icon.querySelector(".stattip");
  if(!box||!tip||!box.contains(icon))return;
  hideStatTooltip();
  var bounds=box.getBoundingClientRect();
  // client dimensions exclude the transcript scrollbar and border.
  bounds={left:bounds.left+box.clientLeft,top:bounds.top+box.clientTop,
    right:bounds.left+box.clientLeft+box.clientWidth,bottom:bounds.top+box.clientTop+box.clientHeight};
  var availableWidth=Math.min(window.innerWidth,bounds.right)-Math.max(0,bounds.left)-16;
  var availableHeight=Math.min(window.innerHeight,bounds.bottom)-Math.max(0,bounds.top)-16;
  if(availableWidth<32||availableHeight<32)return;
  tip.style.maxWidth=availableWidth+"px";
  tip.style.maxHeight=availableHeight+"px";
  var rect=statTooltipBounds(bounds,icon.getBoundingClientRect(),tip.offsetWidth,tip.offsetHeight);
  tip.style.left=rect.left+"px";tip.style.top=rect.top+"px";
  statTooltipIcon=icon;icon.classList.add("tip-open");
}
function wireStatTooltips(){
  var box=el("messages");
  box.addEventListener("mouseover",function(event){var icon=event.target.closest(".statinfo");if(icon&&icon!==statTooltipIcon)showStatTooltip(icon);});
  box.addEventListener("mouseout",function(event){if(statTooltipIcon&&!statTooltipIcon.contains(event.relatedTarget))hideStatTooltip();});
  box.addEventListener("focusin",function(event){var icon=event.target.closest(".statinfo");if(icon)showStatTooltip(icon);});
  box.addEventListener("focusout",hideStatTooltip);
  box.addEventListener("scroll",hideStatTooltip);
  window.addEventListener("resize",hideStatTooltip);
  window.addEventListener("scroll",function(event){if(!statTooltipIcon||!statTooltipIcon.contains(event.target))hideStatTooltip();},true);
}
function renderMessages(){
  var box=el("messages");
  if(messages.length===0){box.innerHTML='<div class="empty">'+esc(t("chat.empty"))+'</div>';return;}
  var html="";
  for(var i=0;i<messages.length;i++){
    var m=messages[i];
    if(m.displayOnly){html+='<div class="model-switch" role="status">'+esc(m.content)+'</div>';continue;}
    var think=(m.role==="assistant"&&m.thinking)?'<details class="think"'+(m.typing?' open':'')+'><summary>💭 '+esc(t("chat.thinking")||"Thinking")+'</summary><div class="think-body">'+esc(m.thinking).replace(/\n/g,"<br>")+'</div></details>':'';
    var body=m.typing?'<div class="thinking"><span></span><span></span><span></span></div>':(m.role==="assistant"?md(m.content):"<p>"+esc(m.content).replace(/\n/g,"<br>")+"</p>");
    var cp=(m.role==="assistant"&&!m.typing&&!m.local&&m.content)?'<button class="msgcopy" title="Copy response to the clipboard" onclick="copyMsg('+i+',this)">⧉</button>':'';
    var toolsHtml="";
    if(m.role==="assistant"&&m.tools&&m.tools.length){
      toolsHtml='<div class="tools">'+m.tools.map(function(tc){
        var icon=tc.status==="ok"?"✓":(tc.status==="fail"?"✗":"⚙");
        var cls=tc.status==="ok"?"ok":(tc.status==="fail"?"fail":"run");
        var ms=(tc.status!=="running"&&tc.ms)?' <span class="ms">'+tc.ms+' ms</span>':'';
        return '<div class="toolrow '+cls+'">'+icon+' '+esc(tc.name)+ms+'</div>';
      }).join("")+'</div>';
    }
    var inner=cp+think+toolsHtml+body;
    html+='<div class="msg '+m.role+'"><div class="bubble">'+inner+'</div>';
    if(m.role==="assistant"&&!m.typing&&(m.model||m.stats)){html+='<div class="meta">'+esc(m.model||"")+statInfo(m.stats)+'</div>';}
    html+='</div>';
  }
  box.innerHTML=html;
  box.scrollTop=box.scrollHeight;
}
function copyMsg(i,btn){var m=messages[i];if(!m||!m.content)return;copyText(m.content,btn);}

/* ---- conversations (persisted like the desktop/TUI: list, open, new, rename, delete, export) ---- */
function setChatTitle(x){var e=el("chatTitle");if(e)e.textContent=x||"";}
// Working-directory suggestions for a new conversation (recent session folders, then home). Any existing folder
// is accepted; an open conversation keeps the folder it started in, so the field locks while one is open.
function loadWorkspaces(){api("/v3.0/api/workspaces").then(function(r){var dl=el("cwdList");if(!dl)return;dl.innerHTML="";((r&&r.Items)||[]).forEach(function(w){var o=document.createElement("option");o.value=w.Path||"";o.label=w.Name||"";dl.appendChild(o);});}).catch(function(){});}
function setCwd(v,locked){var c=el("cwdInput");if(!c)return;c.value=v||"";c.disabled=!!locked;}
function loadConvos(){loadWorkspaces();api("/v3.0/api/sessions").then(function(r){renderConvos((r&&r.Items)||[]);}).catch(function(){renderConvos([]);});}
function highlightConvo(){Array.prototype.forEach.call(document.querySelectorAll("#convoList .convo-item"),function(row){row.classList.toggle("active",row.getAttribute("data-id")===currentSessionId);});}
// Multi-select over the conversation list: null when off, otherwise the set of selected ids plus the last
// clicked index (the anchor for a Shift-click range). Entered with the Select button or a Ctrl/Cmd-click.
var convoSel=null;
var _convoItems=[];
function renderConvos(items){
  var box=el("convoList");if(!box)return;
  items.sort(function(a,b){return String(b.UpdatedUtc||"").localeCompare(String(a.UpdatedUtc||""));});
  _convoItems=items;
  if(convoSel){var keep={};items.forEach(function(s){if(convoSel.ids[s.Id])keep[s.Id]=1;});convoSel.ids=keep;}
  if(!items.length){box.innerHTML='<div class="convo-empty">'+"No conversations yet."+'</div>';if(convoSel)exitConvoSelect();return;}
  var html="";
  for(var i=0;i<items.length;i++){var s=items[i];var act=(s.Id===currentSessionId)?" active":"";var sel=(convoSel&&convoSel.ids[s.Id]);
    html+='<div class="convo-item'+act+(sel?" selected":"")+'" data-id="'+esc(s.Id)+'" data-i="'+i+'">'
      +(convoSel?'<input type="checkbox" class="csel" tabindex="-1"'+(sel?" checked":"")+'>':'')
      +'<span class="ct" title="'+esc(s.Title||s.Id)+'">'+esc(s.Title||"Untitled")+'</span>'
      +'<button class="convo-menu" title="Actions">&#8942;</button></div>';
  }
  box.innerHTML=html;
  updateConvoSelBar();
  Array.prototype.forEach.call(box.querySelectorAll(".convo-item"),function(row){
    var id=row.getAttribute("data-id");var idx=parseInt(row.getAttribute("data-i"),10);
    row.addEventListener("click",function(e){
      if(convoSel){toggleConvoSel(idx,e.shiftKey);return;}
      if(e.ctrlKey||e.metaKey){enterConvoSelect();toggleConvoSel(idx,false);return;}
      var b=e.target.closest(".convo-menu");
      if(b){e.stopPropagation();openMenu(b,[
        {label:"Rename",run:function(){renameConvo(id);}},
        {label:"Export (Markdown)",run:function(){exportSe(id,"md");}},
        {label:"Export (HTML)",run:function(){exportSe(id,"html");}},
        {sep:true},
        {label:"Select",run:function(){enterConvoSelect();toggleConvoSel(idx,false);}},
        {label:"Delete",danger:true,run:function(){deleteConvo(id);}}
      ]);return;}
      openConvo(id);
    });
  });
}
function enterConvoSelect(){if(convoSel)return;convoSel={ids:{},last:-1};var a=document.querySelector(".convos");if(a)a.classList.add("selecting");renderConvos(_convoItems);}
function exitConvoSelect(){convoSel=null;var a=document.querySelector(".convos");if(a)a.classList.remove("selecting");renderConvos(_convoItems);}
// Toggle one row; with Shift, set every row between the last clicked one and this one to this row's new state.
function toggleConvoSel(idx,range){
  if(!convoSel||idx<0||idx>=_convoItems.length)return;
  var id=_convoItems[idx].Id;var on=!convoSel.ids[id];
  if(range&&convoSel.last>=0){var a=Math.min(convoSel.last,idx),b=Math.max(convoSel.last,idx);for(var i=a;i<=b;i++){if(on)convoSel.ids[_convoItems[i].Id]=1;else delete convoSel.ids[_convoItems[i].Id];}}
  else{if(on)convoSel.ids[id]=1;else delete convoSel.ids[id];}
  convoSel.last=idx;
  var rows=document.querySelectorAll("#convoList .convo-item");
  for(var j=0;j<rows.length;j++){var rid=rows[j].getAttribute("data-id");var s=!!convoSel.ids[rid];rows[j].classList.toggle("selected",s);var cb=rows[j].querySelector(".csel");if(cb)cb.checked=s;}
  updateConvoSelBar();
}
function selectedConvoIds(){return convoSel?Object.keys(convoSel.ids):[];}
function updateConvoSelBar(){
  var n=selectedConvoIds().length;var c=el("convoSelCount");if(c)c.textContent=n+" selected";
  var d=el("convoSelDelete");if(d)d.disabled=(n===0);
  var all=el("convoSelAll");if(all)all.textContent=(n>0&&n===_convoItems.length)?"None":"All";
}
function convoSelAll(){if(!convoSel)return;var everything=selectedConvoIds().length===_convoItems.length;convoSel.ids={};if(!everything)_convoItems.forEach(function(s){convoSel.ids[s.Id]=1;});convoSel.last=-1;renderConvos(_convoItems);}
function convoSelDelete(){var ids=selectedConvoIds();if(!ids.length)return;
  confirmModal("Delete "+ids.length+" conversation"+(ids.length===1?"":"s")+"? This cannot be undone.",function(){doDeleteMultiple(ids);});}
function deleteMultiple(){
  api("/v3.0/api/sessions").then(function(r){
    var items=(r&&r.Items)||[];
    if(!items.length){toast("No conversations to delete.");return;}
    items.sort(function(a,b){return String(b.UpdatedUtc||"").localeCompare(String(a.UpdatedUtc||""));});
    var rows=items.map(function(s){return '<label class="pickrow"><input type="checkbox" value="'+esc(s.Id)+'"><span>'+esc(s.Title||"Untitled")+'</span></label>';}).join("");
    var body='<div class="pickhead"><button type="button" class="btn secondary" id="pickAll">Select all</button><button type="button" class="btn secondary" id="pickNone">Select none</button></div><div class="picklist">'+rows+'</div>';
    openModal("Delete conversations",body,[
      {label:"Cancel"},
      {label:"Delete selected",danger:true,onClick:function(){
        var ids=Array.prototype.slice.call(document.querySelectorAll("#modalBody .picklist input:checked")).map(function(c){return c.value;});
        if(!ids.length){toast("Select at least one conversation.",true);return;}
        confirmModal("Delete "+ids.length+" conversation(s)? This cannot be undone.",function(){doDeleteMultiple(ids);});
      }}
    ],true);
    el("pickAll").addEventListener("click",function(){Array.prototype.forEach.call(document.querySelectorAll("#modalBody .picklist input"),function(c){c.checked=true;});});
    el("pickNone").addEventListener("click",function(){Array.prototype.forEach.call(document.querySelectorAll("#modalBody .picklist input"),function(c){c.checked=false;});});
  }).catch(function(e){toast(e.message,true);});
}
function doDeleteMultiple(ids){
  var ok=0,fail=0,done=0;
  ids.forEach(function(id){
    api("/v3.0/api/sessions?id="+encodeURIComponent(id),"DELETE").then(function(){ok++;},function(){fail++;}).then(function(){
      done++;if(done!==ids.length)return;
      if(ids.indexOf(currentSessionId)>=0)newChat();
      if(convoSel){convoSel=null;var a=document.querySelector(".convos");if(a)a.classList.remove("selecting");}
      loadConvos();notifySessionsChanged("");
      if(el("view-sessions")&&el("view-sessions").classList.contains("active"))loadSessions();
      var msg=(fail===0)?("Deleted "+ok+" conversation"+(ok===1?"":"s")+"."):("Deleted "+ok+", failed to delete "+fail+".");
      if(fail===0)toast(msg);
      else openModal("Completed with errors",'<p style="margin:0">'+esc(msg)+'</p>',[{label:"OK",primary:true}]);
    });
  });
}
function openConvo(id){
  api("/v3.0/api/sessions/detail?id="+encodeURIComponent(id)).then(function(d){
    messages=((d&&d.Messages)||[]).map(function(m){return {role:m.Role,content:m.Content,thinking:m.Reasoning||null,providerState:m.ProviderState||null,toolCalls:m.ToolCalls||null,toolCallId:m.ToolCallId||null,model:m.Model||(d&&d.Model)||"",stats:m.Stats||null,displayOnly:!!m.DisplayOnly};});
    currentSessionId=(d&&d.Id)||id;currentModel=(d&&d.Model)||"";
    if(d&&d.EndpointName){var sel=el("endpointSelect");if(sel){for(var i=0;i<sel.options.length;i++){if(sel.options[i].value===d.EndpointName){sel.selectedIndex=i;break;}}}}
    setChatTitle((d&&d.Title)||"");setCwd((d&&d.WorkingDirectory)||"",true);renderMessages();highlightConvo();
    watchConvo(currentSessionId);
  }).catch(function(e){toast(e.message,true);});
}
// Passive cross-surface sync: while a conversation is open, subscribe to its session on the hub. When a run
// finishes for it on ANOTHER surface (desktop, TUI, another browser), reload the transcript and list so new
// messages appear without a manual refresh. Enabled by default; disabled per conversation via "/mirror off".
var convoWatch=null;
function stopConvoWatch(){if(convoWatch){convoWatch._stop=true;try{convoWatch.close();}catch(e){}convoWatch=null;}}
// Reconnect the passive watch for a session if it's still the one we're viewing (covers a hub that wasn't
// ready when we first connected, or a dropped socket).
function reconnectWatch(id){ if(id===currentSessionId&&!mirrorDisabled[id]&&!convoWatch){ setTimeout(function(){ if(id===currentSessionId&&!mirrorDisabled[id]&&!convoWatch)watchConvo(id); },2000); } }
function watchConvo(id){
  stopConvoWatch();
  if(!id||mirrorDisabled[id]||typeof WebSocket==="undefined")return;
  var ws=muxSocket();
  convoWatch=ws;
  ws.onopen=function(){try{ws.send(JSON.stringify({action:"subscribe",sessionId:id}));}catch(e){}};
  ws.onerror=function(){};
  ws.onclose=function(){if(convoWatch===ws)convoWatch=null; if(!ws._stop)reconnectWatch(id);};
  ws.onmessage=function(m){
    var ev;try{ev=JSON.parse(m.data);}catch(e){return;}
    // React to a run finishing elsewhere OR a bare transcript change (an in-process surface's turn, or an
    // upsert) — both mean the persisted transcript for this session grew.
    if(!ev||(ev.eventType!=="run_completed"&&ev.eventType!=="transcript_changed"))return;
    // Ignore our own in-progress run (SSE already renders it and refreshes on done); only react to runs
    // completing elsewhere for the conversation we're viewing.
    reloadOpenTranscript(id);
  };
}
// Reload the open transcript from the shared store, polling until the persisted turn count actually grows
// (the producer persists slightly AFTER it signals, so a single fetch can read stale content). Shared by the
// session-scoped watch (transcript_changed / run_completed) and the global list watch (sessions_changed for
// the open conversation), so content lands even if only one of the two signals arrives.
function reloadOpenTranscript(id){
  if(busy||id!==currentSessionId)return;
  var before=messages.length,tries=0;
  function pull(){
    if(id!==currentSessionId)return;
    api("/v3.0/api/sessions/detail?id="+encodeURIComponent(id)).then(function(d){
      if(id!==currentSessionId)return;
      var msgs=((d&&d.Messages)||[]).map(function(mm){return {role:mm.Role,content:mm.Content,thinking:mm.Reasoning||null,providerState:mm.ProviderState||null,toolCalls:mm.ToolCalls||null,toolCallId:mm.ToolCallId||null,model:mm.Model||(d&&d.Model)||"",stats:mm.Stats||null,displayOnly:!!mm.DisplayOnly};});
      if(msgs.length>before||tries>=8){
        messages=msgs;setChatTitle((d&&d.Title)||"");renderMessages();loadConvos();
      }else{tries++;setTimeout(pull,400);}
    }).catch(function(){if(tries<8){tries++;setTimeout(pull,400);}});
  }
  setTimeout(pull,250);
}
function newChat(){stopConvoWatch();messages=[];currentSessionId=null;currentModel="";setChatTitle("");setCwd("",false);renderMessages();highlightConvo();var c=el("composer");if(c)c.focus();}
var modelSwitchSave=Promise.resolve();var deferredModelSwitchSave=false;
function recordModelSwitch(){
  var sel=el("endpointSelect");if(!sel.value||sel.value===selectedEndpointName)return;
  var option=sel.options[sel.selectedIndex];
  currentModel=option&&option.dataset.model||"";
  messages.push({role:"system",content:"Switched to endpoint "+sel.value+" ("+currentModel+")",displayOnly:true});
  renderMessages();
  if(busy)deferredModelSwitchSave=true;
  else{
    var history=messages.slice(),endpoint=sel.value,model=currentModel;
    modelSwitchSave=modelSwitchSave.then(function(){return persistConvo(history,endpoint,model);});
  }
  warmModel();
}
function persistConvo(history,endpoint,model){
  var real=(history||messages).filter(function(m){return !m.typing&&!m.local;});
  if(!real.length)return;
  var payload={Id:currentSessionId||"",Title:"",EndpointName:endpoint||el("endpointSelect").value||"",Model:model||currentModel||"",Messages:real.map(function(m){return {Role:m.role,Content:m.content,Reasoning:m.thinking||null,ProviderState:m.providerState||null,ToolCalls:m.toolCalls||null,ToolCallId:m.toolCallId||null,Model:m.model||null,Stats:m.stats||null,DisplayOnly:!!m.displayOnly};})};
  var session=currentSessionId;
  return api("/v3.0/api/sessions","PUT",payload).then(function(s){if(s&&s.Id&&currentSessionId===session){currentSessionId=s.Id;setChatTitle(s.Title||"");}loadConvos();notifySessionsChanged(s&&s.Id);}).catch(function(e){toast("Could not save conversation: "+e.message,true);});
}
function renameConvo(id){
  var cur="";var e=document.querySelector('#convoList .convo-item[data-id="'+id+'"] .ct');if(e)cur=e.getAttribute("title")||e.textContent;
  var val=window.prompt("Rename conversation",cur);if(val==null)return;val=val.trim();if(!val)return;
  api("/v3.0/api/sessions/detail?id="+encodeURIComponent(id)).then(function(d){
    var payload={Id:id,Title:val,EndpointName:(d&&d.EndpointName)||"",Model:(d&&d.Model)||"",Messages:((d&&d.Messages)||[]).map(function(m){return {Role:m.Role,Content:m.Content,Reasoning:m.Reasoning||null,ProviderState:m.ProviderState||null,ToolCalls:m.ToolCalls||null,ToolCallId:m.ToolCallId||null,Model:m.Model||null,Stats:m.Stats||null,DisplayOnly:!!m.DisplayOnly};})};
    return api("/v3.0/api/sessions","PUT",payload);
  }).then(function(s){if(id===currentSessionId&&s)setChatTitle(s.Title||"");loadConvos();notifySessionsChanged(id);}).catch(function(e){toast(e.message,true);});
}
function deleteConvo(id){
  confirmModal("Delete this conversation?",function(){
    api("/v3.0/api/sessions?id="+encodeURIComponent(id),"DELETE").then(function(){if(id===currentSessionId)newChat();loadConvos();notifySessionsChanged(id);toast("Deleted");}).catch(function(e){toast(e.message,true);});
  });
}
// Global conversation-list sync: a persistent subscription that refreshes the sidebar whenever the hub
// reports any list change (a run finishing anywhere, or a rename/delete on another surface). Reconnects.
var sessionsWatch=null;
function startSessionsWatch(){
  if(typeof WebSocket==="undefined"||sessionsWatch)return;
  var ws=muxSocket();
  sessionsWatch=ws;
  ws.onopen=function(){try{ws.send(JSON.stringify({action:"subscribe",all:true}));}catch(e){}};
  ws.onerror=function(){};
  ws.onclose=function(){if(sessionsWatch===ws)sessionsWatch=null;setTimeout(startSessionsWatch,3000);};
  ws.onmessage=function(m){var ev;try{ev=JSON.parse(m.data);}catch(e){return;}if(ev&&ev.eventType==="sessions_changed"){setTimeout(loadConvos,400);if(ev.sessionId&&ev.sessionId===currentSessionId){reloadOpenTranscript(currentSessionId);}}else if(ev&&(ev.eventType==="endpoints_changed"||ev.eventType==="config_changed")){onConfigEvent(ev);}};
}
function onConfigEvent(ev){/* endpoints_changed or config_changed from any writer (hand edits too): reload the picker, and the open admin view unless a form is open over it */var a=document.querySelector(".view.active"),v=a?a.id.replace("view-",""):"";if(ev.eventType==="endpoints_changed"){loadEndpoints();if(v!=="endpoints")return;}else if(["home","chat","sessions","usage","endpoints"].indexOf(v)>=0)return;if(el("modalOverlay").classList.contains("show"))return;if(VIEW_LOADERS[v])VIEW_LOADERS[v]();}
// Tell the hub this surface changed the list (rename/delete) so others refresh; refresh is only a fallback.
function notifySessionsChanged(id){ if(sessionsWatch&&sessionsWatch.readyState===1){try{sessionsWatch.send(JSON.stringify({action:"notify",sessionId:id||""}));}catch(e){}} }

var CHAT_HELP="**Chat commands**\n\n"+
"- `/?`, `/help` — show this list\n"+
"- `/new`, `/clear` — start a new conversation\n"+
"- `/context`, `/stats` — show the last turn's timing and tokens\n"+
"- `/mirror on|off` (or `/mirror <sessionId>`) — live-mirror a run happening on another surface (read-only)\n"+
"- `/usage` — open usage analytics\n"+
"- `/endpoints`, `/models` — manage model endpoints\n"+
"- `/mcp` — manage MCP servers\n"+
"- `/prompts` — manage prompt profiles\n"+
"- `/skills` — manage skills\n"+
"- `/subagents` — manage subagents\n"+
"- `/pricing` — edit model pricing\n"+
"- `/plugins`, `/hooks` — manage hooks\n"+
"- `/commands` — manage custom commands\n"+
"- `/keybindings` — edit keybindings\n"+
"- `/sessions` — browse saved sessions\n"+
"- `/settings` — open settings\n"+
"- `/<skill> <args>`: run a skill by name (for example `/code-review main`)";
function showChatStats(){
  var last=null;
  for(var i=messages.length-1;i>=0;i--){if(messages[i].role==="assistant"&&messages[i].stats){last=messages[i];break;}}
  if(!last){toast("No completed turns yet.",true);return;}
  var s=last.stats;
  var body="**Last turn**\n\n"+
    "- Model: `"+(last.model||currentModel||"—")+"`\n"+
    "- Time to first token: "+(s.TtftMs>=0?s.TtftMs+" ms":"—")+"\n"+
    "- Streaming: "+(s.StreamingMs||0)+" ms\n"+
    "- Total: "+(s.TotalMs||0)+" ms\n"+
    "- Tokens — in: "+(s.InputTokens||0)+", out: "+(s.OutputTokens||0)+", total: "+(s.TotalTokens||0);
  messages.push({role:"assistant",content:body,local:true});renderMessages();
}
var CHAT_COMMAND_VIEWS = {"usage": "usage", "endpoints": "endpoints", "endpoint": "endpoints", "models": "endpoints", "model": "endpoints", "mcp": "mcp", "mcps": "mcp", "prompt": "prompts", "prompts": "prompts", "skill": "skills", "skills": "skills", "subagent": "subagents", "subagents": "subagents", "agents": "subagents", "pricing": "pricing", "plugin": "hooks", "plugins": "hooks", "hooks": "hooks", "commands": "commands", "keys": "keybindings", "keybindings": "keybindings", "shortcuts": "keybindings", "sessions": "sessions", "settings": "settings"};
var CHAT_COMMAND_ACTIONS = ["?","help","menu","new","clear","context","stats","mirror"];
function handleChatCommand(text){
  var raw=text.trim();var sp=raw.search(/[ \t]/);var arg=sp>0?raw.slice(sp+1).trim():"";if(sp>0)raw=raw.slice(0,sp);
  var cmd=raw.slice(1).toLowerCase();
  if(cmd==="endpoint"&&arg){
    var select=el("endpointSelect");
    var option=Array.from(select.options).find(function(o){return o.value.toLowerCase()===arg.toLowerCase();});
    if(option){select.value=option.value;recordModelSwitch();}
    else{
      var composer=el("composer");composer.value="/endpoint "+arg;composer.setSelectionRange(composer.value.length,composer.value.length);composer.focus();chatCompletion.refresh();
      if(!MuxSlashCompletion.matchArgument(composer.value,composer.value.length,"endpoint",Array.from(select.options).map(function(o){return o.value;})).length)toast("Endpoint not found: "+arg,true);
    }
    return;
  }
  if(Object.prototype.hasOwnProperty.call(CHAT_COMMAND_VIEWS,cmd)){switchView(CHAT_COMMAND_VIEWS[cmd]);return;}
  switch(cmd){
    case "?": case "help": case "menu": messages.push({role:"assistant",content:CHAT_HELP,local:true});renderMessages();return;
    case "new": case "clear": newChat();return;
    case "context": case "stats": showChatStats();return;
    case "mirror": mirrorSession(text);return;
    default: expandSkillOrWarn(text);
  }
}
// "/<skill> args": ask the server to expand a user-invocable skill into its instructions and send that as the
// next message. Built-in dashboard commands above always win over a skill with the same name.
function expandSkillOrWarn(text){
  api("/v3.0/api/skills/expand","POST",{Input:text}).then(function(r){
    if(r&&r.Matched){toast("Running skill /"+r.Skill+(r.Arguments?" "+r.Arguments:""));el("composer").value=r.Prompt;sendChat();}
    else{toast("Unknown command: "+text+" (try /?)",true);}
  }).catch(function(){toast("Unknown command: "+text+" (try /?)",true);});
}
function sendChat(){
  if(busy)return;
  var text=el("composer").value.trim();
  var endpoint=el("endpointSelect").value;
  if(!text)return;
  // Chat slash commands are handled locally and never sent to the model.
  if(text.charAt(0)==="/"){el("composer").value="";el("composer").style.height="44px";handleChatCommand(text);return;}
  if(!endpoint){toast("No endpoint selected",true);return;}
  messages.push({role:"user",content:text});
  el("composer").value="";el("composer").style.height="44px";
  var typing={role:"assistant",content:"",typing:true};
  messages.push(typing);renderMessages();busy=true;el("sendBtn").textContent="■";el("sendBtn").title="Stop the response";el("sendBtn").style.background="#e5534b";
  var cwdEl=el("cwdInput");var cwd=(cwdEl&&!cwdEl.disabled)?cwdEl.value.trim():"";
  var payload={endpoint:endpoint,Id:currentSessionId||"",WorkingDirectory:cwd||null,AutoApproveTools:autoApproveActive(),messages:messages.filter(function(m){return !m.typing&&!m.local;}).map(function(m){return {role:m.role,content:m.content,displayOnly:!!m.displayOnly};})};
  modelSwitchSave.then(function(){payload.Id=currentSessionId||"";streamChat(payload,typing);});
}

var currentAbort=null;
var currentRunId=null;
var currentMirror=null;
function endChat(){busy=false;if(pendingApproval)pendingApproval("n");if(deferredModelSwitchSave){deferredModelSwitchSave=false;var history=messages.slice();modelSwitchSave=modelSwitchSave.then(function(){return persistConvo(history);});}currentAbort=null;currentRunId=null;if(currentMirror){try{currentMirror.close();}catch(e){}currentMirror=null;}el("sendBtn").textContent="➤";el("sendBtn").title="Send";el("sendBtn").style.background="";}
// Stop the in-flight response. Ask the server to cancel the run (so it actually stops server-side, not just
// in this browser), then abort the local stream and drop the incomplete turn (both the empty assistant
// bubble and the user prompt that started it) so the model history stays clean — matching the TUI/desktop.
function stopChat(){
  if(currentRunId){api("/v3.0/api/runs/"+encodeURIComponent(currentRunId)+"/cancel","POST").catch(function(){});}
  if(currentAbort){try{currentAbort.abort();}catch(e){}}
  if(currentMirror){try{currentMirror.close();}catch(e){}currentMirror=null;busy=false;endChat();toast("Mirror stopped");}
}
// Per-conversation mirror preference. Mirroring is ON by default; "/mirror off" disables it for the open
// conversation, "/mirror on" re-enables and attaches. A session id present in this set is disabled.
var mirrorDisabled={};
// Live-mirror another surface's run: subscribe to the WebSocket bridge by session id and render the canonical
// event envelope read-only. "/mirror on" / "/mirror off" toggle it for the open conversation; "/mirror
// <sessionId>" mirrors a specific one.
function mirrorSession(text){
  var arg="";var sp=(text||"").indexOf(" ");if(sp>0)arg=text.slice(sp+1).trim();
  if(arg.toLowerCase()==="off"){if(currentSessionId)mirrorDisabled[currentSessionId]=true;stopConvoWatch();if(currentMirror){try{currentMirror.close();}catch(e){}currentMirror=null;busy=false;endChat();}toast("Mirroring off for this conversation");return;}
  if(arg.toLowerCase()==="on"){if(currentSessionId)delete mirrorDisabled[currentSessionId];watchConvo(currentSessionId);toast("Mirroring on for this conversation");return;}
  if(busy){toast("Finish or stop the current run first",true);return;}
  if(typeof WebSocket==="undefined"){toast("This browser has no WebSocket support",true);return;}
  var id=arg||currentSessionId;
  if(!id){toast("Usage: /mirror <sessionId> (or open a conversation first)",true);return;}
  var ws=muxSocket();
  currentMirror=ws;
  var typing={role:"assistant",content:"",typing:true};
  messages.push(typing);renderMessages();busy=true;el("sendBtn").textContent="■";el("sendBtn").title="Stop mirroring";el("sendBtn").style.background="#e5534b";
  toast("Mirroring "+id+" (read-only)");
  ws.onopen=function(){try{ws.send(JSON.stringify({action:"subscribe",sessionId:id}));}catch(e){}};
  ws.onerror=function(){toast("Mirror connection error",true);};
  ws.onclose=function(){if(currentMirror===ws){typing.typing=false;renderMessages();endChat();}};
  ws.onmessage=function(m){
    var ev;try{ev=JSON.parse(m.data);}catch(e){return;}
    var t=ev&&ev.eventType;
    if(t==="error"){toast(String(ev.message||"mirror error"),true);return;}
    if(t==="assistant_text"){typing.typing=false;typing.content+=(ev.text||"");renderMessages();}
    else if(t==="assistant_thinking"){typing.thinking=(typing.thinking||"")+(ev.text||"");renderMessages();}
    else if(t==="tool_call_proposed"){if(!typing.tools)typing.tools=[];var tc=(ev.toolCall)||{};typing.tools.push({id:tc.id||"",name:tc.name||"",status:"running",ms:0});renderMessages();}
    else if(t==="tool_call_completed"){if(!typing.tools)typing.tools=[];var ok=ev.result&&ev.result.success;var found=null;for(var k=0;k<typing.tools.length;k++){if(typing.tools[k].id===ev.toolCallId){found=typing.tools[k];break;}}if(found){found.status=ok?"ok":"fail";found.ms=ev.elapsedMs||0;}else{typing.tools.push({id:ev.toolCallId||"",name:ev.toolName||"",status:ok?"ok":"fail",ms:ev.elapsedMs||0});}renderMessages();}
    else if(t==="run_completed"){typing.typing=false;renderMessages();toast("Mirrored run finished ("+(ev.status||"")+")");try{ws.close();}catch(e){}}
  };
}
function dropIncompleteTurn(typing){
  var i=messages.indexOf(typing);if(i>=0){messages.splice(i,1);if(i>0&&messages[i-1].role==="user")messages.splice(i-1,1);}
  renderMessages();
}

// Streams the assistant reply token-by-token over Server-Sent Events so the answer appears as it is
// produced, rather than all at once when the whole completion finishes.
function streamChat(payload,typing){
  var ac=(typeof AbortController!=="undefined")?new AbortController():null;
  currentAbort=ac;
  var opts={method:"POST",headers:{"Content-Type":"application/json","Accept":"text/event-stream"},body:JSON.stringify(payload)};
  if(ac)opts.signal=ac.signal;
  MUX_AUTH.then(function(){return fetch(BASE+"/v3.0/api/chat/stream",opts);}).then(function(res){
    if(res.status===401)muxSignInAgain();if(!res.ok||!res.body){
      return res.text().then(function(t){var j=null;try{j=t?JSON.parse(t):null;}catch(e){}throw new Error((j&&(j.Message||j.message))||("HTTP "+res.status));});
    }
    var reader=res.body.getReader();var dec=new TextDecoder();var buf="";
    function pump(){
      return reader.read().then(function(r){
        if(r.done){if(typing.typing){typing.typing=false;renderMessages();}endChat();return;}
        buf+=dec.decode(r.value,{stream:true});
        var idx;
        while((idx=buf.indexOf("\n\n"))>=0){var block=buf.slice(0,idx);buf=buf.slice(idx+2);handleSse(block,typing);}
        return pump();
      });
    }
    return pump();
  }).catch(function(e){
    if(e&&e.name==="AbortError"){dropIncompleteTurn(typing);endChat();toast("Stopped");return;}
    typing.typing=false;typing.content="⚠️ "+e.message;typing.role="assistant";renderMessages();toast(e.message,true);endChat();
  });
}

function handleSse(block,typing){
  var ev="message",data="";
  var lines=block.split("\n");
  for(var i=0;i<lines.length;i++){
    var line=lines[i];
    if(line.indexOf("event:")===0){ev=line.slice(6).trim();}
    else if(line.indexOf("data:")===0){data+=(data?"\n":"")+line.slice(5).replace(/^ /,"");}
  }
  if(!data)return;
  var parsed;try{parsed=JSON.parse(data);}catch(e){return;}
  if(ev==="run_accepted"){if(parsed&&parsed.runId){currentRunId=parsed.runId;}}
  else if(ev==="run_canceled"){typing.typing=false;dropIncompleteTurn(typing);endChat();toast("Stopped");}
  else if(ev==="assistant_thinking"){typing.thinking=(typing.thinking||"")+(parsed.text||"");renderMessages();}
  else if(ev==="tool_call_proposed"||ev==="tool_call_completed"){if(!typing.tools)typing.tools=[];var call=parsed.toolCall||{},done=ev==="tool_call_completed",id=done?parsed.toolCallId:call.id,st=done?(parsed.result&&parsed.result.success?"ok":"fail"):"running",tc=null;for(var k=0;k<typing.tools.length;k++){if(typing.tools[k].id===id){tc=typing.tools[k];break;}}if(tc){tc.status=st;tc.ms=parsed.elapsedMs||0;}else{typing.tools.push({id:id||"",name:(done?parsed.toolName:call.name)||"",status:st,ms:parsed.elapsedMs||0});}renderMessages();}
  else if(ev==="assistant_text"){typing.typing=false;typing.content+=(parsed.text||"");renderMessages();}
  else if(ev==="approval_requested"){handleApproval(parsed);}
  // The server persists the turn itself (server-authored, full-fidelity), so adopt the id it assigned and
  // refresh the list rather than PUTting the browser's flattened copy back over it.
  else if(ev==="turn_completed"){var s=parsed.stats;typing.typing=false;typing.content=parsed.content||typing.content;typing.model=parsed.model||"";typing.stats=s?{TtftMs:s.ttftMs,StreamingMs:s.streamingMs,TotalMs:s.totalMs,InputTokens:s.inputTokens,OutputTokens:s.outputTokens,TotalTokens:s.totalTokens}:null;if(typing.model)currentModel=typing.model;if(parsed.id){currentSessionId=parsed.id;var ce=el("cwdInput");if(ce)ce.disabled=true;}renderMessages();endChat();loadConvos();watchConvo(currentSessionId);}
  else if(ev==="error"&&!parsed.contractVersion){var msg=parsed.message||String(parsed);typing.typing=false;typing.content="⚠️ "+msg;renderMessages();toast(msg,true);endChat();}
}

// Auto-approve tools: a per-browser choice, offered only when the hub says this caller may approve tools at all
// (GET /v3.0/api/chat/capabilities). The hub enforces the same rule on every run, so a relayed request with
// remote approval turned off keeps denying tools even if a client sends AutoApproveTools.
var chatCaps={AutoApproveTools:false,Reason:""};
var autoApproveWanted=(function(){try{return localStorage.getItem("mux.autoApproveTools")==="1";}catch(e){return false;}})();
function autoApproveActive(){return !!(autoApproveWanted&&chatCaps.AutoApproveTools);}
function applyAutoApproveUi(){
  var box=el("autoApprove"),wrap=el("autoApproveWrap"),note=el("autoApproveNote");if(!box||!wrap)return;
  var allowed=!!chatCaps.AutoApproveTools;
  box.disabled=!allowed;box.checked=autoApproveActive();
  wrap.classList.toggle("disabled",!allowed);wrap.classList.toggle("on",autoApproveActive());
  var tip=allowed?t("chat.autoApprove.tip"):(chatCaps.Reason==="remote_approval_off"?t("chat.autoApprove.offRemote"):t("chat.autoApprove.offReadOnly"));
  wrap.title=tip;box.setAttribute("aria-label",t("chat.autoApprove"));
  if(note)note.hidden=!autoApproveActive();
}
function loadChatCapabilities(){
  api("/v3.0/api/chat/capabilities").then(function(c){chatCaps=c||{AutoApproveTools:false,Reason:""};applyAutoApproveUi();})
    .catch(function(){chatCaps={AutoApproveTools:false,Reason:""};applyAutoApproveUi();});
}
(function(){var b=el("autoApprove");if(b)b.addEventListener("change",function(){autoApproveWanted=el("autoApprove").checked;try{localStorage.setItem("mux.autoApproveTools",autoApproveWanted?"1":"0");}catch(e){}applyAutoApproveUi();});})();

// A mutating tool was proposed during an interactive web chat (server started with --allow-tools). Ask the
// user to approve or deny and POST the decision back so the blocked run can continue.
var pendingApproval=null;
function handleApproval(req){
  if(!req||!req.runId){return;}
  if(pendingApproval)pendingApproval("n");
  var dialog=document.createElement("dialog");
  dialog.style.cssText="max-width:640px;background:var(--bg);color:var(--text);border:1px solid #555;padding:24px";
  var title=document.createElement("h3");title.textContent="Allow mux to run "+(req.toolName||"a tool")+"?";dialog.appendChild(title);
  var args=document.createElement("pre");args.textContent=req.arguments||"";args.style.cssText="white-space:pre-wrap;max-height:40vh;overflow:auto";dialog.appendChild(args);
  var label=document.createElement("p");dialog.appendChild(label);
  var remaining=Math.max(0,req.toolAutoApproveSeconds||0)*1000,last=performance.now(),timer=null,resolved=false;
  function decide(value){
    if(resolved)return;resolved=true;clearInterval(timer);dialog.remove();if(pendingApproval===decide)pendingApproval=null;
    api("/v3.0/api/chat/approve","POST",{RunId:req.runId,ToolCallId:req.toolCallId,Decision:value}).catch(function(){});
  }
  [["Approve","y"],["Approve for session","always"],["Deny","n"]].forEach(function(item){var button=document.createElement("button");button.textContent=item[0];button.onclick=function(){decide(item[1]);};dialog.appendChild(button);});
  dialog.addEventListener("cancel",function(e){e.preventDefault();decide("n");});
  pendingApproval=decide;document.body.appendChild(dialog);dialog.showModal();
  function tick(){
    var now=performance.now(),elapsed=now-last;last=now;
    if(!busy){decide("n");return;}
    if(req.toolAutoApproveSeconds>0){
      if(!document.hidden)remaining-=elapsed;
      label.textContent="Auto-approve in "+Math.ceil(Math.max(0,remaining)/1000)+"s";
      if(remaining<=0)decide("y");
    }else{label.textContent="Automatic approval disabled";}
  }
  tick();timer=setInterval(tick,100);
}

function loadEndpoints(){
  api("/v3.0/api/endpoints").then(function(res){
    var items=(res&&res.Items)||[];var sel=el("endpointSelect");var prev=sel.value,keep=items.some(function(x){return x.Name===prev;});sel.innerHTML="";
    if(items.length===0){var o=document.createElement("option");o.textContent="(no endpoints configured)";o.value="";sel.appendChild(o);return;}
    items.forEach(function(ep){var o=document.createElement("option");o.value=ep.Name;o.dataset.model=ep.Model;o.textContent=ep.Name+"  ·  "+ep.Model;if(keep?ep.Name===prev:ep.IsDefault)o.selected=true;sel.appendChild(o);});
    warmModel();if(chatCompletion)chatCompletion.refresh();
  }).catch(function(e){toast("Failed to load endpoints: "+e.message,true);});
}

// Warm (load) the selected model so the first chat token is fast, and surface a small ready/unreachable
// status. Called when endpoints load, when the chat view opens, and whenever the endpoint is switched.
var selectedEndpointName="";
function warmModel(){
  var ep=el("endpointSelect");var st=el("modelStatus");
  if(!ep||!ep.value){if(st)st.textContent="";return;}
  selectedEndpointName=ep.value;
  if(st){st.textContent="⏳ loading…";st.className="model-status";}
  api("/v3.0/api/model/load","POST",{Endpoint:ep.value}).then(function(r){
    if(!st)return;
    if(r&&r.Ok){st.textContent="✓ ready";st.className="model-status ready";}
    else if(r&&r.Reachable){st.textContent="⚠ reachable";st.className="model-status warn";}
    else{st.textContent="✗ unreachable";st.className="model-status err";}
  }).catch(function(){if(st){st.textContent="✗ unreachable";st.className="model-status err";}});
}

function loadChat(){loadChatCapabilities();loadConvos();warmModel();startSessionsWatch();}

function loadSettings(){
  api("/v3.0/api/settings").then(function(s){
    el("s_defaultApprovalPolicy").value=s.DefaultApprovalPolicy;
    el("s_toolAutoApproveSeconds").value=s.ToolAutoApproveSeconds||0;
    el("s_maxAgentIterations").value=s.MaxAgentIterations;
    el("s_maxConcurrency").value=s.MaxConcurrency;
    el("s_defaultEnqueueBehavior").value=s.DefaultEnqueueBehavior;
    el("s_toolTimeoutMs").value=s.ToolTimeoutMs;
    el("s_processTimeoutMs").value=s.ProcessTimeoutMs;
    el("s_autoCompactEnabled").checked=s.AutoCompactEnabled;
    el("s_compactionStrategy").value=s.CompactionStrategy;
    el("s_compactionPreserveTurns").value=s.CompactionPreserveTurns;
    el("s_contextWarningThresholdPercent").value=s.ContextWarningThresholdPercent;
    el("s_largeFileMode").value=s.LargeFileMode;
    el("s_inlineThresholdBytes").value=s.InlineThresholdBytes;
    el("s_inlineContextWindowFraction").value=s.InlineContextWindowFraction;
    el("s_summaryChunkLines").value=s.SummaryChunkLines;
    el("s_summaryCacheEnabled").checked=s.SummaryCacheEnabled;
    el("s_summaryCacheRetentionDays").value=s.SummaryCacheRetentionDays;
    el("s_skillsEnabled").checked=s.SkillsEnabled;
    el("s_taskPlanningEnabled").checked=s.TaskPlanningEnabled;
    el("s_taskParallelismEnabled").checked=s.TaskParallelismEnabled;
    el("s_ignoreCertErrors").checked=s.IgnoreCertErrors;
    el("s_showBoundaryLines").checked=s.ShowBoundaryLines;
    el("s_rest_hostname").value=s.Rest.Hostname;
    el("s_rest_port").value=s.Rest.Port;
    el("s_rest_ssl").checked=s.Rest.Ssl;
    el("s_rest_corsAllowOrigin").value=s.Rest.CorsAllowOrigin;
    el("s_rest_apiKey").value="";pwHide("s_rest_apiKey");
    el("apiKeyState").textContent=s.Rest.ApiKeySet?"(set — leave blank to keep)":"(not set)";
    loadCloud();
  }).catch(function(e){toast("Failed to load settings: "+e.message,true);});
}

// Mux Cloud panel: status from the local hub, sign in (email and password are sent to Mux Cloud once; the
// password is never stored), sign out, and the remote tool approval switch.
function loadCloud(){
  api("/v3.0/api/cloud/status").then(function(st){
    // Translated label from the state key (Not signed in, Off, Connecting, Connected, Reconnecting, Signed out,
    // Removed) and a translated sentence for a known reason code; an unknown code shows the hub's English reason.
    var key=(st&&st.StateKey)||"not_signed_in";
    var b=el("cloud_status");b.textContent=I18N.en["cloud.state."+key]!=null?t("cloud.state."+key):((st&&st.StateLabel)||key);
    b.className="badge status"+(key==="connected"?" ok":(key==="connecting"||key==="reconnecting")?" warn":(key==="signed_out"||key==="removed")?" err":"");
    var code=(st&&st.ReasonCode)||"";
    var reason=(key==="not_signed_in"&&(!code||code==="not_signed_in"))?"":(code&&I18N.en["cloud.reason."+code]!=null?t("cloud.reason."+code):((st&&st.Reason)||""));
    if(key==="connected"&&st.MachineName)reason=st.MachineName+(st.LatencyMs!=null?" · "+Math.round(st.LatencyMs)+" ms":"");
    if(key==="reconnecting"&&st.RetryInSeconds!=null)reason+=(reason?" ":"")+"("+Math.round(st.RetryInSeconds)+" s)";
    el("cloud_reason").textContent=reason;
    return api("/v3.0/api/settings").then(function(s){
      var c=(s&&s.Cloud)||{};
      var signedIn=!!c.MachineSecretSet;
      el("cloud_signedIn").hidden=!signedIn;el("cloud_signedOut").hidden=signedIn;
      if(signedIn){
        el("cloud_account").textContent=c.AccountEmail||"";
        el("cloud_machine").textContent=(c.MachineName||"")+(c.MachineId?" ("+c.MachineId+")":"");
        el("cloud_remoteApproval").checked=c.AllowRemoteToolApproval!==false;
        el("cloud_open").href=c.ServerUrl||"https://app.usemux.ai";
      }else{
        if(!el("cloud_server").value)el("cloud_server").value=c.ServerUrl||"https://app.usemux.ai";
        if(!el("cloud_machineName").value)el("cloud_machineName").value=c.MachineName||(st&&st.MachineName)||"";
        if(!el("cloud_email").value)el("cloud_email").value=c.AccountEmail||"";
        cloudSignupUpdate();
      }
    });
  }).catch(function(){var b=el("cloud_status");b.textContent=t("cloud.state.unavailable");b.className="badge status err";el("cloud_reason").textContent="";});
}
function cloudSignupUrl(){var v=(el("cloud_server").value||"").trim()||"https://app.usemux.ai";return v.replace(/\/+$/,"")+"/signup";}
function cloudSignupText(){return t("cloud.createAccountAt",{url:cloudSignupUrl().replace(/^[a-z]+:\/\//i,"")});}
function cloudSignupUpdate(){var a=el("cloud_signup");if(!a)return;a.href=cloudSignupUrl();a.textContent=cloudSignupText();}
function cloudSignIn(){
  var email=el("cloud_email").value.trim(),pw=el("cloud_password").value;
  if(!email||!pw){toast(t("cloud.required"),true);return;}
  var btn=el("cloudSignInBtn");btn.disabled=true;btn.textContent=t("cloud.signingIn");
  api("/v3.0/api/cloud/login","POST",{Email:email,Password:pw,ServerUrl:el("cloud_server").value.trim()||null,MachineName:el("cloud_machineName").value.trim()||null})
    .then(function(){el("cloud_password").value="";pwHide("cloud_password");loadCloud();})
    .catch(function(e){toast(t("cloud.failed")+e.message+(e.status===401?" "+t("cloud.noAccount")+" "+cloudSignupText():""),true);})
    .finally(function(){btn.disabled=false;btn.textContent=t("cloud.signIn");});
}
function cloudSignOut(){
  api("/v3.0/api/cloud/logout","POST",{}).then(function(){loadCloud();}).catch(function(e){toast(e.message,true);});
}
function cloudSetRemoteApproval(on){
  api("/v3.0/api/settings").then(function(s){s.Cloud=s.Cloud||{};s.Cloud.AllowRemoteToolApproval=on;return api("/v3.0/api/settings","PUT",s);})
    .then(function(){toast(on?"Remote tool approval on":"Remote tool approval off");}).catch(function(e){toast(e.message,true);loadCloud();});
}
setInterval(function(){var v=el("view-settings");if(v&&v.offsetParent!==null)loadCloud();},5000);

function saveSettings(){
  var dto={
    DefaultApprovalPolicy:el("s_defaultApprovalPolicy").value,
    ToolAutoApproveSeconds:parseInt(el("s_toolAutoApproveSeconds").value,10)||0,
    MaxAgentIterations:parseInt(el("s_maxAgentIterations").value,10),
    MaxConcurrency:parseInt(el("s_maxConcurrency").value,10),
    DefaultEnqueueBehavior:el("s_defaultEnqueueBehavior").value,
    ToolTimeoutMs:parseInt(el("s_toolTimeoutMs").value,10),
    ProcessTimeoutMs:parseInt(el("s_processTimeoutMs").value,10),
    AutoCompactEnabled:el("s_autoCompactEnabled").checked,
    CompactionStrategy:el("s_compactionStrategy").value,
    CompactionPreserveTurns:parseInt(el("s_compactionPreserveTurns").value,10),
    ContextWarningThresholdPercent:parseInt(el("s_contextWarningThresholdPercent").value,10),
    LargeFileMode:el("s_largeFileMode").value,
    InlineThresholdBytes:parseInt(el("s_inlineThresholdBytes").value,10),
    InlineContextWindowFraction:parseFloat(el("s_inlineContextWindowFraction").value),
    SummaryChunkLines:parseInt(el("s_summaryChunkLines").value,10),
    SummaryCacheEnabled:el("s_summaryCacheEnabled").checked,
    SummaryCacheRetentionDays:parseInt(el("s_summaryCacheRetentionDays").value,10),
    SkillsEnabled:el("s_skillsEnabled").checked,
    TaskPlanningEnabled:el("s_taskPlanningEnabled").checked,
    TaskParallelismEnabled:el("s_taskParallelismEnabled").checked,
    IgnoreCertErrors:el("s_ignoreCertErrors").checked,
    ShowBoundaryLines:el("s_showBoundaryLines").checked,
    Rest:{
      Hostname:el("s_rest_hostname").value,
      Port:parseInt(el("s_rest_port").value,10),
      Ssl:el("s_rest_ssl").checked,
      CorsAllowOrigin:el("s_rest_corsAllowOrigin").value,
      ApiKey:el("s_rest_apiKey").value||null
    }
  };
  var btn=el("saveSettingsBtn");if(btn)btn.disabled=true;
  api("/v3.0/api/settings","PUT",dto).then(function(){toast("Settings saved");loadSettings();}).catch(function(e){toast(e.message,true);}).finally(function(){if(btn)btn.disabled=false;});
}

/* ================= reusable modal + table + form infra ================= */
var IC={
 edit:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"/></svg>',
 del:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 6h18"/><path d="M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"/></svg>',
 view:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12Z"/><circle cx="12" cy="12" r="3"/></svg>',
 dl:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><path d="M7 10l5 5 5-5"/><path d="M12 15V3"/></svg>',
 power:'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M18.4 6.6a9 9 0 1 1-12.8 0"/><path d="M12 2v10"/></svg>',
 reload:'<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><polyline points="23 4 23 10 17 10"/><polyline points="1 20 1 14 7 14"/><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"/></svg>'
};
/* Turn the text "Reload"/"Refresh" list buttons into compact icon buttons. Done in JS (not the static
   markup) so the icon is applied uniformly and the i18n pass can't overwrite it: data-i18n is removed so
   a later language switch won't restore the text label. The button id, handlers, and title tooltip are
   left intact, and the current label becomes the accessible name. */
function iconizeRefreshButtons(){
  Array.prototype.forEach.call(document.querySelectorAll("button"),function(b){
    var id=b.id||"";
    if(!(/_reload$/.test(id)||id==="usage_refresh"||id==="reloadSettingsBtn"))return;
    if(!b.getAttribute("aria-label"))b.setAttribute("aria-label",(b.textContent||"Reload").trim());
    b.removeAttribute("data-i18n");
    b.classList.remove("btn","secondary");
    b.classList.add("iconbtn","icononly");
    b.innerHTML=IC.reload;
  });
}
function openModal(title,bodyHtml,buttons,wide){
  el("modalTitle").textContent=title;el("modalBody").innerHTML=bodyHtml;pwSyncAll(el("modalBody"));
  el("modalBox").className="modal"+(wide?(wide===true?" wide":" "+wide):"");
  var foot=el("modalFoot");foot.innerHTML="";
  (buttons||[]).forEach(function(b){var btn=document.createElement("button");
    btn.className="btn"+(b.primary?"":" secondary")+(b.danger?" danger":"");btn.textContent=b.label;
    btn.addEventListener("click",b.onClick||closeModal);foot.appendChild(btn);});
  el("modalOverlay").classList.add("show");
}
function closeModal(){el("modalOverlay").classList.remove("show");el("modalBody").innerHTML="";}
function confirmModal(msg,onYes){openModal(t("modal.confirm"),'<p style="margin:0">'+esc(msg)+'</p>',
  [{label:t("act.cancel"),onClick:closeModal},{label:t("act.confirm"),primary:true,danger:true,onClick:function(){closeModal();onYes();}}]);}
function trim(x){return (""+x).trim();}
function fieldHtml(f){
  if(f.type==="section")return '<div class="form-section">'+esc(f.label)+'</div>';
  var id="f_"+f.id,sub=f.sub?' <span class="sub">'+esc(f.sub)+'</span>':'',inp,tall="";
  if(f.type==="checkbox")inp='<input type="checkbox" id="'+id+'">';
  else if(f.type==="textarea"||f.type==="lines"){inp='<textarea id="'+id+'" rows="'+(f.rows||4)+'"'+(f.placeholder?' placeholder="'+esc(f.placeholder)+'"':'')+'></textarea>';if(f.copy)inp='<div class="copywrap">'+inp+'<button type="button" class="copybtn icon fieldcopy" data-copy-target="'+id+'" title="'+esc(t("act.copyskill"))+'" aria-label="'+esc(t("act.copyskill"))+'">⧉</button></div>';tall=" tall";}
  else if(f.type==="select"){var o="";for(var i=0;i<f.options.length;i++)o+='<option>'+esc(f.options[i])+'</option>';inp='<select id="'+id+'">'+o+'</select>';}
  else if(f.type==="color")inp='<div class="colorfield"><input type="color" data-color-for="'+id+'" aria-label="'+esc(f.label)+'"><input type="text" id="'+id+'" placeholder="#rrggbb" spellcheck="false"></div>';
  else if(f.type==="multiselect"){var c="";for(var i=0;i<f.options.length;i++){var ov=f.options[i];c+='<label class="chip"><input type="checkbox" value="'+esc(ov)+'">'+esc(ov)+'</label>';}inp='<div class="chips" id="'+id+'">'+c+'</div>';tall=" tall";}
  else{inp='<input type="'+(f.type==="password"?"password":(f.type==="number"?"number":"text"))+'" id="'+id+'"'+(f.placeholder?' placeholder="'+esc(f.placeholder)+'"':'')+(f.step?' step="'+f.step+'"':'')+(f.tip?' title="'+esc(f.tip)+'"':'')+(f.list?' list="dl_'+f.id+'"':'')+(f.type==="password"?' autocomplete="off" spellcheck="false"':'')+'>';
    if(f.type==="password")inp=pwHtml(inp,f.reveal||"key");
    if(f.list){var dl="";for(var di=0;di<f.list.length;di++)dl+='<option value="'+esc(f.list[di])+'">';inp+='<datalist id="dl_'+f.id+'">'+dl+'</datalist>';}}
  var ttl=f.tip?' title="'+esc(f.tip)+'"':'';
  var full=f.full?" full":"";
  return '<div class="field'+tall+full+'" id="fw_'+f.id+'"'+ttl+'><label>'+esc(f.label)+sub+'</label>'+inp+'</div>';
}
function applyShowIf(fields){var vals=collectForm(fields);
  for(var i=0;i<fields.length;i++){var f=fields[i];if(f.type==="section"||!f.showIf)continue;var w=el("fw_"+f.id);if(w)w.style.display=f.showIf(vals)?"":"none";}}
function setFields(fields,vals){fields.forEach(function(f){var e=el("f_"+f.id);if(!e)return;var v=vals?vals[f.id]:undefined;
  if(f.type==="checkbox")e.checked=!!v;
  else if(f.type==="multiselect"){var arr=v||[];var bs=e.querySelectorAll("input[type=checkbox]");for(var j=0;j<bs.length;j++)bs[j].checked=arr.indexOf(bs[j].value)>=0;return;}
  else if(f.type==="csv"||f.type==="words")e.value=(v||[]).join(" ");
  else if(f.type==="lines")e.value=(v||[]).join("\n");
  else e.value=(v==null?"":v);
  if(f.disabled)e.disabled=true;});}
function collectForm(fields){var o={};fields.forEach(function(f){var e=el("f_"+f.id);if(!e)return;
  if(f.type==="checkbox")o[f.id]=e.checked;
  else if(f.type==="multiselect"){var out=[];var bs=e.querySelectorAll("input[type=checkbox]:checked");for(var j=0;j<bs.length;j++)out.push(bs[j].value);o[f.id]=out;}
  else if(f.type==="number"){var n=(""+e.value).trim();o[f.id]=(n===""?(f.nullable?null:0):parseFloat(n));}
  else if(f.type==="csv")o[f.id]=e.value.split(/[\s,]+/).map(trim).filter(Boolean);
  else if(f.type==="words")o[f.id]=e.value.split(/\s+/).map(trim).filter(Boolean);
  else if(f.type==="lines")o[f.id]=e.value.split(/\r?\n/).map(trim).filter(Boolean);
  else o[f.id]=trim(e.value);});return o;}
function formModal(title,fields,values,onSave,size,extraButtons){
  var h="";for(var i=0;i<fields.length;i++)h+=fieldHtml(fields[i]);
  openModal(title,h,(extraButtons||[]).concat([{label:t("act.cancel"),onClick:closeModal},{label:t("act.save"),primary:true,onClick:function(){onSave(collectForm(fields));}}]),size||true);
  setFields(fields,values);
  var cps=el("modalBody").querySelectorAll(".fieldcopy");for(var ci=0;ci<cps.length;ci++){cps[ci].addEventListener("click",function(){var tg=el(this.getAttribute("data-copy-target"));copyText(tg?tg.value:"",this);});}
  fields.forEach(function(f){if(f.type==="section")return;var e=el("f_"+f.id);if(e)e.addEventListener("change",function(){applyShowIf(fields);});});
  applyShowIf(fields);
  var first=el("modalBody").querySelector("input:not([disabled]),select:not([disabled]),textarea:not([disabled])");if(first)first.focus();
}
/* sortable + filterable + paginated data grid with a column picker. State persists per container across
   data reloads. Rows keep their original index so row-click edit and the row menu target the right item. */
var _grid={};
function gridState(cid){if(!_grid[cid])_grid[cid]={cols:[],rows:[],empty:null,sortCol:-1,sortDir:0,filters:{},hidden:{},page:1,pageSize:25,setup:false};return _grid[cid];}
function cellText(html){return (""+html).replace(/<[^>]*>/g,"").replace(/&amp;/g,"&").replace(/&lt;/g,"<").replace(/&gt;/g,">").replace(/&#39;/g,"'").replace(/&quot;/g,'"').trim();}
function gridItems(st){
  var items=[],i;for(i=0;i<st.rows.length;i++)items.push({r:st.rows[i],i:i});
  items=items.filter(function(it){for(var c=0;c<st.cols.length;c++){var f=(st.filters[c]||"").toLowerCase();if(!f)continue;if(cellText(st.cols[c].get(it.r,it.i)).toLowerCase().indexOf(f)<0)return false;}return true;});
  if(st.sortCol>=0&&st.sortDir!==0){var sc=st.sortCol,sd=st.sortDir;
    items.sort(function(a,b){var ta=cellText(st.cols[sc].get(a.r,a.i)),tb=cellText(st.cols[sc].get(b.r,b.i));
      var na=parseFloat(ta),nb=parseFloat(tb),cmp;
      if(!isNaN(na)&&!isNaN(nb)&&(""+na)===ta&&(""+nb)===tb)cmp=na-nb;else cmp=ta.localeCompare(tb,undefined,{numeric:true,sensitivity:"base"});
      return cmp*sd;});}
  return items;
}
function visCols(st){var v=[],c;for(c=0;c<st.cols.length;c++)if(c===0||!st.hidden[c])v.push(c);return v;}
function gridBody(st,vis){
  var items=gridItems(st),pages=Math.max(1,Math.ceil(items.length/st.pageSize));if(st.page>pages)st.page=pages;if(st.page<1)st.page=1;
  var slice=items.slice((st.page-1)*st.pageSize,st.page*st.pageSize);
  if(!items.length)return '<tr><td colspan="'+(vis.length+1)+'" class="norows">'+t("tbl.norows")+'</td></tr>';
  var h="",k,ci;for(k=0;k<slice.length;k++){var it=slice[k];h+='<tr data-row="'+it.i+'">';
    for(ci=0;ci<vis.length;ci++){var c=vis[ci];h+='<td'+(st.cols[c].mono?' class="mono"':'')+'>'+st.cols[c].get(it.r,it.i)+'</td>';}
    h+='<td class="actcell"><button class="rowmenu-btn" data-menu="'+it.i+'" title="Open the actions menu for this row (edit, duplicate, view JSON, delete)">&#8942;</button></td></tr>';}
  return h;
}
function gridBar(st,total){var pages=Math.max(1,Math.ceil(total/st.pageSize)),a=total?((st.page-1)*st.pageSize+1):0,b=Math.min(st.page*st.pageSize,total);
  var sizes=[10,25,50,100].map(function(n){return '<option'+(n===st.pageSize?' selected':'')+'>'+n+'</option>';}).join("");
  return '<span class="count">'+t("tbl.showing",{a:a,b:b,n:total})+'</span><span class="spacer"></span>'
    +'<label title="How many rows to show per page">'+t("tbl.rows")+' <select class="pgsize">'+sizes+'</select></label>'
    +'<button class="colbtn" data-cols title="Choose which columns are visible">'+t("tbl.columns")+'</button>'
    +'<span class="pager"><button class="pgbtn" data-pg="first" title="First page"'+(st.page<=1?" disabled":"")+'>«</button>'
    +'<button class="pgbtn" data-pg="prev" title="Previous page"'+(st.page<=1?" disabled":"")+'>‹</button>'
    +'<span style="padding:0 6px" title="Current page">'+st.page+' / '+pages+'</span>'
    +'<button class="pgbtn" data-pg="next" title="Next page"'+(st.page>=pages?" disabled":"")+'>›</button>'
    +'<button class="pgbtn" data-pg="last" title="Last page"'+(st.page>=pages?" disabled":"")+'>»</button></span>';
}
function gridDraw(cid){var st=gridState(cid),box=el(cid),vi,c;
  if(!st.rows.length){box.innerHTML='<div class="empty"><div class="eicon">'+((st.empty&&st.empty.icon)||"📭")+'</div><div>'+esc((st.empty&&st.empty.msg)||"Nothing configured yet.")+'</div>'+((st.empty&&st.empty.add)?'<button class="btn" data-add="1">'+esc(st.empty.add)+'</button>':'')+'</div>';return;}
  var vis=visCols(st),items=gridItems(st);
  var h='<div class="gridbar" id="'+cid+'_bar">'+gridBar(st,items.length)+'</div><div class="tablewrap"><table class="grid"><thead><tr class="hrow">';
  for(vi=0;vi<vis.length;vi++){c=vis[vi];var col=st.cols[c],arr=(st.sortCol===c)?(st.sortDir>0?"▲":(st.sortDir<0?"▼":"")):"";
    h+='<th scope="col" class="sortable"'+(col.w?' style="width:'+col.w+'"':'')+' data-sort="'+c+'"'+(st.sortCol===c?' aria-sort="'+(st.sortDir>0?"ascending":"descending")+'"':'')+' title="'+esc(col.tip||("Sort rows by "+col.h))+'">'+esc(col.h)+' <span class="sarrow">'+arr+'</span></th>';}
  h+='<th class="actcell" scope="col"></th></tr><tr class="frow">';
  for(vi=0;vi<vis.length;vi++){c=vis[vi];h+='<th><input class="fbox" data-fcol="'+c+'" placeholder="'+t("tbl.filter")+'" title="Type here to show only rows whose '+esc(st.cols[c].h)+' contains this text" value="'+esc(st.filters[c]||"")+'"></th>';}
  h+='<th class="actcell"></th></tr></thead><tbody id="'+cid+'_body">'+gridBody(st,vis)+'</tbody></table></div>';
  box.innerHTML=h;
}
function gridRefresh(cid){var st=gridState(cid),vis=visCols(st),items=gridItems(st);
  var bar=el(cid+"_bar");if(bar)bar.innerHTML=gridBar(st,items.length);
  var body=el(cid+"_body");if(body)body.innerHTML=gridBody(st,vis);}
function colMenu(cid){var st=gridState(cid),items=[];for(var c=1;c<st.cols.length;c++){(function(c){items.push({label:st.cols[c].h,check:!st.hidden[c],keepOpen:true,run:function(){st.hidden[c]=!st.hidden[c];try{localStorage.setItem("mux.cols."+cid,JSON.stringify(st.hidden));}catch(e){}gridDraw(cid);}});})(c);}return items;}
function gridSetup(cid){var st=gridState(cid);if(st.setup)return;st.setup=true;var box=el(cid);
  try{var sv=JSON.parse(localStorage.getItem("mux.cols."+cid)||"null");if(sv)st.hidden=sv;}catch(e){}
  box.addEventListener("click",function(e){
    var th=e.target.closest?e.target.closest("th[data-sort]"):null;
    if(th){var c=parseInt(th.getAttribute("data-sort"),10);if(st.sortCol===c)st.sortDir=(st.sortDir>0?-1:(st.sortDir<0?0:1));else{st.sortCol=c;st.sortDir=1;}if(st.sortDir===0)st.sortCol=-1;gridDraw(cid);return;}
    var pg=e.target.closest?e.target.closest("[data-pg]"):null;
    if(pg){var pages=Math.max(1,Math.ceil(gridItems(st).length/st.pageSize)),a=pg.getAttribute("data-pg");if(a==="first")st.page=1;else if(a==="prev")st.page=Math.max(1,st.page-1);else if(a==="next")st.page=Math.min(pages,st.page+1);else st.page=pages;gridRefresh(cid);return;}
    var cb=e.target.closest?e.target.closest("[data-cols]"):null;
    if(cb){e.stopPropagation();openMenu(cb,colMenu(cid));return;}
  });
  box.addEventListener("input",function(e){var f=e.target.closest?e.target.closest(".fbox"):null;if(f){st.filters[parseInt(f.getAttribute("data-fcol"),10)]=f.value;st.page=1;gridRefresh(cid);}});
  box.addEventListener("change",function(e){var s=e.target.closest?e.target.closest(".pgsize"):null;if(s){st.pageSize=parseInt(s.value,10)||25;st.page=1;gridRefresh(cid);}});
}
function renderGrid(cid,cols,rows,empty){var st=gridState(cid);st.cols=cols;st.rows=rows;st.empty=empty;gridSetup(cid);gridDraw(cid);}
function gridLoading(cid){var b=el(cid);if(b)b.innerHTML='<div class="empty"><div class="spinner"></div><div>'+t("tbl.loading")+'</div></div>';}
function gridError(cid,msg){var b=el(cid);if(b)b.innerHTML='<div class="empty"><div class="eicon">⚠️</div><div>'+esc(msg||t("tbl.failed"))+'</div><button class="btn" data-retry="'+cid+'">'+t("act.retry")+'</button></div>';}
var _reload={};
function fallbackCopy(t){var ta=document.createElement("textarea");ta.value=t;ta.style.position="fixed";ta.style.opacity="0";document.body.appendChild(ta);ta.select();try{document.execCommand("copy");}catch(e){}document.body.removeChild(ta);}
// The single shared copy helper used everywhere in the dashboard. Copies text (navigator.clipboard on a
// secure context, execCommand fallback on plain http / non-localhost) and briefly flips the button to a
// green checkmark (via the .ok class) instead of a toast, restoring its original content afterward.
function copyText(text,btn){var done=function(){if(btn){if(btn.getAttribute("data-flashing"))return;btn.setAttribute("data-orig",btn.innerHTML);btn.setAttribute("data-flashing","1");btn.innerHTML="✓";btn.classList.add("ok");setTimeout(function(){btn.innerHTML=btn.getAttribute("data-orig")||btn.innerHTML;btn.classList.remove("ok");btn.removeAttribute("data-flashing");btn.removeAttribute("data-orig");},1200);}else toast(t("toast.copied"));};
  if(navigator.clipboard&&navigator.clipboard.writeText&&window.isSecureContext){navigator.clipboard.writeText(text).then(done).catch(function(){fallbackCopy(text);done();});}else{fallbackCopy(text);done();}}
function viewJson(title,obj){var txt=JSON.stringify(obj,null,2);openModal(title,'<pre style="white-space:pre-wrap;margin:0;max-height:60vh">'+esc(txt)+'</pre>',[{label:t("act.copyjson"),onClick:function(){copyText(txt,this);}},{label:t("act.close"),primary:true,onClick:closeModal}],true);}
function dupOf(o,idf){var c=JSON.parse(JSON.stringify(o));if(idf)delete c[idf];c.IsDefault=false;delete c.ApiKey;delete c.ApiKeySet;delete c.AuthSecret;delete c.AuthSecretSet;return c;}
function busyModal(on){var f=el("modalFoot");if(!f)return;var bs=f.querySelectorAll("button");for(var i=0;i<bs.length;i++)bs[i].disabled=on;}
function fmtWhen(iso){if(!iso)return "";var d=new Date(iso);if(isNaN(d))return (""+iso);var s=Math.floor((Date.now()-d.getTime())/1000);var rel;if(s<60)rel="just now";else if(s<3600)rel=Math.floor(s/60)+"m ago";else if(s<86400)rel=Math.floor(s/3600)+"h ago";else rel=Math.floor(s/86400)+"d ago";return '<span title="'+esc(d.toISOString().replace("T"," ").slice(0,19)+" UTC")+'">'+esc(rel)+'</span>';}
/* ---- floating context menu (overlays table, clamped to viewport) ---- */
var _menuEl=null;
function closeMenu(){if(_menuEl){var b=_menuEl._anchor;if(b)b.classList.remove("open");_menuEl.remove();_menuEl=null;}}
function openMenu(anchor,items){
  closeMenu();
  var m=document.createElement("div");m.className="ctxmenu";m._anchor=anchor;anchor.classList.add("open");
  items.forEach(function(it){
    if(it.sep){var s=document.createElement("div");s.className="ctxsep";m.appendChild(s);return;}
    var b=document.createElement("button");
    b.className="ctxitem"+(it.danger?" danger":"")+(it.check!==undefined?" chk"+(it.check?" on":""):"");b.textContent=it.label;
    b.addEventListener("click",function(ev){ev.stopPropagation();
      if(it.keepOpen){it.run();b.classList.toggle("on");}else{closeMenu();it.run();}});
    m.appendChild(b);});
  m.style.visibility="hidden";document.body.appendChild(m);
  var r=anchor.getBoundingClientRect(),mw=m.offsetWidth,mh=m.offsetHeight,vw=window.innerWidth,vh=window.innerHeight,pad=8;
  var top=r.bottom+4;if(top+mh>vh-pad)top=Math.max(pad,r.top-mh-4);
  var left=r.right-mw;if(left+mw>vw-pad)left=vw-pad-mw;if(left<pad)left=pad;
  m.style.top=top+"px";m.style.left=left+"px";m.style.visibility="";
  _menuEl=m;
}
function wireTable(id,opts){
  if(opts.row)el(id).classList.add("rowclick");
  el(id).addEventListener("click",function(e){
    var mb=e.target.closest?e.target.closest("[data-menu]"):null;
    if(mb){e.stopPropagation();openMenu(mb,opts.menu(parseInt(mb.getAttribute("data-menu"),10)));return;}
    var ab=e.target.closest?e.target.closest("[data-add]"):null;
    if(ab){if(opts.add)opts.add();return;}
    if(opts.row){var tr=e.target.closest?e.target.closest("tr[data-row]"):null;if(tr)opts.row(parseInt(tr.getAttribute("data-row"),10));}
  });
}
function saveCollection(path,list,after){busyModal(true);api(path,"PUT",{Items:list}).then(function(r){after((r&&r.Items)||[]);toast(t("toast.saved"));}).catch(function(e){toast(e.message,true);}).finally(function(){busyModal(false);});}

/* ================= Endpoints ================= */
var _ep=[];
function loadEndpointsAdmin(){_reload["endpoints_list"]=loadEndpointsAdmin;gridLoading("endpoints_list");api("/v3.0/api/endpoints/detail").then(function(r){_ep=(r&&r.Items)||[];renderEp();}).catch(function(e){gridError("endpoints_list",e.message);});}
function renderEp(){renderGrid("endpoints_list",
  [{h:t("col.name"),get:function(e){return esc(e.Name)+(e.IsDefault?' <span class="tag on">'+t("tag.default")+'</span>':'')}},
   {h:t("col.adapter"),get:function(e){return esc(e.AdapterType)}},
   {h:t("col.model"),get:function(e){return esc(e.Model||"")}},
   {h:t("col.auth"),w:"60px",tip:"Whether an API key is stored for this endpoint (never shown)",get:function(e){return e.ApiKeySet?'🔑':'<span class="muted">—</span>'}}],
  _ep,{icon:"🔌",msg:t("empty.endpoints"),add:"+ "+t("add.endpoint")});}
function epIsOpenAiFamily(v){return v.AdapterType==="ollama"||v.AdapterType==="openai-compatible"||v.AdapterType==="vllm";}
function epUsesKey(v){return epIsOpenAiFamily(v)||v.AdapterType==="openai"||v.AdapterType==="xai"||v.AdapterType==="ollama-cloud"||v.AdapterType==="anthropic"||v.AdapterType==="gemini"||v.AdapterType==="azure-openai";}
function epUsesParamName(v){return epIsOpenAiFamily(v)&&(v.AuthPlacement==="header"||v.AuthPlacement==="query");}
function epHeadersToText(hs){return (hs||[]).map(function(h){return h.Key+":"+(h.Value?" "+h.Value:"");});}
function epTextToHeaders(lines){return (lines||[]).map(function(ln){var i=ln.indexOf(":");var k=(i<0?ln:ln.slice(0,i)).trim();var val=(i<0?"":ln.slice(i+1)).trim();return {Key:k,Value:val};}).filter(function(h){return h.Key;});}
function epFields(isEdit){return [
  {type:"section",label:"Connection"},
  {id:"Name",label:"Name",disabled:isEdit,tip:"A unique name you use to select this endpoint (e.g. with --endpoint). Cannot be changed after creation."},
  {id:"AdapterType",label:"Adapter type",type:"select",options:["ollama","ollama-cloud","xai","openai","openai-compatible","vllm","anthropic","gemini","azure-openai","vertex","bedrock"],tip:"Which backend protocol to speak. Determines the auth fields shown below and how the base URL is used."},
  {id:"BaseUrl",label:"Base URL",placeholder:"http://localhost:11434",tip:"The API root of the model server. Blank uses the provider's public API (for hosted adapters); required for Azure."},
  {type:"section",label:"Model & sampling"},
  {id:"Model",label:"Model",sub:"(Azure: deployment)",tip:"The model identifier sent to the backend. For Azure OpenAI this is the deployment name, not the model name."},
  {id:"MaxTokens",label:"Max tokens",type:"number",tip:"Upper bound on tokens the model may generate in a single response."},
  {id:"Temperature",label:"Temperature",type:"number",step:"0.1",tip:"Sampling randomness. Lower is more deterministic and focused; higher is more varied and creative."},
  {id:"ContextWindow",label:"Context window",type:"number",tip:"The model's total context size in tokens. mux uses this to decide when to compact conversation history."},
  {type:"section",label:"Behavior"},
  {id:"IsDefault",label:"Default endpoint",type:"checkbox",tip:"Use this endpoint automatically when none is specified. Only one endpoint can be the default."},
  {id:"TimeoutMs",label:"Timeout (ms)",type:"number",tip:"How long to wait for the backend to respond before failing the request, in milliseconds."},
  {id:"ToolAutoApproveSeconds",label:"Tool auto-approve seconds",sub:"(blank = global, 0 = off)",type:"number",nullable:true,tip:"Countdown while awaiting tool approval. Zero disables timed approval."},
  {id:"AutoApproveTools",label:"Auto-approve tools",type:"checkbox",tip:"When active, tool calls run without an approval prompt while this endpoint is selected (unless CLI flags override)."},
  {id:"ShowThinking",label:"Show thinking",type:"checkbox",tip:"Display the model's reasoning ('thinking') output separately from its answer, when the model produces it."},
  {id:"MaxAgentIterations",label:"Max agent iterations",sub:"(blank = global)",type:"number",nullable:true,tip:"Cap on model turns per run for this endpoint. Leave blank to inherit the global setting."},
  {type:"section",label:"Authentication"},
  {id:"AuthPlacement",label:"API key placement",type:"select",options:["bearer","header","query"],showIf:epIsOpenAiFamily,tip:"How the API key is sent for OpenAI-compatible endpoints: as an Authorization: Bearer header (default), a custom header, or a query-string parameter. Use header or query for services that don't accept bearer tokens."},
  {id:"ApiKey",label:"API key",type:"password",placeholder:"(unchanged)",showIf:epUsesKey,tip:"Secret key for this provider. Never shown; leave blank to keep the stored key unchanged. Supports ${VAR} environment references."},
  {id:"AuthParameterName",label:"Parameter name",placeholder:"x-api-key / key",showIf:epUsesParamName,tip:"The header name (header placement) or query-string parameter name (query placement) that carries the API key, e.g. x-api-key or key."},
  {id:"Region",label:"Region",sub:"(cloud region)",showIf:function(v){return v.AdapterType==="vertex"||v.AdapterType==="bedrock";},tip:"Cloud region hosting the model, e.g. us-central1 (Vertex) or us-east-1 (Bedrock)."},
  {id:"Project",label:"Project",sub:"(GCP project id)",showIf:function(v){return v.AdapterType==="vertex";},tip:"The Google Cloud project id that owns the Vertex AI resources."},
  {type:"section",label:"Custom headers"},
  {id:"HeadersText",label:"Headers",sub:"(Name: Value per line)",type:"lines",rows:3,showIf:epUsesKey,tip:"Extra HTTP headers sent with every request, one 'Name: Value' per line. For an existing header, leave the value blank to keep the stored one. Applied in addition to the API-key placement above."}];}
function openEp(i,prefill,onSaved){var isEdit=i>=0,e=isEdit?Object.assign({},_ep[i]):(prefill||{AdapterType:"ollama",MaxTokens:8192,Temperature:0.1,ContextWindow:32768,TimeoutMs:120000,AuthPlacement:"bearer"});
  e.HeadersText=epHeadersToText(e.Headers);
  formModal(isEdit?"Edit endpoint":"Add endpoint",epFields(isEdit),e,function(v){
    if(!v.Name){toast(t("toast.nameReq"),true);return;}
    if(v.AdapterType==="ollama-cloud"){v.BaseUrl="https://ollama.com";v.AuthPlacement="bearer";v.AuthParameterName="";}
    if(v.AdapterType==="xai"){v.BaseUrl=v.BaseUrl||"https://api.x.ai/v1";v.AuthPlacement="bearer";v.AuthParameterName="";}
    v.Headers=epTextToHeaders(v.HeadersText);delete v.HeadersText;
    var list=epSaveList(_ep,i,e,v);
    saveCollection("/v3.0/api/endpoints",list,function(items){_ep=items;closeModal();renderEp();loadEndpoints();if(onSaved)onSaved(v);});});}
// The list an add, edit, or duplicate saves. The id comes from what the form opened with: an edit keeps it, and a duplicate repeats
// the source id, which the server reads as a new copy that keeps the stored secrets. A default demotes every other endpoint.
function epSaveList(eps,i,e,v){if(e&&e.Id)v.Id=e.Id;var list=eps.slice();if(i>=0)list[i]=v;else list.push(v);if(v.IsDefault){for(var j=0;j<list.length;j++){if(list[j]!==v)list[j].IsDefault=false;}}return list;}
function epIndexByName(name){for(var i=0;i<_ep.length;i++){if(_ep[i]&&_ep[i].Name===name)return i;}return -1;}
function delEp(name){confirmModal('Delete endpoint "'+name+'"?',function(){
  api("/v3.0/api/endpoints?name="+encodeURIComponent(name),"DELETE").then(function(r){_ep=(r&&r.Items)||[];renderEp();toast("Deleted");loadEndpoints();}).catch(function(e){toast(e.message,true);});});}

/* ================= First-run setup wizard ================= */
/* Shown automatically when no endpoint names a model and setup has not been completed; re-runnable from the
   Endpoints toolbar. Reuses the adaptive endpoint form (openEp), the model-load probe (warmModel's route) for
   the connectivity check, and the chat composer for the first prompt. */
// The untouched first-run seed (ollama-local / qwen2.5-coder:7b) is present on every fresh install, so it must
// not count as user configuration when deciding whether to offer the setup wizard. Mirrors SettingsLoader.IsSeedEndpoint.
function epIsSeed(e){return e&&e.Name==="ollama-local"&&e.AdapterType==="ollama"&&e.Model==="qwen2.5-coder:7b"&&(""+(e.BaseUrl||"")).replace(/\/+$/,"")==="http://localhost:11434";}
function maybeStartWizard(){
  api("/v3.0/api/settings").then(function(s){
    if(s&&s.SetupCompleted)return;
    api("/v3.0/api/endpoints").then(function(r){
      var items=(r&&r.Items)||[];
      var hasUsable=items.some(function(e){return e&&e.Model&&(""+e.Model).trim().length>0&&!epIsSeed(e);});
      if(!hasUsable)startSetupWizard();
    }).catch(function(){});
  }).catch(function(){});
}
function startSetupWizard(){wizWelcome();}
function wizMarkComplete(then){
  api("/v3.0/api/settings").then(function(s){s=s||{};s.SetupCompleted=true;return api("/v3.0/api/settings","PUT",s);})
    .then(function(){if(then)then();})
    .catch(function(e){toast("Could not save setup state: "+e.message,true);if(then)then();});
}
function wizWelcome(){
  openModal("Welcome to mux",
    '<p style="margin:0 0 10px">Let’s get you set up. This quick wizard will:</p>'+
    '<ol style="margin:0 0 4px 18px;padding:0;line-height:1.7">'+
      '<li>Define your first endpoint (the model server mux talks to)</li>'+
      '<li>Check that it’s reachable</li>'+
      '<li>Send your first message</li>'+
    '</ol>',
    [{label:"Skip for now",onClick:function(){wizMarkComplete(closeModal);}},
     {label:"Set up now",primary:true,onClick:wizStepEndpoint}]);
}
function wizStepEndpoint(){switchView("endpoints");
  api("/v3.0/api/endpoints").then(function(r){
    var items=(r&&r.Items)||[];
    var prefill=(items.length===0)?{AdapterType:"ollama",MaxTokens:8192,Temperature:0.1,ContextWindow:32768,TimeoutMs:120000,AuthPlacement:"bearer",IsDefault:true}:null;
    openEp(-1,prefill,function(saved){wizStepValidate(saved);});
  }).catch(function(){openEp(-1,null,function(saved){wizStepValidate(saved);});});}
function wizStepValidate(saved){
  var name=(saved&&saved.Name)||"";
  openModal("Checking connectivity",'<p style="margin:0">⏳ Contacting '+esc(name)+'…</p>',[]);
  api("/v3.0/api/model/load","POST",{Endpoint:name}).then(function(r){
    var msg;
    if(r&&r.Ok)msg="✓ <b>"+esc(name)+"</b> is ready — the endpoint responded successfully.";
    else if(r&&r.Reachable)msg="⚠ <b>"+esc(name)+"</b> is reachable, but the validation request did not succeed. Normal chats may still work.";
    else msg="✗ <b>"+esc(name)+"</b> is unreachable. You can continue and fix the endpoint later.";
    wizShowValidateResult(saved,msg);
  }).catch(function(e){wizShowValidateResult(saved,"✗ Could not reach <b>"+esc(name)+"</b>: "+esc(e.message));});
}
function wizShowValidateResult(saved,msg){
  openModal("Checking connectivity",'<p style="margin:0">'+msg+'</p>',
    [{label:"Edit endpoint",onClick:function(){var idx=epIndexByName(saved&&saved.Name);if(idx>=0)openEp(idx,null,function(s2){wizStepValidate(s2);});else openEp(-1,saved,function(s2){wizStepValidate(s2);});}},
     {label:"Continue",primary:true,onClick:wizStepFirstPrompt}]);
}
function wizStepFirstPrompt(){
  wizMarkComplete(function(){
    closeModal();switchView("chat");loadEndpoints();
    setTimeout(function(){var c=el("composer");if(c)c.focus();},60);
    toast("You’re all set — type your first message and press Enter.");
  });
}

/* ================= MCP servers ================= */
var _mcp=[];
function loadMcp(){_reload["mcp_list"]=loadMcp;gridLoading("mcp_list");api("/v3.0/api/mcp-servers").then(function(r){_mcp=(r&&r.Items)||[];renderMcp();}).catch(function(e){gridError("mcp_list",e.message);});}
function renderMcp(){renderGrid("mcp_list",
  [{h:t("col.name"),get:function(s){return esc(s.Name)}},{h:t("col.transport"),get:function(s){return esc(s.Transport)}},
   {h:t("col.target"),mono:true,tip:"The launch command (stdio) or URL (http) mux connects to",get:function(s){return esc(s.Transport==="http"?(s.Url||""):(s.Command||"")+" "+((s.Args||[]).join(" ")))}},
   {h:t("col.auth"),w:"70px",tip:"The authentication scheme used to reach this MCP server",get:function(s){return s.AuthType==="none"?'<span class="muted">—</span>':esc(s.AuthType)}}],
  _mcp,{icon:"🧩",msg:t("empty.mcp"),add:"+ "+t("add.server")});}
function mcpFields(isEdit){return [
  {id:"Name",label:"Name",disabled:isEdit,tip:"A unique name for this MCP server. Cannot be changed after creation."},
  {id:"Transport",label:"Transport",type:"select",options:["stdio","http"],tip:"How mux connects: 'stdio' launches a local process; 'http' connects to a running HTTP MCP server."},
  {id:"Command",label:"Command",showIf:function(v){return v.Transport==="stdio";},tip:"The executable to launch for a stdio server (e.g. npx, python, or a binary path)."},
  {id:"Args",label:"Args",sub:"(space-sep)",type:"words",showIf:function(v){return v.Transport==="stdio";},tip:"Command-line arguments passed to the stdio command, separated by spaces."},
  {id:"Env",label:"Env",sub:"(KEY=VALUE per line)",type:"lines",rows:3,showIf:function(v){return v.Transport==="stdio";},tip:"Environment variables for the stdio process, one KEY=VALUE per line. Supports ${VAR} expansion."},
  {id:"Url",label:"URL",placeholder:"https://host/mcp",showIf:function(v){return v.Transport==="http";},tip:"The base URL of the HTTP MCP server to connect to."},
  {id:"McpPath",label:"MCP path",placeholder:"/mcp",showIf:function(v){return v.Transport==="http";},tip:"The streamable-HTTP MCP endpoint path on the server, usually /mcp."},
  {id:"AuthType",label:"Auth",type:"select",options:["none","bearer","apikey"],tip:"How to authenticate to an HTTP MCP server: none, a bearer token, or an API key in a custom header."},
  {id:"AuthHeader",label:"Auth header",placeholder:"X-API-Key",showIf:function(v){return v.AuthType==="apikey";},tip:"The header name the API key is sent in when using apikey auth."},
  {id:"AuthSecret",label:"Auth secret",type:"password",placeholder:"(unchanged)",showIf:function(v){return v.AuthType!=="none";},tip:"The bearer token or API-key value. Never shown; leave blank to keep the stored secret."}];}
function openMcp(i,prefill){var isEdit=i>=0,s=isEdit?_mcp[i]:(prefill||{Transport:"stdio",AuthType:"none",McpPath:"/mcp"});
  formModal(isEdit?"Edit MCP server":"Add MCP server",mcpFields(isEdit),s,function(v){
    if(!v.Name){toast(t("toast.nameReq"),true);return;}
    var list=_mcp.slice();if(isEdit)list[i]=v;else list.push(v);
    saveCollection("/v3.0/api/mcp-servers",list,function(items){_mcp=items;closeModal();renderMcp();});});}
function delMcp(name){confirmModal('Delete MCP server "'+name+'"?',function(){
  api("/v3.0/api/mcp-servers?name="+encodeURIComponent(name),"DELETE").then(function(r){_mcp=(r&&r.Items)||[];renderMcp();toast("Deleted");}).catch(function(e){toast(e.message,true);});});}

/* Validate: connect to one saved server and show the outcome. On failure the one-line cause (connection refused,
   host not found, HTTP 401, command not found) is followed by the diagnosis: URL, HTTP status, headers, response
   body, client error, or a stdio server's stderr. */
function validateMcp(name){var title=t("act.validate")+" · "+name;
  openModal(title,'<div class="muted">'+esc(t("mcp.val.running"))+'</div>',[{label:t("act.close"),primary:true,onClick:closeModal}],true);
  api("/v3.0/api/mcp-servers/validate","POST",{Name:name}).then(function(r){
    var ok=r&&r.Connected,html='<div style="margin-bottom:8px"><span class="pill" style="'+(ok?'':'background:color-mix(in srgb,var(--danger) 18%,transparent);color:var(--danger)')+'">'+esc(ok?t("mcp.val.connected"):t("mcp.val.failed"))+'</span> <span class="muted">'+esc((r&&r.Method)||"")+' · '+((r&&r.ElapsedMs)||0)+' ms</span></div>';
    var text="";
    if(ok){var tools=(r.Tools||[]);html+='<div><b>'+esc(t("mcp.val.tools"))+'</b> ('+tools.length+')</div><pre style="white-space:pre-wrap;margin:6px 0 0;max-height:50vh">'+esc(tools.join("\n"))+'</pre>';text=tools.join("\n");}
    else{text=(r&&r.Error||"")+(r&&r.Details?"\n"+r.Details:"");html+='<div style="color:var(--danger);font-weight:600;margin-bottom:6px">'+esc((r&&r.Error)||"")+'</div>'+(r&&r.Details?'<pre style="white-space:pre-wrap;margin:0;max-height:50vh">'+esc(r.Details)+'</pre>':'');}
    openModal(title,html,[{label:t("mcp.val.copy"),onClick:function(){copyText(text,this);}},{label:t("act.close"),primary:true,onClick:closeModal}],true);
  }).catch(function(e){openModal(title,'<div style="color:var(--danger)">'+esc(e.message)+'</div>',[{label:t("act.close"),primary:true,onClick:closeModal}],true);});}

/* ================= Prompts ================= */
var _pr=[];
function loadPrompts(){_reload["prompts_list"]=loadPrompts;gridLoading("prompts_list");api("/v3.0/api/prompts").then(function(r){_pr=(r&&r.Items)||[];renderPr();}).catch(function(e){gridError("prompts_list",e.message);});loadCatalog();}
function renderPr(){renderGrid("prompts_list",
  [{h:t("col.name"),get:function(p){return esc(p.Name)+(p.IsActive?' <span class="tag on">'+t("tag.active")+'</span>':'')}},
   {h:t("col.systemPrompt"),get:function(p){return esc((p.SystemPrompt||"").slice(0,80)||"(inherits default)")}}],
  _pr,{icon:"📝",msg:t("empty.prompts"),add:"+ "+t("add.profile")});}
function prFields(isEdit){return [{id:"Name",label:"Name",disabled:isEdit,tip:"A name for this prompt profile. Cannot be changed after creation."},{id:"IsActive",label:"Active",type:"checkbox",tip:"Make this the profile mux uses. Only one profile is active at a time."},
  {id:"SystemPrompt",label:"System prompt",sub:"(blank inherits)",type:"textarea",rows:14,tip:"Overrides the built-in system prompt for this profile. Leave blank to inherit the default prompt."},
  {id:"ToolsDisabledPrompt",label:"System prompt (tools disabled)",sub:"(blank inherits)",type:"textarea",rows:8,tip:"Used instead of the system prompt when the active endpoint does not support tools. Leave blank to inherit the default."},
  {id:"CompactionPrompt",label:"Compaction system prompt",sub:"(blank inherits)",type:"textarea",rows:6,tip:"The system prompt for the automatic history-compaction sidecar call. Leave blank to inherit the default."}];}
function openPr(i,prefill){var isEdit=i>=0,p=isEdit?_pr[i]:(prefill||{IsActive:false});
  formModal(isEdit?"Edit prompt profile":"Add prompt profile",prFields(isEdit),p,function(v){
    if(!v.Name){toast(t("toast.nameReq"),true);return;}
    var list=_pr.slice();if(isEdit)list[i]=v;else list.push(v);
    saveCollection("/v3.0/api/prompts",list,function(items){_pr=items;closeModal();renderPr();});},"xl");}
function delPr(i){var p=_pr[parseInt(i,10)];confirmModal('Delete prompt profile "'+(p?p.Name:"")+'"?',function(){
  var list=_pr.filter(function(x,ix){return ix!==parseInt(i,10);});
  saveCollection("/v3.0/api/prompts",list,function(items){_pr=items;renderPr();});});}

/* ---- Operational prompt catalog (the global, non-persona prompts) ---- */
var _cat=[];
function loadCatalog(){_reload["catalog_list"]=loadCatalog;gridLoading("catalog_list");api("/v3.0/api/prompts/catalog").then(function(r){_cat=(r&&r.Items)||[];
  _cat.sort(function(a,b){return a.Kind===b.Kind?(a.DisplayName<b.DisplayName?-1:(a.DisplayName>b.DisplayName?1:0)):(a.Kind<b.Kind?-1:1);});renderCat();}).catch(function(e){gridError("catalog_list",e.message);});}
function renderCat(){renderGrid("catalog_list",
  [{h:t("col.kind"),get:function(c){return esc(c.Kind)}},
   {h:t("col.name"),get:function(c){return esc(c.DisplayName)+(c.Overridden?' <span class="tag on">'+t("tag.custom")+'</span>':' <span class="tag">'+t("tag.default")+'</span>')}},
   {h:t("col.value"),get:function(c){return esc((c.Effective||"").replace(/\s+/g," ").slice(0,90))}}],
  _cat,{icon:"📝",msg:"All prompts use their defaults."});}
function openCat(i){var c=_cat[i];if(!c)return;
  if(!c.Editable){openModal(esc(c.DisplayName),'<p class="hint" style="margin:0 0 8px">'+esc(c.Description||"")+' '+esc(c.Scope==="Profile"?"Edited in the active profile above.":"")+'</p><pre style="white-space:pre-wrap;margin:0;max-height:60vh">'+esc(c.Effective||"")+'</pre>',[{label:t("act.close"),primary:true,onClick:closeModal}],true);return;}
  var ph=(c.Placeholders&&c.Placeholders.length)?(" Keep these placeholders: "+c.Placeholders.join(", ")+"."):"";
  formModal("Edit prompt · "+c.DisplayName,[{id:"Content",label:c.DisplayName,sub:c.Key,type:"textarea",rows:16,full:true,tip:(c.Description||"")+ph}],{Content:c.Effective},function(v){
    busyModal(true);api("/v3.0/api/prompts/catalog","PUT",{key:c.Key,content:v.Content}).then(function(){closeModal();loadCatalog();toast(t("toast.saved"));}).catch(function(e){toast(e.message,true);}).finally(function(){busyModal(false);});},"xl");}
function resetCat(i){var c=_cat[i];if(!c||!c.Editable)return;confirmModal('Reset "'+c.DisplayName+'" to its default?',function(){
  api("/v3.0/api/prompts/catalog","PUT",{key:c.Key,content:""}).then(function(){loadCatalog();toast(t("toast.saved"));}).catch(function(e){toast(e.message,true);});});}

/* ================= Subagents ================= */
var _sa=[];
function loadSubagents(){_reload["subagents_list"]=loadSubagents;gridLoading("subagents_list");api("/v3.0/api/subagents").then(function(r){_sa=(r&&r.Items)||[];renderSa();}).catch(function(e){gridError("subagents_list",e.message);});}
function renderSa(){renderGrid("subagents_list",
  [{h:t("col.name"),get:function(s){return esc(s.Name)}},{h:t("col.description"),get:function(s){return esc(s.Description||"")}},
   {h:t("col.tools"),mono:true,tip:"The tools this subagent is limited to (or inherit)",get:function(s){return esc((s.AllowedTools||[]).join(", ")||"(inherit)")}}],
  _sa,{icon:"🤖",msg:t("empty.subagents"),add:"+ "+t("add.subagent")});}
var TOOL_NAMES=["read_file","write_file","edit_file","multi_edit","delete_file","file_metadata","list_directory","manage_directory","glob","grep","run_process","web_retrieve","web_search"];
function saFields(isEdit){return [{id:"Name",label:"Name",disabled:isEdit,tip:"The name the model uses to delegate to this subagent via spawn_subagent. Cannot be changed after creation."},{id:"Description",label:"Description",tip:"A short summary of what this subagent does, shown to the model so it can pick the right one."},
  {id:"SystemPrompt",label:"System prompt",type:"textarea",rows:14,tip:"The instructions that define this subagent's behavior. It fully replaces the parent's system prompt for the isolated run."},
  {id:"EndpointName",label:"Endpoint",sub:"(blank inherits)",tip:"Run this subagent on a specific endpoint (e.g. a cheaper model). Blank inherits the parent's endpoint."},
  {id:"AllowedTools",label:"Allowed tools",sub:"(none selected = inherit all)",type:"multiselect",options:TOOL_NAMES,tip:"Restrict the subagent to these tools. Select none to let it use the same tools as the parent."},
  {id:"MaxIterations",label:"Max iterations",sub:"(blank inherits)",type:"number",nullable:true,tip:"Cap the subagent's model turns to keep a delegated task bounded. Blank inherits the parent's cap."}];}
function openSa(i,prefill){var isEdit=i>=0,s=isEdit?_sa[i]:(prefill||{});
  formModal(isEdit?"Edit subagent":"Add subagent",saFields(isEdit),s,function(v){
    if(!v.Name){toast(t("toast.nameReq"),true);return;}
    var list=_sa.slice();if(isEdit)list[i]=v;else list.push(v);
    saveCollection("/v3.0/api/subagents",list,function(items){_sa=items;closeModal();renderSa();});},"xl");}
function delSa(i){var s=_sa[parseInt(i,10)];confirmModal('Delete subagent "'+(s?s.Name:"")+'"?',function(){
  var list=_sa.filter(function(x,ix){return ix!==parseInt(i,10);});
  saveCollection("/v3.0/api/subagents",list,function(items){_sa=items;renderSa();});});}

/* ================= Hooks + custom commands ================= */
var _hooks={Hooks:[],Commands:[]};
function loadHooks(){_reload["hooks_list"]=loadHooks;_reload["cmds_list"]=loadHooks;gridLoading("hooks_list");gridLoading("cmds_list");api("/v3.0/api/hooks").then(function(r){_hooks={Hooks:(r&&r.Hooks)||[],Commands:(r&&r.Commands)||[]};renderHooks();}).catch(function(e){gridError("hooks_list",e.message);gridError("cmds_list",e.message);});}
function saveHooks(after){busyModal(true);api("/v3.0/api/hooks","PUT",_hooks).then(function(r){_hooks={Hooks:(r&&r.Hooks)||[],Commands:(r&&r.Commands)||[]};if(after)after();toast(t("toast.saved"));}).catch(function(e){toast(e.message,true);}).finally(function(){busyModal(false);});}
function renderHooks(){
  renderGrid("hooks_list",
    [{h:t("col.event"),get:function(h){return esc(h.Event)}},{h:t("col.command"),mono:true,get:function(h){return esc((h.Command||"")+" "+((h.Args||[]).join(" ")))}},
     {h:t("col.blocking"),w:"80px",tip:"Whether a non-zero exit vetoes the prompt (user-prompt-submit only)",get:function(h){return h.Blocking?'<span class="tag on">'+t("tag.yes")+'</span>':'<span class="muted">'+t("tag.no")+'</span>'}}],
    _hooks.Hooks,{icon:"🪝",msg:t("empty.hooks"),add:"+ "+t("add.hook")});
  renderGrid("cmds_list",
    [{h:t("col.name"),get:function(c){return "/"+esc(c.Name)}},{h:t("col.command"),mono:true,get:function(c){return esc((c.Command||"")+" "+((c.Args||[]).join(" ")))}},
     {h:t("col.description"),get:function(c){return esc(c.Description||"")}}],
    _hooks.Commands,{icon:"⚡",msg:t("empty.commands"),add:"+ "+t("add.command")});
}
function hookFields(){return [{id:"Name",label:"Name",sub:"(optional)",tip:"An optional label for this hook, shown in listings and notices."},
  {id:"Event",label:"Event",type:"select",options:["session-start","user-prompt-submit","session-end"],tip:"When the hook runs: at session start, when a prompt is submitted (vetoable), or at session end."},
  {id:"Command",label:"Command",tip:"The executable to run out-of-process when the event fires. The event payload is sent to it on stdin."},{id:"Args",label:"Args",sub:"(space-sep)",type:"words",tip:"Arguments passed to the command, separated by spaces."},
  {id:"Blocking",label:"Blocking (veto)",type:"checkbox",tip:"On user-prompt-submit, a non-zero exit from a blocking hook cancels the prompt. Ignored for other events."},{id:"TimeoutMs",label:"Timeout (ms)",type:"number",tip:"How long the hook may run before it is killed, in milliseconds."}];}
function openHook(i,prefill){var isEdit=i>=0,h=isEdit?_hooks.Hooks[i]:(prefill||{Event:"session-start",TimeoutMs:15000});
  formModal(isEdit?"Edit hook":"Add hook",hookFields(),h,function(v){if(!v.Command){toast("Command is required",true);return;}
    if(isEdit)_hooks.Hooks[i]=v;else _hooks.Hooks.push(v);saveHooks(function(){closeModal();renderHooks();});});}
function delHook(i){confirmModal("Delete this hook?",function(){_hooks.Hooks.splice(parseInt(i,10),1);saveHooks(renderHooks);});}
function cmdFields(){return [{id:"Name",label:"Name",sub:"(no slash)",tip:"The slash-command name, without the leading slash. Invoked in the shell as /name."},{id:"Description",label:"Description",tip:"A short description shown next to the command in the interactive menu."},
  {id:"Command",label:"Command",tip:"The executable to run out-of-process when the command is invoked. Its output is posted into the transcript."},{id:"Args",label:"Args",sub:"(space-sep)",type:"words",tip:"Arguments passed to the command, separated by spaces."},{id:"TimeoutMs",label:"Timeout (ms)",type:"number",tip:"How long the command may run before it is killed, in milliseconds."}];}
function openCmd(i,prefill){var isEdit=i>=0,c=isEdit?_hooks.Commands[i]:(prefill||{TimeoutMs:30000});
  formModal(isEdit?"Edit command":"Add command",cmdFields(),c,function(v){if(!v.Name||!v.Command){toast("Name and command are required",true);return;}
    if(isEdit)_hooks.Commands[i]=v;else _hooks.Commands.push(v);saveHooks(function(){closeModal();renderHooks();});});}
function delCmd(i){confirmModal("Delete this command?",function(){_hooks.Commands.splice(parseInt(i,10),1);saveHooks(renderHooks);});}

/* ================= Keybindings ================= */
var _kb=[];
function loadKeybindings(){_reload["keybindings_list"]=loadKeybindings;gridLoading("keybindings_list");api("/v3.0/api/keybindings").then(function(r){_kb=(r&&r.Items)||[];renderKb();}).catch(function(e){gridError("keybindings_list",e.message);});}
function renderKb(){renderGrid("keybindings_list",
  [{h:t("col.commandId"),mono:true,get:function(k){return esc(k.CommandId)}},{h:t("col.chord"),tip:"The key combination bound to the command (blank means unbound)",get:function(k){return k.Chord?esc(k.Chord):'<span class="muted">(unbound)</span>'}}],
  _kb,{icon:"⌨️",msg:t("empty.keybindings"),add:"+ "+t("add.binding")});}
var COMMAND_IDS=["mux.quit","mux.endpoint","mux.clear","mux.sidebar.toggle","mux.save","mux.export","mux.undo","mux.redo","mux.queue","mux.prompts","mux.mcp","mux.skills","mux.sessions","mux.tasks","mux.effort","mux.settings","mux.theme","mux.mouse","mux.borders","mux.thinking","mux.menu","mux.help"];
var KEY_NAMES=(function(){var a=["(none)"],i;for(i=97;i<=122;i++)a.push(String.fromCharCode(i));for(i=0;i<=9;i++)a.push(""+i);for(i=1;i<=12;i++)a.push("f"+i);["enter","escape","space","tab","backspace","delete","insert","home","end","pageup","pagedown","up","down","left","right"].forEach(function(k){a.push(k);});return a;})();
function parseChord(ch){var r={Ctrl:false,Alt:false,Shift:false,Key:"(none)"};if(!ch)return r;(""+ch).toLowerCase().split("+").forEach(function(p){p=p.trim();if(p==="ctrl"||p==="control")r.Ctrl=true;else if(p==="alt")r.Alt=true;else if(p==="shift")r.Shift=true;else if(p)r.Key=p;});return r;}
function buildChord(v){var parts=[];if(v.Ctrl)parts.push("ctrl");if(v.Alt)parts.push("alt");if(v.Shift)parts.push("shift");if(v.Key&&v.Key!=="(none)")parts.push(v.Key);return parts.join("+");}
function kbFields(isEdit,curId){var opts=COMMAND_IDS.slice();if(curId&&opts.indexOf(curId)<0)opts.unshift(curId);return [
  {id:"CommandId",label:"Command",type:"select",options:opts,disabled:isEdit,tip:"The mux command whose keyboard shortcut you are changing."},
  {id:"Ctrl",label:"Ctrl",type:"checkbox",tip:"Hold the Control key as part of the shortcut."},
  {id:"Alt",label:"Alt",type:"checkbox",tip:"Hold the Alt (Option) key as part of the shortcut."},
  {id:"Shift",label:"Shift",type:"checkbox",tip:"Hold the Shift key as part of the shortcut."},
  {id:"Key",label:"Key",type:"select",options:KEY_NAMES,tip:"The main key of the shortcut. Choose (none) to leave the command unbound."}];}
function openKb(i,prefill){var isEdit=i>=0,k=isEdit?_kb[i]:(prefill||{CommandId:"",Chord:""});
  var vals=parseChord(k.Chord);vals.CommandId=k.CommandId||COMMAND_IDS[0];
  formModal(isEdit?"Edit binding":"Add binding",kbFields(isEdit,k.CommandId),vals,function(v){
    if(!v.CommandId){toast("Pick a command",true);return;}
    var dto={CommandId:v.CommandId,Chord:buildChord(v)};
    var list=_kb.slice();if(isEdit)list[i]=dto;else list.push(dto);
    saveCollection("/v3.0/api/keybindings",list,function(items){_kb=items;closeModal();renderKb();});});}
function delKb(i){var k=_kb[parseInt(i,10)];confirmModal('Delete binding for "'+(k?k.CommandId:"")+'"?',function(){
  var list=_kb.filter(function(x,ix){return ix!==parseInt(i,10);});
  saveCollection("/v3.0/api/keybindings",list,function(items){_kb=items;renderKb();});});}

/* ================= Skills ================= */
var _sk=[],_skView=[],_skCat="",_skKnown=["git","review","testing","debugging","languages","frontend","mobile","devops","containers","kubernetes","cloud","infrastructure","security","data","docs","scaffolding","hygiene","workflow","loops","engineering","product","productivity","research","marketing","compliance","business","general"];
function loadSkCats(){api("/v3.0/api/skills/categories").then(function(r){if(r&&r.Known&&r.Known.length)_skKnown=r.Known;}).catch(function(){});}
function skCatOptions(){var sel=el("sk_cat");if(!sel)return;var seen={},cats=[];for(var i=0;i<_sk.length;i++){var c=_sk[i].Category||"general";if(!seen[c]){seen[c]=1;cats.push(c);}}
  cats.sort(function(a,b){var ia=_skKnown.indexOf(a),ib=_skKnown.indexOf(b);ia=ia<0?999:ia;ib=ib<0?999:ib;return ia!==ib?ia-ib:(a<b?-1:a>b?1:0);});
  if(_skCat&&!seen[_skCat])_skCat="";
  var h='<option value="">'+esc(t("sk.allcategories"))+'</option>';for(var j=0;j<cats.length;j++){var n=0;for(var k=0;k<_sk.length;k++)if((_sk[k].Category||"general")===cats[j])n++;h+='<option value="'+esc(cats[j])+'"'+(cats[j]===_skCat?" selected":"")+'>'+esc(cats[j])+' ('+n+')</option>';}
  sel.innerHTML=h;}
function loadSkills(){_reload["skills_list"]=loadSkills;gridLoading("skills_list");api("/v3.0/api/skills").then(function(r){_sk=(r&&r.Items)||[];renderSk();}).catch(function(e){gridError("skills_list",e.message);});}
function renderSk(){skCatOptions();_skView=_skCat?_sk.filter(function(s){return (s.Category||"general")===_skCat;}):_sk.slice();renderGrid("skills_list",
  [{h:t("col.name"),get:function(s){return esc(s.Name)+(s.Valid?"":' <span class="tag off">'+t("tag.invalid")+'</span>')}},
   {h:t("col.category"),w:"130px",tip:"The skill's category; * marks your own override (stored in skills.json, not SKILL.md)",get:function(s){return '<span class="tag">'+esc(s.Category||"general")+'</span>'+(s.CategoryOverridden?' *':'')}},
   {h:t("col.description"),get:function(s){return esc(s.Description||"")}},
   {h:t("col.cmds"),w:"60px",tip:"How many runnable commands this skill defines",get:function(s){return ""+s.Commands}},
   {h:t("col.state"),w:"90px",tip:"Whether the skill is enabled and offered to the model",get:function(s){return s.Enabled?'<span class="tag on">'+t("tag.enabled")+'</span>':'<span class="tag off">'+t("tag.disabled")+'</span>'}}],
  _skView,{icon:"🛠️",msg:t("empty.skills"),add:"+ "+t("add.skill")});}
function catSk(name){var s=null;for(var i=0;i<_sk.length;i++)if(_sk[i].Name===name)s=_sk[i];if(!s)return;
  formModal(t("act.setcategory").replace("…","")+" · "+name,[{id:"Category",label:t("col.category"),list:_skKnown,tip:t("sk.categoryhelp"),placeholder:s.FileCategory||"general"}],{Category:s.CategoryOverridden?s.Category:""},function(v){saveSkCat(name,v.Category,function(){closeModal();});});}
function saveSkCat(name,cat,after){api("/v3.0/api/skills/category","PUT",{Id:name,Category:cat?cat:null}).then(function(u){for(var i=0;i<_sk.length;i++)if(_sk[i].Name===name&&u)_sk[i]=u;renderSk();if(after)after();toast(t("toast.categorySaved"));}).catch(function(e){toast(e.message,true);});}
function toggleSk(name){var s=null;for(var i=0;i<_sk.length;i++)if(_sk[i].Name===name)s=_sk[i];if(!s)return;
  api("/v3.0/api/skills/enabled","PUT",{Id:name,Enabled:!s.Enabled}).then(function(r){_sk=(r&&r.Items)||[];renderSk();}).catch(function(e){toast(e.message,true);});}
function viewSk(name){api("/v3.0/api/skills/detail?id="+encodeURIComponent(name)).then(function(s){
  openModal(s.Name+" · SKILL.md",'<pre style="white-space:pre-wrap;margin:0;max-height:60vh">'+esc(s.Body||"(empty)")+'</pre>',[{label:t("act.copyskill"),onClick:function(){copyText(s.Body||"",this);}},{label:t("act.edit"),onClick:function(){openSk(s.Name);}},{label:t("act.close"),primary:true,onClick:closeModal}],true);}).catch(function(e){toast(e.message,true);});}
function skEditor(name,body,isEdit,cat){var cat0=cat||"";
  formModal(isEdit?("Edit skill · "+name):"Create skill",
    [{id:"Name",label:"Name",disabled:isEdit,sub:"(folder id)",tip:"The skill's unique folder id (letters, digits, dashes). Cannot be changed after creation."},
     {id:"Category",label:t("col.category"),list:_skKnown,tip:t("sk.categoryhelp")},
     {id:"Body",label:"SKILL.md",type:"textarea",rows:20,copy:true,tip:"The full SKILL.md source: YAML frontmatter (name, description, commands) followed by the skill instructions."}],
    {Name:name,Body:body,Category:cat0},function(v){
      if(!v.Name){toast(t("toast.nameReq"),true);return;}
      var catChanged=(v.Category||"")!==cat0;
      if(isEdit){api("/v3.0/api/skills/body","PUT",{Id:name,Body:v.Body}).then(function(r){_sk=(r&&r.Items)||[];closeModal();renderSk();toast(t("toast.saved"));if(catChanged)saveSkCat(name,v.Category);}).catch(function(e){toast(e.message,true);});}
      else{api("/v3.0/api/skills","POST",{Name:v.Name,Body:v.Body}).then(function(r){_sk=(r&&r.Items)||[];closeModal();renderSk();toast(t("toast.created"));if(v.Category)saveSkCat(v.Name,v.Category);}).catch(function(e){toast(e.message,true);});}
    },"xl",[{label:t("act.copyskill"),onClick:function(){var b=el("f_Body");copyText(b?b.value:body,this);}}]);}
function openPacks(){api("/v3.0/api/skills/packs").then(function(r){var ps=(r&&r.Items)||[];var h=ps.length?'<table class="grid"><tbody>'+ps.map(function(p){return '<tr><td><b>'+esc(p.Title)+'</b> <code>'+esc(p.Id)+'</code><div style="color:var(--muted);font-size:12px">'+esc(p.Description)+'</div></td><td>'+p.InstalledCount+'/'+p.SkillCount+'</td><td><button type="button" class="btn secondary pk-open" data-pack="'+esc(p.Id)+'">'+esc(t("act.view"))+'</button></td></tr>';}).join("")+'</tbody></table>':'<p>'+esc(t("pack.none"))+'</p>';openModal(t("act.packs"),h,[{label:t("act.close"),primary:true,onClick:closeModal}],true);var bs=el("modalBody").querySelectorAll(".pk-open");for(var i=0;i<bs.length;i++)bs[i].addEventListener("click",function(){openPack(this.getAttribute("data-pack"));});}).catch(function(e){toast(e.message,true);});}
function openPack(id){api("/v3.0/api/skills/packs/"+encodeURIComponent(id)).then(function(p){var rows=(p.Skills||[]).map(function(s){return '<tr><td><code>'+esc(s.Id)+'</code><div style="color:var(--muted);font-size:12px">'+esc(s.Description)+'</div></td><td>'+esc(s.Category||"")+'</td><td><button type="button" class="btn'+(s.Installed?' secondary':'')+' pk-skill" data-skill="'+esc(s.Id)+'" data-installed="'+(s.Installed?'1':'0')+'">'+esc(s.Installed?t("pack.remove"):t("pack.install"))+'</button></td></tr>';}).join("");openModal(p.Title+" \u00b7 "+p.InstalledCount+"/"+p.SkillCount,'<div style="color:var(--muted);font-size:12px;margin-bottom:8px">'+esc(p.Description)+(p.License?' \u00b7 '+esc(p.License):'')+'</div><table class="grid"><tbody>'+rows+'</tbody></table>',[{label:t("pack.installAll"),onClick:function(){packAct("install",id,null);}},{label:t("pack.removeAll"),onClick:function(){packAct("remove",id,null);}},{label:t("act.close"),primary:true,onClick:closeModal}],true);var bs=el("modalBody").querySelectorAll(".pk-skill");for(var i=0;i<bs.length;i++)bs[i].addEventListener("click",function(){packAct(this.getAttribute("data-installed")==="1"?"remove":"install",id,this.getAttribute("data-skill"));});}).catch(function(e){toast(e.message,true);});}
function packAct(verb,id,skill){api("/v3.0/api/skills/packs/"+verb,"POST",{Pack:id,Skill:skill}).then(function(r){var n=verb==="install"?((r&&r.Installed)||[]).length:((r&&r.Removed)||[]).length;var sk=((r&&r.Skipped)||[]).length;toast((verb==="install"?t("pack.installed"):t("pack.removed"))+": "+n+(sk?" ("+sk+" "+t("pack.skipped")+")":""));loadSkills();openPack(id);}).catch(function(e){toast(e.message,true);});}
function openSk(name){
  if(name)api("/v3.0/api/skills/detail?id="+encodeURIComponent(name)).then(function(s){skEditor(s.Name,s.Body||"",true,s.CategoryOverridden?s.Category:"");}).catch(function(e){toast(e.message,true);});
  else skEditor("","---\nname: my-skill\ndescription: what this skill does\ncommands: []\n---\n\nDescribe the skill's procedure here.\n",false);}
function delSk(name){confirmModal('Delete skill "'+name+'"? This removes its folder.',function(){
  api("/v3.0/api/skills?id="+encodeURIComponent(name),"DELETE").then(function(r){_sk=(r&&r.Items)||[];renderSk();toast("Deleted");}).catch(function(e){toast(e.message,true);});});}

/* ================= Sessions ================= */
var _se=[];
function loadSessions(){_reload["sessions_list"]=loadSessions;gridLoading("sessions_list");api("/v3.0/api/sessions").then(function(r){_se=(r&&r.Items)||[];renderSe();}).catch(function(e){gridError("sessions_list",e.message);});}
function renderSe(){renderGrid("sessions_list",
  [{h:t("col.title"),get:function(s){return esc(s.Title||s.Id)}},{h:t("col.model"),get:function(s){return esc(s.Model||"")}},
   {h:t("sess.labels")+" / "+t("sess.tags"),get:function(s){return esc(seMetaSummary(s))}},
   {h:t("col.updated"),tip:"When the session was last saved (hover for the exact UTC time)",get:function(s){return fmtWhen(s.UpdatedUtc)}}],
  _se,{icon:"🗂️",msg:t("empty.sessions")});}
function seMetaSummary(s){var parts=[];(s.Labels||[]).forEach(function(l){parts.push("#"+l);});(s.Tags||[]).forEach(function(tg){parts.push(tg.Key+":"+tg.Value);});return parts.join("  ");}
/* Edit a session's labels: reconcile the comma-separated set against the current labels via the metadata PATCH. */
function editSeLabels(id){var s=null;for(var i=0;i<_se.length;i++){if(_se[i].Id===id){s=_se[i];break;}}if(!s)return;
  var cur=(s.Labels||[]).join(", ");
  formModal(t("sess.editLabels"),[{id:"labels",label:t("sess.labels"),type:"text",placeholder:t("sess.labelsPh")}],{labels:cur},function(v){
    var desired=(v.labels||"").split(",").map(function(x){return x.trim();}).filter(function(x){return x.length>0;});
    var lower={};desired.forEach(function(x){lower[x.toLowerCase()]=1;});
    var remove=(s.Labels||[]).filter(function(l){return !lower[l.toLowerCase()];});
    api("/v3.0/api/sessions/"+encodeURIComponent(id)+"/metadata","POST",{AddLabels:desired,RemoveLabels:remove}).then(function(){closeModal();loadSessions();toast(t("sess.metaSaved"));}).catch(function(e){toast(e.message,true);});
  });}
/* Edit a session's tags: reconcile the comma-separated key:value set via the metadata PATCH. */
function editSeTags(id){var s=null;for(var i=0;i<_se.length;i++){if(_se[i].Id===id){s=_se[i];break;}}if(!s)return;
  var cur=(s.Tags||[]).map(function(tg){return tg.Key+": "+tg.Value;}).join(", ");
  formModal(t("sess.editTags"),[{id:"tags",label:t("sess.tags"),type:"text",placeholder:t("sess.tagsPh")}],{tags:cur},function(v){
    var setTags=[],keep={};(v.tags||"").split(",").forEach(function(part){var c=part.indexOf(":");if(c<0)return;var k=part.slice(0,c).trim(),val=part.slice(c+1).trim();if(k&&val){setTags.push({Key:k,Value:val});keep[k.toLowerCase().replace(/\s+/g,"-")]=1;}});
    var remove=(s.Tags||[]).map(function(tg){return tg.Key;}).filter(function(k){return !keep[k.toLowerCase()];});
    api("/v3.0/api/sessions/"+encodeURIComponent(id)+"/metadata","POST",{SetTags:setTags,RemoveTagKeys:remove}).then(function(){closeModal();loadSessions();toast(t("sess.metaSaved"));}).catch(function(e){toast(e.message,true);});
  });}
function exportSe(id,fmt){api("/v3.0/api/sessions/export?id="+encodeURIComponent(id)+"&format="+fmt).then(function(r){
  var blob=new Blob([r.Content],{type:fmt==="html"?"text/html":"text/markdown"});
  var a=document.createElement("a");a.href=URL.createObjectURL(blob);a.download=r.Filename;document.body.appendChild(a);a.click();document.body.removeChild(a);
  toast("Exported "+r.Filename);}).catch(function(e){toast(e.message,true);});}
function viewSe(id,fmt){api("/v3.0/api/sessions/export?id="+encodeURIComponent(id)+"&format="+fmt).then(function(r){
  if(fmt==="html"){
    openModal("Session · HTML preview",'<iframe id="exview" sandbox style="width:100%;height:62vh;border:1px solid var(--line);border-radius:8px;background:#fff"></iframe>',[{label:"Download",onClick:function(){exportSe(id,"html");}},{label:t("act.close"),primary:true,onClick:closeModal}],true);
    var f=el("exview");if(f)f.srcdoc=r.Content;
  }else{
    openModal("Session · Markdown preview",'<div class="bubble" style="max-width:none;box-shadow:none;background:transparent;padding:0">'+md(r.Content)+'</div>',[{label:"Download",onClick:function(){exportSe(id,"md");}},{label:t("act.close"),primary:true,onClick:closeModal}],true);
  }
}).catch(function(e){toast(e.message,true);});}
function delSe(id){confirmModal('Delete session "'+id+'"?',function(){
  api("/v3.0/api/sessions?id="+encodeURIComponent(id),"DELETE").then(function(r){_se=(r&&r.Items)||[];renderSe();toast("Deleted");}).catch(function(e){toast(e.message,true);});});}

/* ================= Home / Overview ================= */
function loadHome(){el("home_kpis").innerHTML='<div class="empty"><div class="spinner"></div><div>'+t("tbl.loading")+'</div></div>';
  api("/v3.0/api/overview").then(renderHome).catch(function(e){el("home_kpis").innerHTML='<div class="empty"><div class="eicon">⚠️</div><div>'+esc(e.message)+'</div><button class="btn" data-retryhome>'+t("act.retry")+'</button></div>';});}
function renderHome(d){
  el("home_notices").innerHTML=(d.Notices||[]).map(function(n){var ic=n.Level==="warning"?"⚠":(n.Level==="success"?"✓":"ℹ");return '<div class="notice '+esc(n.Level)+'"><span class="ni">'+ic+'</span><span>'+esc(n.Text)+'</span></div>';}).join("");
  var k=[[t("kpi.endpoints"),d.Endpoints,"endpoints","🔌"],[t("kpi.mcp"),d.McpServers,"mcp","🧩"],[t("kpi.prompts"),d.Prompts,"prompts","📝"],
    [t("kpi.subagents"),d.Subagents,"subagents","🤖"],[t("kpi.skills"),d.SkillsEnabled+" / "+d.SkillsTotal,"skills","🛠️"],
    [t("kpi.hookscmds"),(d.Hooks+d.Commands),"hooks","🪝"],[t("kpi.keybindings"),d.Keybindings,"keybindings","⌨️"],
    [t("kpi.sessions"),d.Sessions,"sessions","🗂️"],[t("kpi.totalMsg"),d.TotalMessages,"sessions","💬"]];
  el("home_kpis").innerHTML=k.map(function(x){return '<button class="kpi" data-goto="'+x[2]+'" title="'+esc(x[0])+'"><span class="kv">'+esc(""+x[1])+'</span><span class="kl">'+x[3]+' '+esc(x[0])+'</span></button>';}).join("");
  el("home_default").innerHTML=d.DefaultEndpoint?('<div class="depname">'+esc(d.DefaultEndpoint)+'</div><div class="depmeta">'+esc(d.DefaultAdapter||"")+' · '+esc(d.DefaultModel||"")+'</div><div style="margin-top:12px"><button class="btn secondary" data-goto="endpoints">'+esc(t("home.manageEp"))+'</button></div>'):('<div class="depmeta">'+esc(t("home.noDefault"))+'</div><div style="margin-top:12px"><button class="btn" data-action="addendpoint">'+esc(t("add.endpoint"))+'</button></div>');
  el("home_env").querySelector("tbody").innerHTML=
    "<tr><td>"+esc(t("home.version"))+"</td><td>"+esc(d.Version)+"</td></tr>"+
    "<tr><td>"+esc(t("home.uptime"))+"</td><td>"+esc(d.Uptime)+"</td></tr>"+
    "<tr><td>"+esc(t("home.activePrompt"))+"</td><td>"+esc(d.ActivePrompt||"—")+"</td></tr>"+
    "<tr><td>"+esc(t("home.auth"))+"</td><td>"+(d.AuthEnabled?esc(t("home.authOn")):esc(t("home.authOff")))+"</td></tr>"+
    "<tr><td>"+esc(t("home.configDir"))+"</td><td class='mono' style='font-size:12px;word-break:break-all'>"+esc(d.ConfigDir)+"</td></tr>";
  var rs=d.RecentSessions||[];
  el("home_recent").innerHTML=rs.length?rs.map(function(s){return '<div class="recent-item"><div class="rt"><div class="rtitle">'+esc(s.Title||s.Id)+'</div><div class="rmeta">'+esc(s.Model||"")+' · '+s.MessageCount+' '+esc(t("home.msg"))+' · '+fmtWhenAbs(s.UpdatedUtc)+'</div></div><button class="minibtn" data-viewses="'+esc(s.Id)+'" title="Preview this session">'+esc(t("act.view"))+'</button></div>';}).join(""):'<div class="empty" style="padding:22px">'+esc(t("empty.sessions"))+'</div>';
  renderExternalServices(d.Observability);
  el("home_quick").innerHTML='<button class="btn" data-goto="chat">💬 '+esc(t("quick.newchat"))+'</button><button class="btn secondary" data-action="addendpoint">🔌 '+esc(t("quick.addep"))+'</button><button class="btn secondary" data-goto="sessions">🗂️ '+esc(t("quick.sessions"))+'</button><button class="btn secondary" data-goto="settings">⚙️ '+esc(t("quick.settings"))+'</button>';
}
/* External Services card: export status plus each bundled tool's URL (copyable) and local default credentials.
   Degrades gracefully: when export is off or the block is missing it still lists the tools with a how-to-enable note. */
function extAttr(s){return esc(s).replace(/"/g,"&quot;").replace(/'/g,"&#39;");}
function renderExternalServices(ob){
  ob=ob||{Enabled:false,Services:[]};
  var st=ob.Enabled
    ?'<div class="notice success"><span class="ni">✓</span><span>'+esc(t("ext.on",{svc:ob.ServiceName||"mux",ep:ob.OtlpEndpoint||"-"}))+'</span></div>'
    :'<div class="notice info"><span class="ni">ℹ</span><span>'+esc(t("ext.off"))+'</span></div>';
  var rows=(ob.Services||[]).map(function(x){
    return '<tr><td><b>'+esc(x.Name)+'</b><div class="rmeta">'+esc(t("ext."+x.Kind))+'</div></td>'+
      '<td><span class="mono" style="word-break:break-all">'+esc(x.Url)+'</span> <button class="copybtn" data-copytext="'+extAttr(x.Url)+'" title="'+extAttr(t("act.copy"))+'">'+esc(t("act.copy"))+'</button> '+
      '<a class="copybtn" href="'+extAttr(x.Url)+'" target="_blank" rel="noopener">'+esc(t("ext.open"))+'</a></td>'+
      '<td style="white-space:nowrap">'+(x.Credentials?'<span class="mono">'+esc(x.Credentials)+'</span>':'<span class="rmeta">'+esc(t("ext.noauth"))+'</span>')+'</td></tr>';}).join("");
  el("home_ext").innerHTML=st+(rows?'<table class="info" style="margin-top:10px"><tbody>'+rows+'</tbody></table>':'');
}
/* ================= Usage analytics ================= */
/* State: range key, filters, the chart tab, the shared <Metric>-by / Usage-by dimension and metric (tokens, calls,
   cost), the lines/bars mode of the stacked over-time charts, the loaded series, and the drill-down window (a bucket's [from, to] that narrows the per-call history grid; null = whole range). */
var usageState={range:"day",endpoint:"",model:"",label:"",tag:"",tab:"tokens",dim:"model",metric:"tokens",mode:"bars",buckets:[],split:[],errors:[],breakdown:[],heatmap:null,summary:null,drill:null,seq:0,loaded:{},wired:false};
var USAGE_RANGE_MS={hour:60000,day:900000,week:7200000,month:43200000,quarter:86400000,year:604800000};
var USAGE_SPLIT_COLORS=["#2563eb","#16a34a","#d97706","#7c3aed","#0891b2","#db2777"],USAGE_OTHER_COLOR="#9ca3af";
function fmtTok(n){n=n||0;if(n>=1e6)return (n/1e6).toFixed(n>=1e7?0:1)+"M";if(n>=1e3)return (n/1e3).toFixed(n>=1e4?0:1)+"k";return ""+Math.round(n);}
function fmtUsd(n){n=n||0;if(n===0)return "$0";if(n<0.01)return "$"+n.toFixed(4);if(n<1)return "$"+n.toFixed(3);return "$"+n.toFixed(2);}
function fmtMsCompact(n){n=Math.round(n||0);if(n>=1000)return (n/1000).toFixed(2)+"s";return n+"ms";}
function fmtPct(n){return ((n||0)*100).toFixed(1)+"%";}
function fmtWhenAbs(ms){try{return new Date(ms).toLocaleString();}catch(e){return ""+ms;}}
/* Filters shared by every usage query. The window is the range keyword, or an explicit from/to when a
   drill-down window is passed (the API lets explicit from/to win). */
function usageFilterQuery(){var p="";if(usageState.endpoint)p+="&endpoint="+encodeURIComponent(usageState.endpoint);if(usageState.model)p+="&model="+encodeURIComponent(usageState.model);if(usageState.label)p+="&label="+encodeURIComponent(usageState.label);if(usageState.tag)p+="&tag="+encodeURIComponent(usageState.tag);return p;}
function usageQuery(extra,win){var p=win?("from="+win.from+"&to="+win.to):("range="+usageState.range);p+=usageFilterQuery();if(extra)p+=extra;return p;}
function usAttr(s){return esc(""+(s==null?"":s)).replace(/"/g,"&quot;");}
function usageDimLabel(d){return t("us.dim."+(d||usageState.dim));}
function usageMetricLabel(m){return t("us.m."+(m||usageState.metric));}
var USAGE_STACK_TABS={calls:1,tokens:1,split:1,cost:1};
function relabelUsageTabs(){
  var s=el("us_tab_split"),b=el("us_tab_breakdown"),dim=usageDimLabel();
  if(s)s.textContent=t("us.t.by",{metric:usageMetricLabel(),dim:dim});if(b)b.textContent=t("us.t.breakdown",{dim:dim});
  var dimSel=el("us_dim");if(dimSel)dimSel.value=usageState.dim;
  var metSel=el("us_metric");if(metSel)metSel.value=usageState.metric;
  var bar=el("us_dimbar");if(bar)bar.style.display=(usageState.tab==="split"||usageState.tab==="breakdown")?"":"none";
  var mode=el("us_mode");if(mode){mode.style.display=USAGE_STACK_TABS[usageState.tab]?"":"none";mode.setAttribute("aria-label",t("us.mode.tip"));
    Array.prototype.forEach.call(mode.querySelectorAll("button"),function(x){var on=x.getAttribute("data-mode")===usageState.mode;x.classList.toggle("active",on);x.setAttribute("aria-pressed",on?"true":"false");});}
}
function loadUsage(){
  if(!usageState.wired){wireUsage();usageState.wired=true;}
  relabelUsageTabs();
  api("/v3.0/api/usage/filters").then(function(f){
    el("us_disabled").style.display=f.Enabled?"none":"";
    fillUsageSelect("us_endpoint",f.Endpoints,usageState.endpoint,t("us.allEndpoints"));
    fillUsageSelect("us_model",f.Models,usageState.model,t("us.allModels"));
    fillUsageSelect("us_label",f.Labels,usageState.label,t("us.allLabels"));
    fillUsageTagSelect("us_tag",f.Tags,usageState.tag,t("us.allTags"));
  }).catch(function(){});
  refreshUsage();
}
function fillUsageSelect(id,vals,cur,allLabel){var s=el(id);if(!s)return;var o='<option value="">'+esc(allLabel)+'</option>';(vals||[]).forEach(function(v){o+='<option value="'+esc(v)+'"'+(v===cur?" selected":"")+'>'+esc(v)+'</option>';});s.innerHTML=o;s.value=cur||"";}
/* Tags arrive as {Key,Value}; the option value is the wire form "key:value" and the label is "key: value". */
function fillUsageTagSelect(id,tags,cur,allLabel){var s=el(id);if(!s)return;var o='<option value="">'+esc(allLabel)+'</option>';(tags||[]).forEach(function(tg){var v=tg.Key+":"+tg.Value;o+='<option value="'+esc(v)+'"'+(v===cur?" selected":"")+'>'+esc(tg.Key+": "+tg.Value)+'</option>';});s.innerHTML=o;s.value=cur||"";}
function wireUsage(){
  Array.prototype.forEach.call(document.querySelectorAll("#us_range button"),function(b){b.addEventListener("click",function(){usageState.range=b.dataset.range;Array.prototype.forEach.call(document.querySelectorAll("#us_range button"),function(x){x.classList.toggle("active",x===b);});usageState.drill=null;refreshUsage();});});
  Array.prototype.forEach.call(document.querySelectorAll("#us_tabs button"),function(b){b.addEventListener("click",function(){usageState.tab=b.dataset.tab;Array.prototype.forEach.call(document.querySelectorAll("#us_tabs button"),function(x){x.classList.toggle("active",x===b);});relabelUsageTabs();drawUsageChart();renderUsageKpis();});});
  el("us_dim").addEventListener("change",function(){usageState.dim=this.value;usageState.loaded.split=false;usageState.loaded.breakdown=false;relabelUsageTabs();drawUsageChart();loadUsageDimension(usageState.seq);});
  el("us_metric").addEventListener("change",function(){usageState.metric=this.value;relabelUsageTabs();drawUsageChart();});
  Array.prototype.forEach.call(document.querySelectorAll("#us_mode button"),function(b){b.addEventListener("click",function(){usageState.mode=b.getAttribute("data-mode");relabelUsageTabs();drawUsageChart();});});
  el("us_csv").addEventListener("click",exportUsageCsv);
  el("us_png").addEventListener("click",exportUsagePng);
  function filt(id,key){el(id).addEventListener("change",function(){usageState[key]=this.value;usageState.drill=null;refreshUsage();});}
  filt("us_endpoint","endpoint");filt("us_model","model");filt("us_label","label");filt("us_tag","tag");
}
/* Every query carries a sequence number so a slow response for an old range or filter never overwrites the
   current one. */
function refreshUsage(){
  var seq=++usageState.seq;
  el("us_kpis").innerHTML='<div class="empty"><div class="spinner"></div></div>';
  el("us_chart").innerHTML='<div class="chartempty"><div class="spinner"></div></div>';
  usageState.buckets=[];usageState.split=[];usageState.errors=[];usageState.breakdown=[];usageState.heatmap=null;usageState.loaded={};syncUsageTools();
  function done(part){if(seq!==usageState.seq)return false;usageState.loaded[part]=true;return true;}
  api("/v3.0/api/usage/summary?"+usageQuery()).then(function(s){if(seq!==usageState.seq)return;usageState.summary=s;renderUsageKpis();}).catch(function(){if(seq!==usageState.seq)return;usageState.summary=null;el("us_kpis").innerHTML="";});
  api("/v3.0/api/usage/timeseries?"+usageQuery()).then(function(r){if(!done("buckets"))return;usageState.buckets=r.Items||[];drawUsageChart();}).catch(function(){if(!done("buckets"))return;usageState.buckets=[];drawUsageChart();});
  api("/v3.0/api/usage/heatmap?"+usageQuery("&tzOffsetMinutes="+new Date().getTimezoneOffset())).then(function(r){if(!done("heatmap"))return;usageState.heatmap=r;if(usageState.tab==="heatmap")drawUsageChart();}).catch(function(){if(!done("heatmap"))return;usageState.heatmap=null;if(usageState.tab==="heatmap")drawUsageChart();});
  api("/v3.0/api/usage/errors?"+usageQuery()).then(function(r){if(!done("errors"))return;usageState.errors=r.Items||[];if(usageState.tab==="calls")drawUsageChart();}).catch(function(){if(!done("errors"))return;usageState.errors=[];});
  loadUsageDimension(seq);
  renderUsageDrill();
  loadUsageHistory();
}
/* The split series (Tokens by <dimension>) and the breakdown (Usage by <dimension>) share the picker. */
function loadUsageDimension(seq){
  var dim="&dimension="+encodeURIComponent(usageState.dim);
  function ok(){return seq===usageState.seq;}
  api("/v3.0/api/usage/timeseries/split?"+usageQuery(dim+"&top=6")).then(function(r){if(!ok())return;usageState.split=r.Items||[];usageState.loaded.split=true;if(usageState.tab==="split")drawUsageChart();}).catch(function(){if(!ok())return;usageState.split=[];usageState.loaded.split=true;if(usageState.tab==="split")drawUsageChart();});
  api("/v3.0/api/usage/breakdown?"+usageQuery(dim)).then(function(r){if(!ok())return;usageState.breakdown=r.Items||[];usageState.loaded.breakdown=true;if(usageState.tab==="breakdown")drawUsageChart();}).catch(function(){if(!ok())return;usageState.breakdown=[];usageState.loaded.breakdown=true;if(usageState.tab==="breakdown")drawUsageChart();});
}
/* KPI cards track the selected chart: distribution tabs (latency/ttft/stream/throughput) show that
   metric's min/avg/p95/p99/max; the calls, tokens, and cost tabs show their own summaries. */
function renderUsageKpis(){
  var s=usageState.summary;if(!s){el("us_kpis").innerHTML="";return;}
  var m=s.Metrics||{},cfg=CHART_TABS[usageState.tab]||CHART_TABS.tokens,cards;
  if(cfg.kind==="dist"){
    var d=cfg.d(m)||{},f=cfg.fmt;
    cards=[["Min",f(d.Min||0)],["Avg",f(d.Avg||0)],["p95",f(d.P95||0)],["p99",f(d.P99||0)],["Max",f(d.Max||0)],["Samples",""+(d.Count||0)],[t("us.errorRate"),fmtPct(m.ErrorRate)]];
  }else if(usageState.tab==="calls"){
    cards=[[t("us.calls"),""+(m.Calls||0)],[t("us.s.succeeded"),""+Math.max(0,(m.Calls||0)-(m.Errors||0))],[t("us.s.failed"),""+(m.Errors||0)],[t("us.errorRate"),fmtPct(m.ErrorRate)]];
  }else if(usageState.tab==="cost"){
    cards=[["Cost",fmtUsd(m.CostUsd)],["Calls",""+(m.Calls||0)],["Avg cost/call",fmtUsd(m.Calls>0?(m.CostUsd/m.Calls):0)],[t("us.errorRate"),fmtPct(m.ErrorRate)]];
  }else{
    cards=[["Total tokens",fmtTok(m.TotalTokens)],[t("us.s.prompt"),fmtTok(Math.max(0,(m.InputTokens||0)-(m.CachedTokens||0)))],[t("us.s.cached"),fmtTok(m.CachedTokens)],[t("us.s.output"),fmtTok(m.OutputTokens)],["Cost",fmtUsd(m.CostUsd)],["Calls",""+(m.Calls||0)],["Cache hit",fmtPct(m.CacheHitRate)],[t("us.errorRate"),fmtPct(m.ErrorRate)]];
  }
  el("us_kpis").innerHTML=cards.map(function(c){return '<div class="kpi"><span class="kv">'+esc(c[1])+'</span><span class="kl">'+esc(c[0])+'</span></div>';}).join("");
}
/* Calls, tokens, the split series, and cost are additive totals, drawn as stacked/solid bars. Latency, TTFT,
   streaming, and throughput are distributions, drawn as candlestick/box marks: a min–max wick, an avg–p95
   box, and an avg line plus a p99 tick, so each time slice shows the spread of its calls rather than one
   number. Series colors are CSS values (hex or var(--token)) applied through style, so they follow the theme. */
var CHART_TABS={
  calls:{kind:"bar",fmt:function(v){return ""+Math.round(v||0);},name:"us.t.calls",tipExtra:function(m){return [[t("us.errorRate"),fmtPct(m.ErrorRate)]];},series:[
    {k:"us.s.succeeded",csv:"succeeded",c:"var(--accent)",g:function(m){var v=(m.Calls||0)-(m.Errors||0);return v<0?0:v;}},
    {k:"us.s.failed",csv:"failed",csvg:function(m){return m.Errors||0;},c:"var(--danger)",g:function(m){return m.Errors||0;}}]},
  tokens:{kind:"bar",fmt:fmtTok,note:cachedNote,name:"us.t.tokens",series:[
    {k:"us.s.prompt",csv:"uncached_input",c:"#2563eb",g:function(m){var v=(m.InputTokens||0)-(m.CachedTokens||0);return v<0?0:v;}},
    {k:"us.s.cached",csv:"cached_input",c:"#16a34a",g:function(m){return m.CachedTokens||0;}},
    {k:"us.s.output",csv:"output",c:"#d97706",g:function(m){return m.OutputTokens||0;}}]},
  cost:{kind:"bar",fmt:fmtUsd,name:"us.t.cost",series:[{k:"us.s.cost",csv:"cost_usd",csvg:function(m){return m.CostUsd||0;},c:"#7c3aed",g:function(m){return m.CostUsd||0;}}]},
  latency:{kind:"dist",fmt:fmtMsCompact,name:"us.t.latency",c:"#2563eb",d:function(m){return m.TotalMsDist||{};}},
  ttft:{kind:"dist",fmt:fmtMsCompact,name:"us.t.ttft",c:"#7c3aed",d:function(m){return m.TtftMsDist||{};}},
  stream:{kind:"dist",fmt:fmtMsCompact,name:"us.t.stream",c:"#0891b2",d:function(m){return m.StreamMsDist||{};}},
  throughput:{kind:"dist",fmt:function(v){return (v||0).toFixed(0)+" tok/s";},name:"us.t.throughput",c:"#16a34a",d:function(m){return m.ThroughputDist||{};}}
};
function seriesName(sr){return sr.n!=null?sr.n:t(sr.k);}
function cachedNote(buckets){var any=buckets.some(function(b){return (b.Metrics&&b.Metrics.CachedTokens)>0;});return any?"":"Prompt shows the uncached portion; cached tokens stack on top. Cache metrics populate when the provider reports them.";}
/* <Metric> by <dimension>: one stacked series per split value (top 6 by rank colors, then a grey "Other") holding
   the chosen metric (total tokens, calls, or cost), folded into synthetic buckets aligned with the total series so
   the bar and line charts, tooltip, and drill-down reuse the same code. */
function usageMetricOf(m,metric){m=m||{};metric=metric||usageState.metric;return Math.max(0,metric==="calls"?(m.Calls||0):(metric==="cost"?(m.CostUsd||0):(m.TotalTokens||0)));}
function usageMetricFmt(metric){metric=metric||usageState.metric;return metric==="calls"?function(v){return ""+Math.round(v||0);}:(metric==="cost"?fmtUsd:fmtTok);}
function splitChartData(){
  var series=usageState.split||[],n=0;series.forEach(function(sr){n=Math.max(n,(sr.Buckets||[]).length);});
  var rank=0,cfgSeries=series.map(function(sr,si){
    var other=!!sr.IsOther,c=other?USAGE_OTHER_COLOR:USAGE_SPLIT_COLORS[(rank++)%USAGE_SPLIT_COLORS.length];
    var name=other?t("us.other"):(sr.Key||"unknown");
    return {n:name,csv:other?"Other":(sr.Key||"unknown"),c:c,g:function(m){return (m._split&&m._split[si])||0;}};});
  var buckets=[];
  for(var i=0;i<n;i++){var start=0,vals=[];
    series.forEach(function(sr){var b=(sr.Buckets||[])[i];if(b&&!start)start=b.BucketStartUnixMs;vals.push(b&&b.Metrics?usageMetricOf(b.Metrics):0);});
    if(!start&&usageState.buckets[i])start=usageState.buckets[i].BucketStartUnixMs;
    buckets.push({BucketStartUnixMs:start,Metrics:{_split:vals}});}
  return {buckets:buckets,cfg:{kind:"bar",fmt:usageMetricFmt(),name:"us.t.by",series:cfgSeries}};
}
function usageEmptyHtml(icon){return '<div class="chartempty"><div class="empty"><div class="eicon">'+(icon||"📉")+'</div><div>'+esc(t("us.empty"))+'</div></div></div>';}
function usageHasCalls(buckets){return (buckets||[]).some(function(b){return ((b.Metrics||{}).Calls||0)>0;});}
function drawUsageChart(){drawUsageChartBody();syncUsageTools();}
function drawUsageChartBody(){
  var host=el("us_chart"),buckets=usageState.buckets,tab=usageState.tab,loaded=usageState.loaded||{};
  var part=tab==="breakdown"?"breakdown":(tab==="split"?"split":(tab==="heatmap"?"heatmap":"buckets"));
  if(!loaded[part]){host.innerHTML='<div class="chartempty"><div class="spinner"></div></div>';return;}
  if(tab==="heatmap"){var hm=usageState.heatmap;if(!heatmapHasUsage(hm)){host.innerHTML=usageEmptyHtml();return;}var hw=host.clientWidth||800;host.innerHTML=tokenHeatmap(hm,hw);
    /* The row labels' width is estimated, so when the grid still comes out wider than its box, it is redrawn that
       much narrower: the heatmap never scrolls sideways unless its cells are already at their 10px minimum. */
    var hg=el("us_heatmap");if(hg&&hg.scrollWidth>hg.clientWidth)host.innerHTML=tokenHeatmap(hm,hw-(hg.scrollWidth-hg.clientWidth));
    wireHeatmap(hm);return;}
  if(tab==="breakdown"){host.innerHTML=breakdownChart(usageState.breakdown);return;}
  if(tab==="split"){
    var sd=splitChartData(),anyTok=sd.buckets.some(function(b){return b.Metrics._split.some(function(v){return v>0;});});
    if(!sd.buckets.length||!anyTok){host.innerHTML=usageEmptyHtml();return;}
    drawBucketChart(host,sd.buckets,sd.cfg);return;}
  if(!buckets||!buckets.length||!usageHasCalls(buckets)){host.innerHTML=usageEmptyHtml()+(tab==="calls"?failureReasonsHtml():"");return;}
  drawBucketChart(host,buckets,CHART_TABS[tab]||CHART_TABS.tokens);
}
function drawBucketChart(host,buckets,cfg){
  var note=(typeof cfg.note==="function")?cfg.note(buckets):(cfg.note||"");
  var body=(cfg.kind==="dist")?distChart(buckets,cfg,usageState.range):(usageState.mode==="lines"?lineChart(buckets,cfg,usageState.range):barChart(buckets,cfg,usageState.range));
  host.innerHTML=body+legendHtml(cfg)+'<div class="chartnote">'+esc(t("us.drill.hint"))+(note?' '+esc(note):'')+'</div>'+(usageState.tab==="calls"?failureReasonsHtml():"");
  wireUsagePlot(buckets,cfg,usageState.range);
}
/* Failure reasons: error codes with counts for the range and filters, most frequent first. */
function failureReasonsHtml(){
  var rows=usageState.errors||[],h='<div class="ufail" id="us_failures"><h4>'+esc(t("us.failures"))+'</h4>';
  if(!rows.length)return h+'<div class="none">'+esc(t("us.noFailures"))+'</div></div>';
  var max=1;rows.forEach(function(r){max=Math.max(max,r.Count||0);});
  h+='<ol>';rows.forEach(function(r){var w=Math.max(2,Math.round((r.Count||0)/max*100));
    h+='<li><span class="code" title="'+usAttr(r.ErrorCode||"unknown")+'">'+esc(r.ErrorCode||"unknown")+'</span><span><span class="bar" style="display:block;width:'+w+'%"></span></span><b>'+(r.Count||0).toLocaleString()+'</b></li>';});
  return h+'</ol></div>';
}
/* Usage by <dimension>: one horizontal bar per value over the whole range, sorted by the chosen metric (tokens then
   cost, calls then tokens, or cost then tokens), at most 10 rows. With Tokens the bar is total tokens stacked as
   uncached input, cached, output; with Calls or Cost it is one bar of that metric. Every row still lists tokens,
   cost, and calls. */
function breakdownRows(rows){
  var metric=usageState.metric,second=metric==="tokens"?"cost":"tokens";
  rows=(rows||[]).filter(function(r){var m=r.Metrics||{};return (m.Calls||0)>0||(m.TotalTokens||0)>0;}).slice();
  rows.sort(function(a,b){return (usageMetricOf(b.Metrics,metric)-usageMetricOf(a.Metrics,metric))||(usageMetricOf(b.Metrics,second)-usageMetricOf(a.Metrics,second))||((a.Value||"")<(b.Value||"")?-1:((a.Value||"")>(b.Value||"")?1:0));});
  return rows.slice(0,10);
}
function breakdownChart(rows){
  rows=breakdownRows(rows);
  if(!rows.length)return usageEmptyHtml("📊");
  var metric=usageState.metric,segs=metric==="tokens"?CHART_TABS.tokens.series:[{k:"us.m."+metric,c:"#2563eb",g:function(m){return usageMetricOf(m,metric);}}],sfmt=usageMetricFmt(metric),max=1;
  rows.forEach(function(r){var m=r.Metrics||{},s=0;segs.forEach(function(sr){s+=Math.max(0,sr.g(m)||0);});max=Math.max(max,s);});
  var h='<div class="ubd" id="us_breakdown">';
  rows.forEach(function(r){var m=r.Metrics||{},name=r.Value||"unknown",track='';
    segs.forEach(function(sr){var v=Math.max(0,sr.g(m)||0);if(v>0)track+='<i title="'+usAttr(seriesName(sr)+": "+sfmt(v))+'" style="width:'+(v/max*100).toFixed(2)+'%;background:'+sr.c+'"></i>';});
    var line=t("us.bd.line",{tok:fmtTok(m.TotalTokens),cost:fmtUsd(m.CostUsd),calls:(m.Calls||0).toLocaleString()});
    h+='<div role="img" aria-label="'+usAttr(name+": "+line)+'"><div class="row1"><span class="name" title="'+usAttr(name)+'">'+esc(name)+'</span><span class="meta">'+esc(line)+'</span></div><div class="track">'+track+'</div></div>';});
  return h+'</div>'+legendHtml({kind:"bar",series:segs});
}
/* Heatmap shade levels, mirroring Mux.Core's UsageHeatmapScale: 0 for no usage, the peak (and equal values) at 4,
   otherwise 1-4 by quartile (nearest rank) of the used cells, so one busy bucket cannot flatten the rest. */
function heatmapScale(values){
  var used=values.filter(function(v){return v>0&&isFinite(v);}).sort(function(a,b){return a-b;});
  var peak=used.length?used[used.length-1]:0,bounds=[];
  for(var i=1;i<4&&used.length;i++){var r=Math.ceil(i/4*used.length)-1;bounds.push(used[Math.min(Math.max(r,0),used.length-1)]);}
  return {peak:peak,bounds:bounds,level:function(v){if(!(v>0))return 0;if(!bounds.length||v>=peak)return 4;for(var j=0;j<bounds.length;j++){if(v<=bounds[j])return j+1;}return 4;}};
}
/* The token heatmap on the clock-aligned grid every mux surface shares (GET /usage/heatmap). Columns are the
   x-axis and rows the y-axis; cell i is row-major (row x Columns + column). Time runs left to right: each column is
   one local period, labeled along the top, and each row one step within it, labeled on the left; the month is a
   calendar of half-day columns and week rows. Every cell's start and whether it is outside the window come from the
   server (CellStartsUnixMs, OutsideWindow), so nothing here recomputes a cell's time. Cells stretch to the
   container's width between 10 and 96 pixels; x labels thin so they never collide (hmPlace), each
   left-justified at the first column it names (a weekday at its AM column); a label that would run past the grid is
   dropped, never moved. Cells outside the window are left blank. */
function heatmapHasUsage(hm){return !!(hm&&hm.Layout&&(hm.TotalTokens||[]).some(function(v){return v>0;}));}
var HM_STRIDES=[1,2,3,4,6,8,12,16,24,32,48,64];
function hmPick(count,max,last){var st=1,i,out=[];if(count<=0)return out;max=Math.max(1,max);
  for(i=0;i<HM_STRIDES.length;i++){st=HM_STRIDES[i];if(Math.ceil(count/st)<=max)break;}
  for(i=0;i<count;i+=st)out.push(i);
  if(last&&out[out.length-1]!==count-1){if(out.length>1&&(count-1)-out[out.length-1]<st)out.pop();out.push(count-1);}
  return out;}
/* x-axis label placement, mirroring Mux.Core's UsageHeatmapLayout.PlaceLabels exactly: every label is
   left-justified at the first column it names (a weekday at its AM column) and needs `gap` columns of room from
   there; it is never centred or moved, and one that would run past the grid's right edge is dropped (never the
   first). Evenly spaced anchors keep every 1st, 2nd, 3rd, 4th, 6th, ... anchor, uneven ones (month starts) are kept
   greedily; the first is always labeled and the last whenever it fits (dropping the labels it would collide with,
   but never the first). Returns the labeled columns, ascending. */
function hmPlace(anchors,columns,gap,even){var out=[],i;if(!anchors||!anchors.length||columns<=0)return out;
  gap=Math.max(1,gap);
  if(even){var sp=anchors.length>1?anchors[1]-anchors[0]:1,st=HM_STRIDES[HM_STRIDES.length-1];
    for(i=0;i<HM_STRIDES.length;i++){if(HM_STRIDES[i]*sp>=gap){st=HM_STRIDES[i];break;}}
    for(i=0;i<anchors.length;i+=st)out.push(anchors[i]);}
  else{out.push(anchors[0]);for(i=1;i<anchors.length;i++){if(anchors[i]-out[out.length-1]>=gap)out.push(anchors[i]);}}
  while(out.length>1&&out[out.length-1]+gap>columns)out.pop();
  var last=anchors[anchors.length-1];
  if(last!==anchors[0]&&last+gap<=columns){if(out[out.length-1]===last)out.pop();
    while(out.length>1&&out[out.length-1]+gap>last)out.pop();
    if(out[out.length-1]+gap<=last)out.push(last);}
  return out;}
function hmAnchors(lay){return lay.ColumnLabelAnchors&&lay.ColumnLabelAnchors.length?lay.ColumnLabelAnchors:[0];}
/* Local wall-clock parts of an instant at the layout's fixed offset (UTC getters on a shifted Date). */
function hmLocal(ms,lay){return new Date(ms+(lay.UtcOffsetMinutes||0)*60000);}
function hmFmt(ms,lay,opts){var o={timeZone:"UTC"};for(var k in opts)o[k]=opts[k];try{return new Intl.DateTimeFormat(LOCALE,o).format(hmLocal(ms,lay));}catch(e){return hmLocal(ms,lay).toISOString().slice(0,16).replace("T"," ");}}
var HM_TIME={hour:"2-digit",minute:"2-digit",hourCycle:"h23"};
function hmMonthDay(ms,lay){return hmFmt(ms,lay,{month:"numeric",day:"numeric"});}
/* A column's (x) label, localized from the instant it describes; numeric kinds use the server's label. */
function hmColLabel(lay,c){var ms=(lay.ColumnTimesUnixMs||[])[c],k=lay.ColumnKind;
  if(ms==null)return (lay.ColumnLabels||[])[c]||"";
  if(k==="weekdate")return hmFmt(ms,lay,{weekday:"short"})+" "+hmMonthDay(ms,lay);
  if(k==="halfday")return hmFmt(ms,lay,{weekday:"short"});
  if(k==="date")return hmMonthDay(ms,lay);
  if(k==="month")return hmFmt(ms,lay,{month:"short"});
  if(k==="datetime")return hmMonthDay(ms,lay)+" "+hmFmt(ms,lay,HM_TIME);
  if(k==="fulldate")return hmFmt(ms,lay,{year:"numeric",month:"short",day:"numeric"});
  return lay.ColumnLabels[c];}
/* A row's (y) label: localized weekday or week start date, else the server's label (+2m, :15, 02:00, +2h). */
function hmRowLabel(lay,r){var ms=(lay.RowTimesUnixMs||[])[r],k=lay.RowKind;
  if(ms!=null&&k==="weekday")return hmFmt(ms,lay,{weekday:"short"});
  if(ms!=null&&k==="week")return hmFmt(ms,lay,{year:"numeric",month:"short",day:"numeric"});
  return (lay.RowLabels||[])[r]||"";}
function hmCellWindow(lay,start){var w=lay.BucketMs,end=start+w,D=86400000,date={year:"numeric",month:"short",day:"numeric"};
  if(w>=D){var first=hmFmt(start,lay,date);return w===D?first:first+" – "+hmFmt(end-1,lay,date);}
  return hmFmt(start,lay,date)+" "+hmFmt(start,lay,HM_TIME)+"–"+hmFmt(end,lay,HM_TIME);}
function hmTextPx(text){return (""+text).length*6.6;}
/* Cell size for a container width: columns share the width left of the row labels (a 3px gap before each), clamped
   to 10-96px; rows are as tall as a column is wide, clamped to 12-28px, so the grid reads wide rather than tall. The
   row-label column is drawn exactly `axis` pixels wide, so the grid never grows past the width it was sized for. */
function hmSizes(lay,width,rowLabels,colLabels){
  var axis=Math.ceil(Math.max.apply(null,rowLabels.map(hmTextPx).concat([0])))+10,C=Math.max(1,lay.Columns);
  var colW=Math.max(10,Math.min(96,Math.floor(Math.max(100,width-32-axis)/C)-3)),rowH=Math.max(12,Math.min(28,colW));
  var gap=Math.max(1,Math.ceil((Math.max.apply(null,colLabels.map(hmTextPx).concat([0]))+8)/(colW+3)));
  return {axis:axis,colW:colW,rowH:rowH,gap:gap};}
function tokenHeatmap(hm,width){
  var lay=hm.Layout,R=lay.Rows,C=lay.Columns,tok=hm.TotalTokens||[],calls=hm.Calls||[],starts=lay.CellStartsUnixMs||[],outside=lay.OutsideWindow||[],max=0,i;
  tok.forEach(function(v){max=Math.max(max,v||0);});
  var scale=heatmapScale(tok.map(function(v){return v||0;}));
  var caption=t("us.hm.axes",{cols:t("us.hm.x."+lay.ColumnUnit),rows:t("us.hm.y."+lay.RowKind)});
  var rowLabels=[],colLabels=[];for(i=0;i<R;i++)rowLabels.push(hmRowLabel(lay,i));for(i=0;i<C;i++)colLabels.push(hmColLabel(lay,i));
  var z=hmSizes(lay,width,rowLabels,colLabels);
  var cols=hmPlace(hmAnchors(lay),C,z.gap,lay.ColumnKind!=="month"),rows=hmPick(R,z.rowH>=14?R:Math.floor(R*z.rowH/14),true);
  var h='<div style="padding:16px"><strong>'+esc(t("us.t.heatmap"))+'</strong><div class="uhm-cap" id="us_heatmap_axes">'+esc(caption)+'</div>';
  h+='<div id="us_heatmap" class="uhm" role="grid" aria-label="'+usAttr(caption)+'" data-cols="'+C+'" data-rows="'+R+'" style="grid-template-columns:'+z.axis+'px repeat('+C+','+z.colW+'px);grid-template-rows:auto repeat('+R+','+z.rowH+'px)">';
  cols.forEach(function(c){h+='<div class="uhm-x" data-col="'+c+'" style="grid-row:1;grid-column:'+(c+2)+'"><span>'+esc(colLabels[c])+'</span></div>';});
  rows.forEach(function(r){h+='<div class="uhm-y" style="grid-row:'+(r+2)+';grid-column:1">'+esc(rowLabels[r])+'</div>';});
  var sel=usageState.drill;
  for(i=0;i<R*C;i++){var start=starts[i],pos='grid-row:'+(Math.floor(i/C)+2)+';grid-column:'+((i%C)+2);
    if(start==null||outside[i]){h+='<div class="uhm-future" style="'+pos+'"></div>';continue;}
    var v=tok[i]||0,level=scale.level(v),label=hmCellWindow(lay,start)+": "+v.toLocaleString()+" tokens · "+(calls[i]||0).toLocaleString()+" calls";
    h+='<div class="uhm-cell l'+level+(sel&&sel.from===start?' sel':'')+'" data-idx="'+i+'" tabindex="0" role="button" aria-label="'+usAttr(label)+'" title="'+usAttr(label)+'" style="'+pos+'"></div>';}
  return h+'</div><div class="chartnote">'+esc(t("us.hm.hint"))+' · <span class="uhm-key l0"></span> '+esc(t("us.hm.none"))+' · '+esc(t("us.hm.less"))+' <span class="uhm-key l1"></span><span class="uhm-key l2"></span><span class="uhm-key l3"></span><span class="uhm-key l4"></span> '+esc(t("us.hm.more"))+' ('+esc(t("us.hm.quartile"))+') · peak '+max.toLocaleString()+' tokens</div></div>';
}
function wireHeatmap(hm){
  var grid=el("us_heatmap");if(!grid)return;
  function pick(ev){var c=ev.target.closest?ev.target.closest(".uhm-cell"):null;if(!c)return;var i=parseInt(c.getAttribute("data-idx"),10);drillHeatmapCell(hm,i);}
  grid.addEventListener("click",pick);
  grid.addEventListener("keydown",function(ev){if(ev.key==="Enter"||ev.key===" "){ev.preventDefault();pick(ev);}});
}
/* The heatmap redraws when the window resizes, so its cells keep filling the width and its labels re-thin. */
var hmResizeTimer=null;
if(typeof window!=="undefined")window.addEventListener("resize",function(){if(usageState.tab!=="heatmap"||!el("us_heatmap"))return;clearTimeout(hmResizeTimer);hmResizeTimer=setTimeout(function(){if(usageState.tab==="heatmap"&&el("us_heatmap"))drawUsageChart();},150);});
/* A heatmap cell narrows the per-call grid to its window, like a column of the over-time charts. */
function drillHeatmapCell(hm,i){
  var lay=hm&&hm.Layout;if(!lay||!(i>=0&&i<lay.Rows*lay.Columns)||(lay.OutsideWindow||[])[i])return;
  var from=(lay.CellStartsUnixMs||[])[i];if(from==null)return;
  usageState.drill={from:from,to:from+lay.BucketMs-1};
  renderUsageDrill();loadUsageHistory();
  Array.prototype.forEach.call(document.querySelectorAll("#us_heatmap .uhm-cell"),function(c){c.classList.toggle("sel",parseInt(c.getAttribute("data-idx"),10)===i);});
  var head=el("us_histhead");if(head&&head.scrollIntoView)head.scrollIntoView({behavior:"smooth",block:"start"});
}
function niceMax(v){if(v<=0)return 1;var p=Math.pow(10,Math.floor(Math.log(v)/Math.LN10));var f=v/p;var nf=f<=1?1:(f<=2?2:(f<=5?5:10));return nf*p;}
/* Bucket width: fixed for the named ranges; for "all" it is the spacing of the first two buckets (or, with a
   single bucket, the time from that bucket to now). */
function usageBucketMs(buckets){
  buckets=buckets||usageState.buckets;
  if(buckets&&buckets.length>=2&&buckets[1].BucketStartUnixMs>buckets[0].BucketStartUnixMs)return buckets[1].BucketStartUnixMs-buckets[0].BucketStartUnixMs;
  if(USAGE_RANGE_MS[usageState.range])return USAGE_RANGE_MS[usageState.range];
  if(buckets&&buckets.length===1)return Math.max(60000,Date.now()-buckets[0].BucketStartUnixMs);
  return 86400000;
}
function usageSpanMs(){var b=usageState.buckets||[];return b.length?(b[b.length-1].BucketStartUnixMs-b[0].BucketStartUnixMs+usageBucketMs(b)):0;}
var DAY_MS=86400000;
/* Axis labels: times for short ranges, weekday and hour for the week, dates for month and quarter, and
   month and year for the year. "All" picks by its bucket width and span. */
function fmtBucketLabel(ms,rangeId){var d=new Date(ms),w=usageBucketMs(),span=usageSpanMs();
  if(rangeId==="all"){
    if(w>=DAY_MS)return span>300*DAY_MS?d.toLocaleDateString([],{month:"short",year:"numeric"}):d.toLocaleDateString([],{month:"short",day:"numeric"});
    if(span<=DAY_MS)return d.toLocaleTimeString([],{hour:"numeric",minute:"2-digit"});
    if(span<=7*DAY_MS)return d.toLocaleDateString([],{weekday:"short"})+" "+d.toLocaleTimeString([],{hour:"numeric"});
    return d.toLocaleDateString([],{month:"short",day:"numeric"});}
  if(rangeId==="hour"||rangeId==="day")return d.toLocaleTimeString([],{hour:"numeric",minute:"2-digit"});
  if(rangeId==="week")return d.toLocaleDateString([],{weekday:"short"})+" "+d.toLocaleTimeString([],{hour:"numeric"});
  if(rangeId==="year")return d.toLocaleDateString([],{month:"short",year:"numeric"});
  return d.toLocaleDateString([],{month:"short",day:"numeric"});}
/* Long label for tooltips, the heatmap, and the drill-down chip: always precise to the bucket (a date for
   day-or-wider buckets, plus the time for narrower ones once the range spans more than a day). */
function fmtBucketLong(ms){var d=new Date(ms),w=usageBucketMs(),span=usageSpanMs();
  var dateOpts=span>300*DAY_MS?{month:"short",day:"numeric",year:"numeric"}:{month:"short",day:"numeric"};
  if(w>=DAY_MS)return d.toLocaleDateString([],dateOpts);
  var time=d.toLocaleTimeString([],{hour:"numeric",minute:"2-digit"});
  return span>DAY_MS?(d.toLocaleDateString([],dateOpts)+" "+time):time;}
function fmtBucketRange(from,to){
  var w=to-from+1,a=new Date(from),b=new Date(to+1);
  if(w>=DAY_MS){if(w<=DAY_MS)return fmtBucketLong(from);return fmtBucketLong(from)+"–"+fmtBucketLong(to);}
  var sameDay=a.toDateString()===b.toDateString();
  return fmtBucketLong(from)+"–"+(sameDay?b.toLocaleTimeString([],{hour:"numeric",minute:"2-digit"}):fmtBucketLong(to+1));
}
function legendHtml(cfg){
  var h='<div class="chartlegend">';
  if(cfg.kind==="dist"){
    h+='<span><i style="background:'+cfg.c+';opacity:.55"></i>avg–p95</span>';
    h+='<span><i class="line" style="background:'+cfg.c+';opacity:.5"></i>min–max</span>';
    h+='<span><i class="line avgl"></i>avg</span>';
    h+='<span><i class="line" style="background:#dc2626"></i>p99</span>';
  }else{
    cfg.series.forEach(function(sr){h+='<span><i style="background:'+sr.c+'"></i>'+esc(seriesName(sr))+'</span>';});
  }
  return h+'</div>';
}
function axisLabelsHtml(buckets,rangeId){
  var n=buckets.length,step=Math.max(1,Math.ceil(n/8)),xl='',i;
  for(i=0;i<n;i+=step){var pct=(n<=1?50:((i+0.5)/n)*100);xl+='<span style="left:'+pct.toFixed(2)+'%">'+esc(fmtBucketLabel(buckets[i].BucketStartUnixMs,rangeId))+'</span>';}
  return xl;
}
/* The plot is one keyboard stop: Left/Right/Home/End move the column cursor (with its tooltip), Enter or
   Space drills into that column, and a polite live region announces the focused column. */
function plotFrameHtml(svg,cfg,yl,buckets,rangeId){
  var aria=t("us.chart.aria",{chart:cfg.name?t(cfg.name,{dim:usageDimLabel(),metric:usageMetricLabel()}):""});
  return '<div class="uframe"><div class="uy">'+yl+'</div><div class="uplot" id="us_plot" tabindex="0" role="group" aria-label="'+usAttr(aria)+'">'+svg+'<div class="usel" id="us_sel"></div><div class="ucur" id="us_cur"></div><div class="utip" id="us_tip"></div><div class="usr" id="us_live" aria-live="polite"></div></div><div class="ux">'+axisLabelsHtml(buckets,rangeId)+'</div></div>';
}
/* SVG draws only bars + gridlines in a 1000x100 stretched viewBox; axis labels are crisp HTML positioned
   around the plot (so their size is fixed regardless of chart width). */
function barChart(buckets,cfg,rangeId){
  var n=buckets.length;
  var mx=0;buckets.forEach(function(b){var m=b.Metrics||{};var s=0;cfg.series.forEach(function(sr){s+=Math.max(0,sr.g(m)||0);});if(s>mx)mx=s;});
  var ymax=niceMax(mx);
  var VW=1000,VH=100,slot=VW/Math.max(1,n),bw=Math.max(0.5,slot*(n>60?0.82:0.66)),i;
  var svg='<svg viewBox="0 0 '+VW+' '+VH+'" preserveAspectRatio="none">';
  for(i=1;i<4;i++){var gy=VH-(i/4)*VH;svg+='<line class="ugrid" x1="0" y1="'+gy.toFixed(2)+'" x2="'+VW+'" y2="'+gy.toFixed(2)+'"/>';}
  buckets.forEach(function(b,bi){var m=b.Metrics||{},bx=bi*slot+(slot-bw)/2,acc=0;
    cfg.series.forEach(function(sr){var v=Math.max(0,sr.g(m)||0);if(v<=0)return;var hh=(v/ymax)*VH,by=VH-acc-hh;acc+=hh;
      svg+='<rect class="ubar" x="'+bx.toFixed(2)+'" y="'+by.toFixed(2)+'" width="'+bw.toFixed(2)+'" height="'+hh.toFixed(2)+'" style="fill:'+sr.c+'"/>';});});
  svg+='</svg>';
  var yl='';for(i=4;i>=0;i--)yl+='<span>'+esc(cfg.fmt(ymax*i/4))+'</span>';
  return plotFrameHtml(svg,cfg,yl,buckets,rangeId);
}
/* Lines mode of the stacked charts: one 2px line per series through the bucket centers, not stacked (the y-axis tops
   out at the largest single value), in the series colors, with round dot markers when there are at most 48 buckets
   (a zero-length path with a round cap, so the dot stays round in the stretched viewBox). The column cursor,
   tooltip, and drill-down are the plot's, so they work the same as with bars. */
function lineChart(buckets,cfg,rangeId){
  var n=buckets.length,mx=0,i;
  buckets.forEach(function(b){var m=b.Metrics||{};cfg.series.forEach(function(sr){var v=Math.max(0,sr.g(m)||0);if(v>mx)mx=v;});});
  var ymax=niceMax(mx),VW=1000,VH=100,slot=VW/Math.max(1,n);
  var svg='<svg viewBox="0 0 '+VW+' '+VH+'" preserveAspectRatio="none">';
  for(i=1;i<4;i++){var gy=VH-(i/4)*VH;svg+='<line class="ugrid" x1="0" y1="'+gy.toFixed(2)+'" x2="'+VW+'" y2="'+gy.toFixed(2)+'"/>';}
  cfg.series.forEach(function(sr){
    var pts=buckets.map(function(b,bi){var v=Math.max(0,sr.g(b.Metrics||{})||0);return [(bi+0.5)*slot,VH-(v/ymax)*VH];});
    svg+='<path class="uline" d="'+pts.map(function(p,j){return (j?"L":"M")+p[0].toFixed(2)+" "+p[1].toFixed(2);}).join(" ")+'" style="stroke:'+sr.c+'"/>';
    if(n<=48)pts.forEach(function(p){svg+='<path class="udot" d="M'+p[0].toFixed(2)+' '+p[1].toFixed(2)+'h0" style="stroke:'+sr.c+'"/>';});});
  svg+='</svg>';
  var yl='';for(i=4;i>=0;i--)yl+='<span>'+esc(cfg.fmt(ymax*i/4))+'</span>';
  return plotFrameHtml(svg,cfg,yl,buckets,rangeId);
}
/* Distribution ("candlestick") chart: one mark per bucket — a thin min–max wick with end caps, a filled
   avg–p95 box, an avg line, and a p99 tick — so the spread of each time slice's calls is visible. Same
   stretched 1000x100 viewBox as the bar chart; strokes use non-scaling-stroke to stay a constant width. */
function distChart(buckets,cfg,rangeId){
  var n=buckets.length,i;
  var mx=0;buckets.forEach(function(b){var d=cfg.d(b.Metrics||{})||{};if((d.Max||0)>mx)mx=d.Max||0;});
  var ymax=niceMax(mx);
  var VW=1000,VH=100,slot=VW/Math.max(1,n),bw=Math.max(2,slot*(n>60?0.5:0.42));
  function Y(v){var y=VH-((v||0)/ymax)*VH;return y<0?0:(y>VH?VH:y);}
  var svg='<svg viewBox="0 0 '+VW+' '+VH+'" preserveAspectRatio="none">';
  for(i=1;i<4;i++){var gy=VH-(i/4)*VH;svg+='<line class="ugrid" x1="0" y1="'+gy.toFixed(2)+'" x2="'+VW+'" y2="'+gy.toFixed(2)+'"/>';}
  buckets.forEach(function(b,bi){var d=cfg.d(b.Metrics||{})||{};if(!(d.Count>0))return;
    var bx=bi*slot+(slot-bw)/2,cx=bx+bw/2,xr=bx+bw;
    var yMin=Y(d.Min),yMax=Y(d.Max),yAvg=Y(d.Avg),yP95=Y(d.P95),yP99=Y(d.P99);
    var capL=bx+bw*0.22,capR=bx+bw*0.78;
    svg+='<line class="ucwick" x1="'+cx.toFixed(2)+'" y1="'+yMax.toFixed(2)+'" x2="'+cx.toFixed(2)+'" y2="'+yMin.toFixed(2)+'" stroke="'+cfg.c+'"/>';
    svg+='<line class="uccap" x1="'+capL.toFixed(2)+'" y1="'+yMax.toFixed(2)+'" x2="'+capR.toFixed(2)+'" y2="'+yMax.toFixed(2)+'" stroke="'+cfg.c+'"/>';
    svg+='<line class="uccap" x1="'+capL.toFixed(2)+'" y1="'+yMin.toFixed(2)+'" x2="'+capR.toFixed(2)+'" y2="'+yMin.toFixed(2)+'" stroke="'+cfg.c+'"/>';
    var boxH=Math.max(0.6,yAvg-yP95);
    svg+='<rect class="ucbox" x="'+bx.toFixed(2)+'" y="'+yP95.toFixed(2)+'" width="'+bw.toFixed(2)+'" height="'+boxH.toFixed(2)+'" fill="'+cfg.c+'"/>';
    svg+='<line class="ucavg" x1="'+bx.toFixed(2)+'" y1="'+yAvg.toFixed(2)+'" x2="'+xr.toFixed(2)+'" y2="'+yAvg.toFixed(2)+'"/>';
    svg+='<line class="ucp99" x1="'+bx.toFixed(2)+'" y1="'+yP99.toFixed(2)+'" x2="'+xr.toFixed(2)+'" y2="'+yP99.toFixed(2)+'"/>';});
  svg+='</svg>';
  var yl='';for(i=4;i>=0;i--)yl+='<span>'+esc(cfg.fmt(ymax*i/4))+'</span>';
  return plotFrameHtml(svg,cfg,yl,buckets,rangeId);
}
/* Tooltip content for one bucket: its time, then the series values (with a total for stacked charts) or
   the distribution's max/p99/p95/avg/min and sample count. */
function usageTipHtml(b,cfg,rangeId){
  var m=b.Metrics||{},h='<div class="tt">'+esc(fmtBucketLong(b.BucketStartUnixMs))+'</div>';
  if(cfg.kind==="dist"){
    var d=cfg.d(m)||{},f=cfg.fmt;
    if(!(d.Count>0)){h+='<div class="tr"><span class="tk">No calls</span></div>';return h;}
    [["Max",d.Max],["p99",d.P99],["p95",d.P95],["Avg",d.Avg],["Min",d.Min]].forEach(function(r){
      h+='<div class="tr"><span class="tk">'+r[0]+'</span><b>'+esc(f(r[1]||0))+'</b></div>';});
    h+='<div class="tr tot"><span class="tk">Samples</span><b>'+(d.Count||0)+'</b></div>';
    return h;
  }
  var total=0,additive=cfg.series.length>1;
  cfg.series.forEach(function(sr){
    var seg=Math.max(0,sr.g(m)||0);total+=seg;if(sr.tg)additive=false;
    var val=sr.tg?sr.tg(m):seg;
    h+='<div class="tr"><span class="tk"><i style="background:'+sr.c+'"></i>'+esc(seriesName(sr))+'</span><b>'+esc(cfg.fmt(val))+'</b></div>';});
  if(additive)h+='<div class="tr tot"><span class="tk">'+esc(t("us.total"))+'</span><b>'+esc(cfg.fmt(total))+'</b></div>';
  if(cfg.tipExtra)cfg.tipExtra(m).forEach(function(r){h+='<div class="tr"><span class="tk">'+esc(r[0])+'</span><b>'+esc(r[1])+'</b></div>';});
  return h;
}
function usageTipText(b,cfg){var d=document.createElement("div");d.innerHTML=usageTipHtml(b,cfg);return Array.prototype.map.call(d.querySelectorAll(".tt,.tr"),function(x){var k=x.querySelector(".tk"),v=x.querySelector("b");return (k&&v)?(k.textContent+": "+v.textContent):x.textContent;}).join(", ");}
/* Hover and keyboard on the plot: the cursor's x-fraction (or the keyboard cursor) maps to a bucket, its
   column is highlighted, and the tooltip is clamped so it always stays inside the plot. A click, Enter, or
   Space drills into that bucket. The drilled bucket stays highlighted while its chip is shown. */
function wireUsagePlot(buckets,cfg,rangeId){
  var plot=el("us_plot"),tip=el("us_tip"),cur=el("us_cur"),sel=el("us_sel"),live=el("us_live"),n=buckets.length,kIdx=-1;
  if(!plot||!tip||!n)return;
  function place(node,idx){node.style.left=(idx/n*100).toFixed(3)+"%";node.style.width=(100/n).toFixed(3)+"%";node.classList.add("on");}
  function hide(){tip.classList.remove("on");cur.classList.remove("on");}
  function show(idx,x,y){
    var r=plot.getBoundingClientRect();
    tip.innerHTML=usageTipHtml(buckets[idx],cfg,rangeId);tip.classList.add("on");place(cur,idx);
    var pad=8,tw=tip.offsetWidth,th=tip.offsetHeight;
    var tx=x+14;if(tx+tw>r.width-pad)tx=x-14-tw;if(tx<pad)tx=pad;if(tx+tw>r.width-pad)tx=Math.max(pad,r.width-pad-tw);
    var ty=y-th-12;if(ty<pad)ty=y+16;if(ty+th>r.height-pad)ty=Math.max(pad,r.height-pad-th);
    tip.style.left=Math.round(tx)+"px";tip.style.top=Math.round(ty)+"px";}
  function idxAt(ev){var r=plot.getBoundingClientRect(),x=ev.clientX-r.left;var idx=Math.floor((x/r.width)*n);return idx<0?0:(idx>=n?n-1:idx);}
  var dr=usageState.drill;
  if(dr){for(var i=0;i<n;i++){if(buckets[i].BucketStartUnixMs===dr.from){place(sel,i);kIdx=i;break;}}}
  plot.addEventListener("mouseleave",hide);
  plot.addEventListener("mousemove",function(ev){
    var r=plot.getBoundingClientRect(),x=ev.clientX-r.left,y=ev.clientY-r.top;
    if(x<0||y<0||x>r.width||y>r.height){hide();return;}
    show(idxAt(ev),x,y);});
  plot.addEventListener("click",function(ev){drillUsageBucket(buckets,idxAt(ev));});
  function keyShow(){var r=plot.getBoundingClientRect();show(kIdx,(kIdx+0.5)/n*r.width,r.height*0.35);if(live)live.textContent=usageTipText(buckets[kIdx],cfg);}
  plot.addEventListener("focus",function(){var kb=true;try{kb=plot.matches(":focus-visible");}catch(e){}if(!kb)return;if(kIdx<0)kIdx=n-1;keyShow();});
  plot.addEventListener("blur",hide);
  plot.addEventListener("keydown",function(ev){
    var k=ev.key,next=kIdx<0?n-1:kIdx;
    if(k==="ArrowLeft")next=Math.max(0,next-1);else if(k==="ArrowRight")next=Math.min(n-1,next+1);
    else if(k==="Home")next=0;else if(k==="End")next=n-1;
    else if(k==="Enter"||k===" "){ev.preventDefault();if(kIdx>=0)drillUsageBucket(buckets,kIdx);return;}
    else return;
    ev.preventDefault();kIdx=next;keyShow();});
}
/* Drill-down: narrow the per-call history grid to one bucket's window [start, start + width - 1] with the
   current filters, show a removable chip, and scroll the grid into view. */
function drillUsageBucket(buckets,idx){
  var b=buckets[idx];if(!b)return;
  var w=usageBucketMs(buckets),from=b.BucketStartUnixMs;
  usageState.drill={from:from,to:from+w-1};
  renderUsageDrill();loadUsageHistory();
  var sel=el("us_sel");if(sel){sel.style.left=(idx/buckets.length*100).toFixed(3)+"%";sel.style.width=(100/buckets.length).toFixed(3)+"%";sel.classList.add("on");}
  var head=el("us_histhead");if(head&&head.scrollIntoView)head.scrollIntoView({behavior:"smooth",block:"start"});
}
/* ---- Export: CSV (every over-time chart, Usage by, and the heatmap) and PNG ----
   CSV format, shared with Mux.Core's UsageCsv and the VS Code panel (a Touchstone case and a unit test compare them):
   a header row, then one row per bucket (value for Usage by, cell for the heatmap); every line, the last included,
   ends in LF; numbers invariant (. decimal, no thousands separators, no exponent, rounded to six decimals with halves
   away from zero, trailing zeros dropped; NaN and infinity are empty); a cell is quoted (inner quotes doubled) when it
   holds a comma, quote, CR, or LF or starts or ends with a space or tab, after a leading apostrophe on text a
   spreadsheet would run as a formula (starting with =, +, @, tab, CR, or a - that does not begin a number); times in ISO 8601 local time with the UTC
   offset in effect then (2026-11-11T10:15:00-05:00), bucket_end being the next bucket's start. */
function csvNum(v){if(typeof v!=="number"||!isFinite(v))return "";var r=Math.round(Math.abs(v)*1e6)/1e6;if(r===0)return "0";var sg=v<0?"-":"";if(r===Math.floor(r))return sg+r.toFixed(0);return sg+r.toFixed(6).replace(/0+$/,"").replace(/\.$/,"");}
function csvFormulaLike(s){if(!s)return false;var f=s.charAt(0);if(f==="="||f==="+"||f==="@"||f==="\t"||f==="\r")return true;return f==="-"&&(s.length===1||!/^[\p{Nd}.]/u.test(s.slice(1)));}
function csvField(v){if(typeof v==="number")return csvNum(v);var s=v==null?"":""+v;if(csvFormulaLike(s))s="'"+s;return /[",\r\n]|^[ \t]|[ \t]$/.test(s)?'"'+s.replace(/"/g,'""')+'"':s;}
function csvTime(ms,off){if(off==null)off=-new Date(ms).getTimezoneOffset();off=Math.round(off);var d=new Date(ms+off*60000),a=Math.abs(off);
  function p(n,w){n=""+n;while(n.length<(w||2))n="0"+n;return n;}
  return p(d.getUTCFullYear(),4)+"-"+p(d.getUTCMonth()+1)+"-"+p(d.getUTCDate())+"T"+p(d.getUTCHours())+":"+p(d.getUTCMinutes())+":"+p(d.getUTCSeconds())+(off<0?"-":"+")+p(Math.floor(a/60))+":"+p(a%60);}
function usageCsv(header,rows){return [header].concat(rows).map(function(r){return r.map(csvField).join(",")+"\n";}).join("");}
/* The current chart's CSV table, or null when it has nothing to export (the buttons are then disabled). */
var USAGE_CSV_DIST={latency:"TotalMsDist",ttft:"TtftMsDist",stream:"StreamMsDist",throughput:"ThroughputDist"};
function usageCsvTable(){
  var tab=usageState.tab,loaded=usageState.loaded||{},buckets=usageState.buckets||[],w=usageBucketMs(buckets);
  function span(ms){return [csvTime(ms),csvTime(ms+w)];}
  if(tab==="heatmap"){var hm=usageState.heatmap;if(!loaded.heatmap||!heatmapHasUsage(hm))return null;var lay=hm.Layout,rows=[];
    var starts=lay.CellStartsUnixMs||[],out=lay.OutsideWindow||[],order=[];for(var i=0;i<lay.Rows*lay.Columns;i++){if(starts[i]!=null&&!out[i])order.push(i);}
    order.sort(function(a,b){return starts[a]-starts[b];});
    order.forEach(function(j){rows.push([csvTime(starts[j]),csvTime(starts[j]+lay.BucketMs),hm.TotalTokens[j]||0,(hm.Calls||[])[j]||0]);});
    return {header:["cell_start","cell_end","tokens","calls"],rows:rows};}
  if(tab==="breakdown"){if(!loaded.breakdown)return null;var bd=breakdownRows(usageState.breakdown);if(!bd.length)return null;var sm=usageState.summary||{};
    var from=sm.FromUnixMs!=null?sm.FromUnixMs:(buckets.length?buckets[0].BucketStartUnixMs:0),to=sm.ToUnixMs!=null?sm.ToUnixMs:(buckets.length?buckets[buckets.length-1].BucketStartUnixMs+w:from);
    return {header:["bucket_start","bucket_end",usageState.dim,"calls","failed","uncached_input","cached_input","output","total_tokens","cost_usd"],rows:bd.map(function(r){var m=r.Metrics||{};
      return [csvTime(from),csvTime(to),(r.Value==null||!String(r.Value).trim())?"unknown":r.Value,m.Calls||0,m.Errors||0,Math.max(0,(m.InputTokens||0)-(m.CachedTokens||0)),m.CachedTokens||0,m.OutputTokens||0,m.TotalTokens||0,m.CostUsd||0];})};}
  if(tab==="split"){if(!loaded.split)return null;var sd=splitChartData();if(!sd.buckets.length||!sd.cfg.series.length||!sd.buckets.some(function(b){return b.Metrics._split.some(function(v){return v>0;});}))return null;
    return {header:["bucket_start","bucket_end"].concat(sd.cfg.series.map(function(sr){return sr.csv;})),rows:sd.buckets.map(function(b){return span(b.BucketStartUnixMs).concat(sd.cfg.series.map(function(sr){return Math.max(0,sr.g(b.Metrics)||0);}));})};}
  if(!loaded.buckets||!buckets.length||!usageHasCalls(buckets))return null;
  if(USAGE_CSV_DIST[tab]){var f=USAGE_CSV_DIST[tab];return {header:["bucket_start","bucket_end","min","avg","p95","p99","max","count"],rows:buckets.map(function(b){var d=(b.Metrics||{})[f]||{},n=Math.max(0,d.Count||0);
    return span(b.BucketStartUnixMs).concat(n>0?[d.Min||0,d.Avg||0,d.P95||0,d.P99||0,d.Max||0,n]:["","","","","",0]);})};}
  var cfg=CHART_TABS[tab];if(!cfg||cfg.kind!=="bar")return null;
  return {header:["bucket_start","bucket_end"].concat(cfg.series.map(function(sr){return sr.csv;})),rows:buckets.map(function(b){var m=b.Metrics||{};return span(b.BucketStartUnixMs).concat(cfg.series.map(function(sr){return sr.csvg?sr.csvg(m):Math.max(0,sr.g(m)||0);}));})};
}
/* mux-usage-<chart>-<range>-<yyyyMMdd-HHmmss>.<ext>, stamped in local time; <chart> is calls, tokens,
   <metric>-by-<dimension>, cost, latency, ttft, streaming, throughput, usage-by-<dimension>, or heatmap. */
function usageExportName(ext){var d=new Date(),tab=usageState.tab;function p(n){return (n<10?"0":"")+n;}
  var chart=tab==="split"?(usageState.metric+"-by-"+usageState.dim):(tab==="breakdown"?("usage-by-"+usageState.dim):(tab==="stream"?"streaming":tab));
  return "mux-usage-"+chart+"-"+usageState.range+"-"+d.getFullYear()+p(d.getMonth()+1)+p(d.getDate())+"-"+p(d.getHours())+p(d.getMinutes())+p(d.getSeconds())+"."+ext;}
function syncUsageTools(){var ok=!!usageCsvTable();["us_csv","us_png"].forEach(function(id){var b=el(id);if(b){b.disabled=!ok;b.setAttribute("aria-disabled",ok?"false":"true");}});}
function usageDownload(blob,name){var a=document.createElement("a"),url=URL.createObjectURL(blob);a.href=url;a.download=name;a.style.display="none";document.body.appendChild(a);a.click();setTimeout(function(){URL.revokeObjectURL(url);a.remove();},1500);toast(t("us.exp.saved",{file:name}));}
function exportUsageCsv(){var tb=usageCsvTable();if(!tb){toast(t("us.exp.none"),true);return;}usageDownload(new Blob([usageCsv(tb.header,tb.rows)],{type:"text/csv;charset=utf-8"}),usageExportName("csv"));}
/* Save PNG: the chart is SVG plus HTML axis labels and legend, so the whole chart body is redrawn as one standalone
   SVG (each box, border, and text run at its on-screen position, and each chart SVG embedded with its computed
   colors written in, since an image cannot see the page's CSS variables), drawn onto a canvas at 2x. The tooltip,
   cursor, hint line, and failure list are left out. */
var USAGE_PNG_SKIP=".utip,.ucur,.usr,.chartnote,.ufail";
function usageCaptureSvg(root,title){
  var NS="http://www.w3.org/2000/svg",box=root.getBoundingClientRect(),head=title?30:0,W=Math.ceil(box.width),H=Math.ceil(box.height)+head+8;
  var out=document.createElementNS(NS,"svg");
  function add(name,attrs){var e=document.createElementNS(NS,name);for(var k in attrs)e.setAttribute(k,attrs[k]);out.appendChild(e);return e;}
  function solid(c){return !!c&&c!=="transparent"&&!(c.indexOf("rgba(")===0&&parseFloat(c.slice(c.lastIndexOf(",")+1))===0);}
  out.setAttribute("xmlns",NS);out.setAttribute("width",""+W);out.setAttribute("height",""+H);out.setAttribute("viewBox","0 0 "+W+" "+H);
  var panel=root.closest(".chartpanel")||root,pcs=getComputedStyle(panel),bcs=getComputedStyle(document.body);
  add("rect",{x:0,y:0,width:W,height:H,fill:solid(pcs.backgroundColor)?pcs.backgroundColor:(solid(bcs.backgroundColor)?bcs.backgroundColor:"#ffffff")});
  if(title){var tt=add("text",{x:18,y:22,fill:pcs.color,"font-family":pcs.fontFamily,"font-size":14,"font-weight":600});tt.textContent=title;}
  var dx=-box.left,dy=head-box.top,PROPS=["fill","stroke","stroke-width","stroke-opacity","fill-opacity","opacity","visibility","vector-effect","stroke-linecap","stroke-linejoin"];
  function text(node,cs){var str=node.textContent.trim();if(!str)return;var rg=document.createRange();rg.selectNodeContents(node);var r=rg.getBoundingClientRect();if(!(r.width>0))return;
    var e=add("text",{x:(r.left+dx).toFixed(1),y:(r.top+dy+r.height/2).toFixed(1),"dominant-baseline":"central",fill:cs.color,"font-family":cs.fontFamily,"font-size":cs.fontSize,"font-weight":cs.fontWeight});e.textContent=str;}
  function embed(svg,r){var copy=svg.cloneNode(true),src=[svg].concat(Array.prototype.slice.call(svg.querySelectorAll("*"))),dst=[copy].concat(Array.prototype.slice.call(copy.querySelectorAll("*")));
    src.forEach(function(e,i){var cs=getComputedStyle(e),d=dst[i];PROPS.forEach(function(p){var v=cs.getPropertyValue(p);if(v)d.setAttribute(p,v);});d.removeAttribute("class");d.removeAttribute("style");if(cs.display==="none")d.setAttribute("display","none");});
    copy.setAttribute("x",(r.left+dx).toFixed(1));copy.setAttribute("y",(r.top+dy).toFixed(1));copy.setAttribute("width",r.width.toFixed(1));copy.setAttribute("height",r.height.toFixed(1));out.appendChild(copy);}
  function walk(node){var cs=getComputedStyle(node);if(node!==root&&node.matches(USAGE_PNG_SKIP))return;if(cs.display==="none"||cs.visibility==="hidden"||parseFloat(cs.opacity)===0)return;
    var r=node.getBoundingClientRect();if(node.tagName.toLowerCase()==="svg"){if(r.width>0)embed(node,r);return;}
    if(r.width>0&&r.height>0){if(solid(cs.backgroundColor))add("rect",{x:(r.left+dx).toFixed(1),y:(r.top+dy).toFixed(1),width:r.width.toFixed(1),height:r.height.toFixed(1),rx:parseFloat(cs.borderTopLeftRadius)||0,fill:cs.backgroundColor,"fill-opacity":cs.opacity});
      [["Top",0,0,r.width,0],["Bottom",0,r.height,r.width,r.height],["Left",0,0,0,r.height],["Right",r.width,0,r.width,r.height]].forEach(function(b){var bw=parseFloat(cs["border"+b[0]+"Width"])||0;
        if(bw>0&&cs["border"+b[0]+"Style"]!=="none"&&solid(cs["border"+b[0]+"Color"]))add("line",{x1:(r.left+dx+b[1]).toFixed(1),y1:(r.top+dy+b[2]).toFixed(1),x2:(r.left+dx+b[3]).toFixed(1),y2:(r.top+dy+b[4]).toFixed(1),stroke:cs["border"+b[0]+"Color"],"stroke-width":bw});});}
    Array.prototype.forEach.call(node.childNodes,function(c){if(c.nodeType===3)text(c,cs);else if(c.nodeType===1)walk(c);});}
  walk(root);
  return {svg:out,width:W,height:H};
}
function usageRasterize(cap,done){var img=new Image();img.onload=function(){var c=document.createElement("canvas");c.width=cap.width*2;c.height=cap.height*2;var g=c.getContext("2d");g.scale(2,2);g.drawImage(img,0,0,cap.width,cap.height);
  try{c.toBlob(function(b){done(b);},"image/png");}catch(e){done(null);}};img.onerror=function(){done(null);};
  img.src="data:image/svg+xml;charset=utf-8,"+encodeURIComponent(new XMLSerializer().serializeToString(cap.svg));}
function exportUsagePng(){if(!usageCsvTable()){toast(t("us.exp.none"),true);return;}
  var tabBtn=document.querySelector('#us_tabs button[data-tab="'+usageState.tab+'"]'),rb=document.querySelector("#us_range button.active");
  var title="mux · "+(tabBtn?tabBtn.textContent:usageState.tab)+" · "+(rb?rb.textContent:usageState.range),name=usageExportName("png");
  usageRasterize(usageCaptureSvg(el("us_chart"),title),function(blob){if(!blob){toast(t("us.exp.none"),true);return;}usageDownload(blob,name);});}
function clearUsageDrill(){usageState.drill=null;renderUsageDrill();loadUsageHistory();var sel=el("us_sel");if(sel)sel.classList.remove("on");}
function renderUsageDrill(){
  var host=el("us_drill");if(!host)return;var dr=usageState.drill;
  if(!dr){host.innerHTML="";return;}
  var label=t("us.drill",{range:fmtBucketRange(dr.from,dr.to)});
  host.innerHTML='<span class="uchip" id="us_drill_chip">'+esc(label)+'<button type="button" id="us_drill_clear" title="'+usAttr(t("us.drill.clear"))+'" aria-label="'+usAttr(t("us.drill.clear"))+'">×</button></span>';
  el("us_drill_clear").addEventListener("click",clearUsageDrill);
}
/* History table — the shared data grid (sort/filter/paginate/columns), row-click opens a detail modal.
   With a drill-down window it lists only that bucket's calls (explicit from/to plus the current filters). */
var _uhist=[],_uhistTotal=0,_sessTitles={};
function sessName(id){if(!id)return "—";return _sessTitles[id]||(id.length>8?id.slice(0,8):id);}
function loadUsageHistory(){_reload["usage_history_list"]=loadUsageHistory;gridLoading("usage_history_list");
  var q=usageQuery("&page=1&pageSize=500",usageState.drill);
  api("/v3.0/api/sessions").then(function(r){var it=(r&&r.Items)||[];_sessTitles={};it.forEach(function(s){_sessTitles[s.Id]=s.Title||s.Id;});}).catch(function(){}).then(function(){
    return api("/v3.0/api/usage/events?"+q);
  }).then(function(pg){if(q!==usageQuery("&page=1&pageSize=500",usageState.drill))return;_uhist=(pg&&pg.Items)||[];_uhistTotal=(pg&&pg.TotalCount)||0;renderUsageHistory();}).catch(function(e){gridError("usage_history_list",e.message);});}
function renderUsageHistory(){
  renderGrid("usage_history_list",[
    {h:"When",tip:"Call completion time",get:function(r){return esc(fmtWhenAbs(r.TimestampUnixMs));}},
    {h:"Conversation",tip:"The conversation this call belongs to",get:function(r){return esc(sessName(r.SessionId));}},
    {h:"Endpoint",get:function(r){return esc(r.EndpointName);}},
    {h:"In",mono:true,tip:"Input tokens",get:function(r){return fmtTok(r.InputTokens);}},
    {h:"Cached",mono:true,tip:"Cache-read tokens",get:function(r){return fmtTok(r.CachedTokens);}},
    {h:"Out",mono:true,tip:"Output tokens",get:function(r){return fmtTok(r.OutputTokens);}},
    {h:"TTFT",mono:true,tip:"Time to first token",get:function(r){return r.TimeToFirstTokenMs!=null?fmtMsCompact(r.TimeToFirstTokenMs):"—";}},
    {h:"Latency",mono:true,tip:"Total request duration",get:function(r){return r.TotalMs!=null?fmtMsCompact(r.TotalMs):"—";}},
    {h:"tok/s",mono:true,tip:"Output throughput",get:function(r){return r.TokensPerSecond!=null?r.TokensPerSecond.toFixed(0):"—";}},
    {h:"Cost",mono:true,get:function(r){return fmtUsd(r.CostUsd);}},
    {h:"Status",get:function(r){return r.Success?'<span class="ubadge ok">ok</span>':'<span class="ubadge err">'+esc(r.ErrorCode||"error")+'</span>';}}
  ],_uhist,{icon:"🗒️",msg:"No calls recorded in this window."});
}
function delUsageRow(i){var r=_uhist[i];if(!r)return;confirmModal("Delete this usage record? This cannot be undone.",function(){
  api("/v3.0/api/usage/events?id="+encodeURIComponent(r.Id),"DELETE").then(function(){toast("Deleted");refreshUsage();}).catch(function(e){toast(e.message,true);});});}
function viewUsageRow(i){var r=_uhist[i];if(!r)return;
  function sec(title,pairs){var h='<div class="udetail-sec"><h5>'+esc(title)+'</h5><div class="udetail-kv">';pairs.forEach(function(kv){h+='<div><div class="k">'+esc(kv[0])+'</div><div class="v">'+esc(""+kv[1])+'</div></div>';});return h+'</div></div>';}
  var badge=r.Success?'<span class="ubadge ok">success</span>':'<span class="ubadge err">'+esc(r.ErrorCode||"error")+'</span>';
  var body='<div class="udetail">'+
    '<div class="udetail-hd"><div><div class="mdl">'+esc(r.Model)+'</div><div class="when">'+esc(fmtWhenAbs(r.TimestampUnixMs))+'</div></div>'+badge+'</div>'+
    sec("Identity",[["Endpoint",r.EndpointName],["Provider",r.AdapterType||"—"],["Call kind",r.CallKind],["Command",r.Command||"—"],["Session",r.SessionId||"—"],["Host",r.BaseHost||"—"]])+
    sec("Tokens",[["Input",fmtTok(r.InputTokens)],["Cached",fmtTok(r.CachedTokens)],["Output",fmtTok(r.OutputTokens)],["Reasoning",fmtTok(r.ReasoningTokens)],["Total",fmtTok(r.TotalTokens)],["Reasoning effort",r.AppliedReasoningEffort||"—"]])+
    sec("Timing",[["Time to first token",r.TimeToFirstTokenMs!=null?fmtMsCompact(r.TimeToFirstTokenMs):"—"],["Streaming time",r.StreamingMs!=null?fmtMsCompact(r.StreamingMs):"—"],["Total latency",r.TotalMs!=null?fmtMsCompact(r.TotalMs):"—"],["Throughput",r.TokensPerSecond!=null?(r.TokensPerSecond.toFixed(1)+" tok/s"):"—"],["Finish reason",r.FinishReason||"—"]])+
    sec("Cost",[["Derived cost",fmtUsd(r.CostUsd)]])+
  '</div>';
  openModal("Call details",body,[{label:t("act.viewjson"),onClick:function(){viewJson("Usage event",r);}},{label:t("act.close"),primary:true,onClick:closeModal}],true);
}
/* ================= Pricing ================= */
var _pr2=[],_prVersion="";
function loadPricing(){_reload["pricing_list"]=loadPricing;gridLoading("pricing_list");
  api("/v3.0/api/usage/pricing").then(function(tb){_prVersion=(tb&&tb.version)||"";_pr2=[];var models=(tb&&tb.models)||{};
    for(var k in models){if(Object.prototype.hasOwnProperty.call(models,k)){var m=models[k]||{};_pr2.push({Model:k,Input:m.inputPerMTok||0,Cached:m.cachedInputPerMTok||0,Output:m.outputPerMTok||0});}}
    _pr2.sort(function(a,b){return a.Model<b.Model?-1:(a.Model>b.Model?1:0);});renderPricing();
  }).catch(function(e){gridError("pricing_list",e.message);});}
function renderPricing(){renderGrid("pricing_list",[
  {h:"Model",mono:true,get:function(r){return esc(r.Model);}},
  {h:"Input $/Mtok",mono:true,tip:"USD per million uncached prompt tokens",get:function(r){return "$"+(+r.Input).toFixed(2);}},
  {h:"Cached $/Mtok",mono:true,tip:"USD per million cache-read tokens",get:function(r){return "$"+(+r.Cached).toFixed(2);}},
  {h:"Output $/Mtok",mono:true,tip:"USD per million completion tokens",get:function(r){return "$"+(+r.Output).toFixed(2);}}
],_pr2,{icon:"💲",msg:"No model rates yet. Unknown models cost nothing until you add a rate.",add:"+ Add model"});}
function priceFields(isEdit){return [
  {id:"Model",label:"Model",disabled:isEdit,tip:"The model identifier as reported by the provider — the same value as the endpoint's model field."},
  {id:"Input",label:"Input rate",sub:"(USD / Mtok)",type:"number",step:"0.01",tip:"Price per million uncached prompt tokens."},
  {id:"Cached",label:"Cached input rate",sub:"(USD / Mtok)",type:"number",step:"0.01",tip:"Price per million cache-read prompt tokens — usually a fraction of the input rate."},
  {id:"Output",label:"Output rate",sub:"(USD / Mtok)",type:"number",step:"0.01",tip:"Price per million completion tokens."}];}
function openPrice(i,prefill){var isEdit=i>=0,e=isEdit?_pr2[i]:(prefill||{Input:0,Cached:0,Output:0});
  formModal(isEdit?"Edit model pricing":"Add model pricing",priceFields(isEdit),e,function(v){
    if(!v.Model){toast(t("toast.nameReq"),true);return;}
    var list=_pr2.slice();
    if(isEdit)list[i]=v;else{for(var j=0;j<list.length;j++){if((""+list[j].Model).toLowerCase()===(""+v.Model).toLowerCase()){toast('"'+v.Model+'" already has a rate.',true);return;}}list.push(v);}
    savePricingList(list);});}
function delPrice(i){var m=_pr2[i];if(!m)return;confirmModal('Remove pricing for "'+m.Model+'"?',function(){var list=_pr2.slice();list.splice(i,1);savePricingList(list);});}
function savePricingList(list){var models={};list.forEach(function(r){if(r.Model)models[r.Model]={inputPerMTok:+r.Input||0,cachedInputPerMTok:+r.Cached||0,outputPerMTok:+r.Output||0};});
  busyModal(true);api("/v3.0/api/usage/pricing","PUT",{version:_prVersion,models:models}).then(function(tb){_prVersion=(tb&&tb.version)||_prVersion;closeModal();loadPricing();toast(t("toast.saved"));}).catch(function(e){toast(e.message,true);}).finally(function(){busyModal(false);});
}
var VIEW_LOADERS={home:loadHome,chat:loadChat,endpoints:loadEndpointsAdmin,mcp:loadMcp,prompts:loadPrompts,subagents:loadSubagents,hooks:loadHooks,commands:loadHooks,keybindings:loadKeybindings,skills:loadSkills,sessions:loadSessions,usage:loadUsage,pricing:loadPricing,settings:loadSettings};
function loadStatus(){api("/v3.0/api/health").then(function(h){
  var p=el("statusPill");if(p){p.textContent=(h.Status||"—");p.className="badge status"+(h.Status==="healthy"?" ok":"");}
  var v=el("badgeVersion");if(v)v.textContent=h.Version?("v"+h.Version):"";
  var u=el("badgeUptime");if(u)u.textContent=h.Uptime?("up "+h.Uptime):"";
}).catch(function(){var p=el("statusPill");if(p){p.textContent="offline";p.className="badge status err";}});}
function switchView(view){
  document.querySelectorAll(".nav-item").forEach(function(n){n.classList.toggle("active",n.dataset.view===view);});
  document.querySelectorAll(".view").forEach(function(v){v.classList.remove("active");});
  el("view-"+view).classList.add("active");
  el("viewTitle").textContent=viewTitle(view);
  document.title="mux · "+viewTitle(view);
  el("app").classList.remove("navopen");if(typeof navSync==="function")navSync();
  if(VIEW_LOADERS[view])VIEW_LOADERS[view]();
}
/* ================= Color palettes (shared with the TUI, desktop app, and VS Code) ================= */
/* The palette list and the active choice come from /v3.0/api/palettes (settings.json colorPalette). Mux and
   Mux Light keep the dashboard's own hand-tuned light/dark styles; every other palette maps its fourteen roles
   onto the page's CSS custom properties. The last applied palette is cached per browser so a reload paints in
   it before the API answers. */
var PALETTES=null;
var PALETTE_VARS=["--bg","--panel","--panel-2","--line","--text","--muted","--accent","--accent-2","--accent-text","--danger","--warning","--info","--hover","--sidebar","--sidebar-text","--sidebar-muted","--heat-0"];
function hexRgb(h){h=(""+(h||"")).replace("#","");if(h.length===3)h=h[0]+h[0]+h[1]+h[1]+h[2]+h[2];var n=parseInt(h,16);return isNaN(n)||h.length!==6?null:[(n>>16)&255,(n>>8)&255,n&255];}
function hexMix(a,b,t){var x=hexRgb(a),y=hexRgb(b);if(!x||!y)return a;var o="#";for(var i=0;i<3;i++){var v=Math.round(x[i]+(y[i]-x[i])*t);o+=(v<16?"0":"")+v.toString(16);}return o;}
function paletteCss(p){var c=p.Colors||{},dark=!!p.Dark;
  return {"--bg":c.background,"--panel":c.surface,"--panel-2":c.surfaceAlt,"--line":c.border,"--text":c.text,"--muted":c.muted,
    "--accent":c.accent,"--accent-2":hexMix(c.accent,c.background,0.22),"--accent-text":c.accentText,"--danger":c.error,"--warning":c.warning,"--info":c.info,
    "--hover":hexMix(c.surface,c.text,0.07),
    "--sidebar":dark?hexMix(c.background,"#000000",0.3):hexMix(c.text,"#000000",0.12),
    "--sidebar-text":dark?c.text:c.background,"--sidebar-muted":dark?c.muted:hexMix(c.background,c.text,0.4),
    "--heat-0":hexMix(c.surface,c.text,0.1)};}
function applyPalette(p){if(!p)return;var root=document.documentElement,native=(p.Id==="mux"||p.Id==="mux-light");
  root.setAttribute("data-theme",p.Dark?"dark":"light");root.setAttribute("data-palette",p.Id);
  for(var i=0;i<PALETTE_VARS.length;i++)root.style.removeProperty(PALETTE_VARS[i]);
  if(!native){var css=paletteCss(p);for(var k in css)if(css[k])root.style.setProperty(k,css[k]);}
  var c=p.Colors||{};root.style.setProperty("--cursor",c.cursor||c.accent);root.style.setProperty("--selection",c.selection||c.surfaceAlt);
  try{localStorage.setItem("mux.palette",JSON.stringify(p));localStorage.setItem("mux.theme",p.Dark?"dark":"light");}catch(e){}}
function systemDark(){try{return window.matchMedia&&window.matchMedia("(prefers-color-scheme: dark)").matches;}catch(e){return false;}}
function findPalette(id){if(!PALETTES)return null;for(var i=0;i<PALETTES.Palettes.length;i++)if(PALETTES.Palettes[i].Id===id)return PALETTES.Palettes[i];return null;}
// The active choice: the shared colorPalette, else this browser's legacy light/dark toggle (light by default).
function activePaletteId(){var id=PALETTES&&PALETTES.Active;
  if(!id){var legacy=null;try{legacy=localStorage.getItem("mux.theme");}catch(e){}id=legacy==="dark"?"mux":"mux-light";}
  return id;}
function resolvePalette(id){if(id==="system")id=systemDark()?"mux":"mux-light";return findPalette(id)||findPalette("mux-light");}
function loadPalettes(){return api("/v3.0/api/palettes").then(function(d){PALETTES=d;applyPalette(resolvePalette(activePaletteId()));return d;});}
function setActivePalette(id){return api("/v3.0/api/palettes/active","PUT",{Id:id}).then(function(d){PALETTES=d;applyPalette(resolvePalette(id));});}
function paletteSwatches(p){var c=p.Colors||{},keys=["background","surface","accent","text","cursor","success","warning","error"],h="";
  for(var i=0;i<keys.length;i++)h+='<span class="pal-dot" style="background:'+esc(c[keys[i]]||"transparent")+'" title="'+esc(keys[i])+'"></span>';return h;}
function openPalettePicker(){
  var show=function(){var active=activePaletteId(),h='<div class="pal-grid">';
    h+='<button class="pal-card'+(active==="system"?" active":"")+'" data-pal="system"><div class="pal-name">'+esc(t("pal.system"))+'</div><div class="pal-dots">'+paletteSwatches(findPalette("mux-light")||{})+paletteSwatches(findPalette("mux")||{})+'</div></button>';
    PALETTES.Palettes.forEach(function(p){h+='<button class="pal-card'+(p.Id===active?" active":"")+'" data-pal="'+esc(p.Id)+'" style="background:'+esc(p.Colors.background)+';color:'+esc(p.Colors.text)+';border-color:'+esc(p.Colors.border)+'">'
      +'<div class="pal-name">'+esc(p.Name)+(p.BuiltIn?'':' <span class="pal-tag" style="color:'+esc(p.Colors.accent)+'">'+esc(t("pal.custom"))+'</span>')+'</div>'
      +'<div class="pal-sample" style="background:'+esc(p.Colors.surfaceAlt)+';color:'+esc(p.Colors.text)+'"><span style="color:'+esc(p.Colors.accent)+'">&gt;</span> mux<span class="pal-caret" style="background:'+esc(p.Colors.cursor)+'"></span></div>'
      +'<div class="pal-dots">'+paletteSwatches(p)+'</div></button>';});
    h+='</div><div class="hint" style="margin-top:10px">'+esc(t("pal.hint"))+'</div>';
    var cur=findPalette(active);
    var buttons=[{label:t("pal.new"),onClick:function(){openPaletteForm(null,cur||findPalette("mux"));}}];
    if(cur&&!cur.BuiltIn)buttons.push({label:t("pal.edit"),onClick:function(){openPaletteForm(cur,cur);}});
    buttons.push({label:t("act.close"),primary:true,onClick:closeModal});
    openModal(t("pal.title"),h,buttons,true);
    var cards=el("modalBody").querySelectorAll("[data-pal]");
    for(var i=0;i<cards.length;i++)cards[i].addEventListener("click",function(){var id=this.getAttribute("data-pal");
      setActivePalette(id).then(function(){show();}).catch(function(e){toast(e.message,true);});});};
  (PALETTES?Promise.resolve(PALETTES):loadPalettes()).then(show).catch(function(e){toast(e.message,true);});}
var PALETTE_ROLES=["background","surface","surfaceAlt","border","text","muted","accent","accentText","cursor","selection","success","warning","error","info"];
function openPaletteForm(existing,seed){var isEdit=!!existing,bases=PALETTES.Palettes.filter(function(p){return !existing||p.Id!==existing.Id;}).map(function(p){return p.Id;});
  var fields=[{id:"Id",label:t("pal.id"),placeholder:"my-palette",tip:t("pal.idTip"),disabled:isEdit},{id:"Name",label:t("pal.name")},
    {id:"Dark",label:t("pal.dark"),type:"checkbox"},{id:"Base",label:t("pal.base"),type:"select",options:[""].concat(bases),tip:t("pal.baseTip")},{type:"section",label:t("pal.colors")}];
  PALETTE_ROLES.forEach(function(r){fields.push({id:"c_"+r,label:r,type:"color"});});
  var v={Id:isEdit?existing.Id:"",Name:isEdit?existing.Name:(seed.Name+" copy"),Dark:!!seed.Dark,Base:isEdit?(existing.Base||""):(seed.BuiltIn?seed.Id:(seed.Base||""))};
  PALETTE_ROLES.forEach(function(r){v["c_"+r]=(seed.Colors||{})[r]||"";});
  var extra=isEdit?[{label:t("pal.delete"),danger:true,onClick:function(){confirmModal(t("pal.deleteConfirm",{name:existing.Name}),function(){
      api("/v3.0/api/palettes?id="+encodeURIComponent(existing.Id),"DELETE").then(function(d){PALETTES=d;applyPalette(resolvePalette(activePaletteId()));toast(t("toast.deleted"));closeModal();}).catch(function(e){toast(e.message,true);});});}}]:[];
  formModal(isEdit?t("pal.edit"):(""+t("pal.new")).replace(/…$/,""),fields,v,function(o){var colors={};PALETTE_ROLES.forEach(function(r){var x=(o["c_"+r]||"").trim();if(x)colors[r]=x;});
    var body={Activate:true,Palette:{Id:isEdit?existing.Id:(o.Id||"").trim(),Name:(o.Name||"").trim(),Dark:!!o.Dark,Base:o.Base||null,Colors:colors}};
    api("/v3.0/api/palettes","PUT",body).then(function(d){PALETTES=d;var saved=findPalette(body.Palette.Id.toLowerCase());if(saved)applyPalette(saved);closeModal();toast(t("pal.saved"));}).catch(function(e){toast(e.message,true);});},true,extra);
  wireColorFields();}
// Pairs each color field's text input with a native color picker and keeps them in sync.
function wireColorFields(){var pickers=el("modalBody").querySelectorAll("input[data-color-for]");
  for(var i=0;i<pickers.length;i++){(function(pk){var txt=el(pk.getAttribute("data-color-for"));if(!txt)return;
    var sync=function(){var r=hexRgb(txt.value);if(r)pk.value="#"+r.map(function(n){return (n<16?"0":"")+n.toString(16);}).join("");};sync();
    pk.addEventListener("input",function(){txt.value=pk.value;});txt.addEventListener("input",sync);})(pickers[i]);}}
/* Import models: ask the endpoint's backend which models its credentials can use, then add the chosen ones as
   copies of the endpoint (cloned on the server so stored keys carry over). */
function importEpModels(i){var src=_ep[i];if(!src)return;toast(t("ep.importQuerying",{name:src.Name}));
  api("/v3.0/api/endpoints/models?name="+encodeURIComponent(src.Name)).then(function(r){
    if(!r||!r.Success){toast((r&&r.ErrorMessage)||t("ep.importFailed"),true);return;}
    var have={};_ep.forEach(function(e){if(e.AdapterType===src.AdapterType&&(""+(e.BaseUrl||"")).replace(/\/+$/,"")===(""+(src.BaseUrl||"")).replace(/\/+$/,""))have[(e.Model||"").toLowerCase()]=1;});
    var fresh=(r.Models||[]).filter(function(m){return !have[(m||"").toLowerCase()];});
    if(!fresh.length){toast(t("ep.importNone"));return;}
    var h='<div class="hint" style="margin-bottom:8px">'+esc(t("ep.importHint"))+'</div><div class="imp-list">';
    fresh.forEach(function(m,k){h+='<label class="imp-row"><input type="checkbox" value="'+esc(m)+'"> <span class="mono">'+esc(m)+'</span></label>';});
    h+='</div>';
    openModal(t("ep.importTitle",{name:src.Name}),h,[{label:t("act.cancel"),onClick:closeModal},{label:t("ep.importBtn"),primary:true,onClick:function(){
      var picked=[],bs=el("modalBody").querySelectorAll(".imp-row input:checked");for(var j=0;j<bs.length;j++)picked.push(bs[j].value);
      if(!picked.length){closeModal();return;}
      api("/v3.0/api/endpoints/import","POST",{Source:src.Name,Models:picked}).then(function(d){_ep=(d&&d.Items)||_ep;closeModal();renderEp();loadEndpoints();toast(t("ep.importAdded",{n:picked.length}));}).catch(function(e){toast(e.message,true);});}}],true);
  }).catch(function(e){toast(e.message,true);});}
// Legacy light/dark entry point, kept for callers and tests: maps onto the Mux / Mux Light palettes.
function applyTheme(mode){var p=findPalette(mode==="dark"?"mux":"mux-light");if(p)applyPalette(p);
  else{document.documentElement.setAttribute("data-theme",mode);try{localStorage.setItem("mux.theme",mode);}catch(e){}}}

document.querySelectorAll(".nav-item").forEach(function(n){n.addEventListener("click",function(){switchView(n.dataset.view);});});
el("themeBtn").addEventListener("click",openPalettePicker);
el("sendBtn").addEventListener("click",function(){if(busy)stopChat();else sendChat();});
el("newChatBtn").addEventListener("click",newChat);
el("delMultiBtn").addEventListener("click",function(){if(convoSel)exitConvoSelect();else enterConvoSelect();});
el("convoSelAll").addEventListener("click",convoSelAll);
el("convoSelDelete").addEventListener("click",convoSelDelete);
el("convoSelCancel").addEventListener("click",exitConvoSelect);
// Drag the conversation list's right edge to resize it. The width is a per-browser convenience in localStorage
// (guarded: storage can be unavailable); double-click resets to the default, and Left/Right adjust when focused.
(function(){
  var r=el("convoResizer"),wrap=document.querySelector(".chatwrap");if(!r||!wrap)return;
  var KEY="mux.convosWidth",MIN=180,MAX=640;
  // The chat view may be hidden when this runs (clientWidth 0), so fall back to the window width.
  function maxW(){var w=wrap.clientWidth||window.innerWidth;return Math.max(MIN,Math.min(MAX,Math.floor(w*0.6)));}
  function cur(){var c=document.querySelector(".convos");return c?c.getBoundingClientRect().width:248;}
  function apply(w){w=Math.round(Math.max(MIN,Math.min(maxW(),w)));wrap.style.setProperty("--convos-w",w+"px");return w;}
  function save(w){try{localStorage.setItem(KEY,String(w));}catch(e){}}
  try{var saved=parseInt(localStorage.getItem(KEY),10);if(saved>0)apply(saved);}catch(e){}
  r.addEventListener("pointerdown",function(e){
    if(e.button!==0)return;e.preventDefault();
    try{r.setPointerCapture(e.pointerId);}catch(x){}
    r.classList.add("dragging");document.body.classList.add("resizing-convos");
    var left=wrap.getBoundingClientRect().left,last=null;
    function move(ev){last=apply(ev.clientX-left);}
    function up(ev){try{r.releasePointerCapture(ev.pointerId);}catch(x){}
      r.classList.remove("dragging");document.body.classList.remove("resizing-convos");
      r.removeEventListener("pointermove",move);r.removeEventListener("pointerup",up);r.removeEventListener("pointercancel",up);
      if(last!==null)save(last);}
    r.addEventListener("pointermove",move);r.addEventListener("pointerup",up);r.addEventListener("pointercancel",up);
  });
  r.addEventListener("dblclick",function(){wrap.style.removeProperty("--convos-w");try{localStorage.removeItem(KEY);}catch(e){}});
  r.addEventListener("keydown",function(e){
    if(e.key!=="ArrowLeft"&&e.key!=="ArrowRight")return;e.preventDefault();
    save(apply(cur()+(e.key==="ArrowRight"?16:-16)));
  });
})();
el("refreshConvosBtn").addEventListener("click",function(){loadConvos();toast("Refreshed");});
el("endpointSelect").addEventListener("change",recordModelSwitch);
el("saveSettingsBtn").addEventListener("click",saveSettings);
el("cloudSignInBtn").addEventListener("click",cloudSignIn);
el("cloud_server").addEventListener("input",cloudSignupUpdate);
el("cloudSignOutBtn").addEventListener("click",cloudSignOut);
el("cloud_remoteApproval").addEventListener("change",function(){cloudSetRemoteApproval(el("cloud_remoteApproval").checked);});
el("cloud_password").addEventListener("keydown",function(e){if(e.key==="Enter")cloudSignIn();});
el("reloadSettingsBtn").addEventListener("click",loadSettings);
/* modal close wiring */
el("modalX").addEventListener("click",closeModal);
el("modalOverlay").addEventListener("click",function(e){if(e.target===el("modalOverlay"))closeModal();});
document.addEventListener("keydown",function(e){if(e.key==="Escape"){closeMenu();if(el("modalOverlay").classList.contains("show"))closeModal();else if(convoSel)exitConvoSelect();}});
document.addEventListener("click",closeMenu);
window.addEventListener("scroll",closeMenu,true);
window.addEventListener("resize",closeMenu);
/* retry on load-error panels */
document.addEventListener("click",function(e){var r=e.target.closest?e.target.closest("[data-retry]"):null;if(r){var fn=_reload[r.getAttribute("data-retry")];if(fn)fn();}});
/* copy server url + mobile drawer nav */
on("copyUrlBtn",function(){copyText(location.host+BASE,el("copyUrlBtn"));});
function navNarrow(){try{return window.matchMedia("(max-width:820px)").matches;}catch(e){return false;}}
function navSync(){var app=el("app"),b=el("hamburger"),shown=navNarrow()?app.classList.contains("navopen"):!app.classList.contains("navcollapsed");var lbl=shown?"Hide navigation":"Show navigation";b.title=lbl;b.setAttribute("aria-label",lbl);b.setAttribute("aria-expanded",shown?"true":"false");}
on("hamburger",function(){var app=el("app");if(navNarrow()){app.classList.toggle("navopen");}else{var c=app.classList.toggle("navcollapsed");try{localStorage.setItem("mux.navCollapsed",c?"1":"0");}catch(e){}}navSync();});
try{if(localStorage.getItem("mux.navCollapsed")==="1")el("app").classList.add("navcollapsed");}catch(e){}
try{window.matchMedia("(max-width:820px)").addEventListener("change",navSync);}catch(e){}
navSync();
on("navscrim",function(){el("app").classList.remove("navopen");});
/* focus trap inside the modal */
document.addEventListener("keydown",function(e){
  if(e.key!=="Tab"||!el("modalOverlay").classList.contains("show"))return;
  var f=el("modalBox").querySelectorAll('a[href],button:not([disabled]),input:not([disabled]),select:not([disabled]),textarea:not([disabled])');
  if(!f.length)return;var first=f[0],last=f[f.length-1];
  if(e.shiftKey&&document.activeElement===first){e.preventDefault();last.focus();}
  else if(!e.shiftKey&&document.activeElement===last){e.preventDefault();first.focus();}
});
/* per-domain add/reload buttons */
function on(id,fn){var e=el(id);if(e)e.addEventListener("click",fn);}
on("endpoints_add",function(){openEp(-1);});on("endpoints_reload",loadEndpointsAdmin);on("endpoints_setup",startSetupWizard);
on("mcp_add",function(){openMcp(-1);});on("mcp_reload",loadMcp);
on("prompts_add",function(){openPr(-1);});on("prompts_reload",loadPrompts);on("catalog_reload",loadCatalog);
on("subagents_add",function(){openSa(-1);});on("subagents_reload",loadSubagents);
on("hooks_add",function(){openHook(-1);});on("hooks_reload",loadHooks);
on("cmds_add",function(){openCmd(-1);});on("commands_reload",loadHooks);
on("keybindings_add",function(){openKb(-1);});on("keybindings_reload",loadKeybindings);
on("skills_add",function(){openSk(null);});on("skills_packs",openPacks);on("skills_reload",loadSkills);(function(){var sc=el("sk_cat");if(sc)sc.addEventListener("change",function(){_skCat=sc.value;renderSk();});})();loadSkCats();on("sessions_reload",loadSessions);on("sessions_delmulti",deleteMultiple);
on("usage_refresh",refreshUsage);on("pricing_add",function(){openPrice(-1);});on("pricing_reload",loadPricing);
/* row context-menus + row-click-to-edit + empty-state add */
wireTable("endpoints_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openEp(i);}},{label:t("act.duplicate"),run:function(){openEp(-1,dupOf(_ep[i],"Name"));}},{label:t("ep.import"),run:function(){importEpModels(i);}},{label:t("act.viewjson"),run:function(){viewJson("Endpoint · "+_ep[i].Name,_ep[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delEp(_ep[i].Name);}}];},row:function(i){openEp(i);},add:function(){openEp(-1);}});
wireTable("mcp_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openMcp(i);}},{label:t("act.duplicate"),run:function(){openMcp(-1,dupOf(_mcp[i],"Name"));}},{label:t("act.validate"),run:function(){validateMcp(_mcp[i].Name);}},{label:t("act.viewjson"),run:function(){viewJson("MCP server · "+_mcp[i].Name,_mcp[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delMcp(_mcp[i].Name);}}];},row:function(i){openMcp(i);},add:function(){openMcp(-1);}});
wireTable("prompts_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openPr(i);}},{label:t("act.duplicate"),run:function(){openPr(-1,dupOf(_pr[i],"Name"));}},{label:t("act.viewjson"),run:function(){viewJson("Prompt profile · "+_pr[i].Name,_pr[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delPr(i);}}];},row:function(i){openPr(i);},add:function(){openPr(-1);}});
wireTable("catalog_list",{menu:function(i){var c=_cat[i];var items=[];if(c.Editable){items.push({label:t("act.edit"),run:function(){openCat(i);}});if(c.Overridden)items.push({label:t("act.reset"),run:function(){resetCat(i);}});}else{items.push({label:t("act.view"),run:function(){openCat(i);}});}items.push({label:t("act.viewjson"),run:function(){viewJson("Prompt · "+c.Key,c);}});return items;},row:function(i){openCat(i);}});
wireTable("subagents_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openSa(i);}},{label:t("act.duplicate"),run:function(){openSa(-1,dupOf(_sa[i],"Name"));}},{label:t("act.viewjson"),run:function(){viewJson("Subagent · "+_sa[i].Name,_sa[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delSa(i);}}];},row:function(i){openSa(i);},add:function(){openSa(-1);}});
wireTable("hooks_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openHook(i);}},{label:t("act.duplicate"),run:function(){openHook(-1,dupOf(_hooks.Hooks[i],null));}},{label:t("act.viewjson"),run:function(){viewJson("Hook",_hooks.Hooks[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delHook(i);}}];},row:function(i){openHook(i);},add:function(){openHook(-1);}});
wireTable("cmds_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openCmd(i);}},{label:t("act.duplicate"),run:function(){openCmd(-1,dupOf(_hooks.Commands[i],"Name"));}},{label:t("act.viewjson"),run:function(){viewJson("Command · /"+_hooks.Commands[i].Name,_hooks.Commands[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delCmd(i);}}];},row:function(i){openCmd(i);},add:function(){openCmd(-1);}});
wireTable("keybindings_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openKb(i);}},{label:t("act.duplicate"),run:function(){openKb(-1,dupOf(_kb[i],"CommandId"));}},{label:t("act.viewjson"),run:function(){viewJson("Keybinding · "+_kb[i].CommandId,_kb[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delKb(i);}}];},row:function(i){openKb(i);},add:function(){openKb(-1);}});
wireTable("skills_list",{menu:function(i){var s=_skView[i];return [{label:t("act.edit"),run:function(){openSk(s.Name);}},{label:t("act.view"),run:function(){viewSk(s.Name);}},{label:s.Enabled?t("act.disable"):t("act.enable"),run:function(){toggleSk(s.Name);}},{label:t("act.setcategory"),run:function(){catSk(s.Name);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delSk(s.Name);}}];},row:function(i){var s=_skView[i];if(s)openSk(s.Name);},add:function(){openSk(null);}});
wireTable("sessions_list",{menu:function(i){var id=_se[i].Id;return [{label:"View Markdown",run:function(){viewSe(id,"md");}},{label:"View HTML",run:function(){viewSe(id,"html");}},{sep:true},{label:t("sess.editLabels"),run:function(){editSeLabels(id);}},{label:t("sess.editTags"),run:function(){editSeTags(id);}},{sep:true},{label:"Download Markdown",run:function(){exportSe(id,"md");}},{label:"Download HTML",run:function(){exportSe(id,"html");}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delSe(id);}}];},row:function(i){viewSe(_se[i].Id,"md");}});
wireTable("usage_history_list",{menu:function(i){return [{label:t("act.view"),run:function(){viewUsageRow(i);}},{label:t("act.viewjson"),run:function(){viewJson("Usage event",_uhist[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delUsageRow(i);}}];},row:function(i){viewUsageRow(i);}});
wireTable("pricing_list",{menu:function(i){return [{label:t("act.edit"),run:function(){openPrice(i);}},{label:t("act.duplicate"),run:function(){openPrice(-1,{Model:"",Input:_pr2[i].Input,Cached:_pr2[i].Cached,Output:_pr2[i].Output});}},{label:t("act.viewjson"),run:function(){viewJson("Pricing · "+_pr2[i].Model,_pr2[i]);}},{sep:true},{label:t("act.delete"),danger:true,run:function(){delPrice(i);}}];},row:function(i){openPrice(i);},add:function(){openPrice(-1);}});
wireStatTooltips();
var comp=el("composer");
var chatCompletion=MuxSlashCompletion.attach(comp, el("slash-completions"), function(){return CHAT_COMMAND_ACTIONS.concat(Object.keys(CHAT_COMMAND_VIEWS));}, function(text,caret){
  var select=el("endpointSelect");
  return MuxSlashCompletion.matchArgument(text,caret,"endpoint",Array.from(select.options).map(function(option){return option.value;}));
});
comp.addEventListener("keydown",function(e){if(e.key==="Enter"&&!e.shiftKey&&!e.isComposing){e.preventDefault();sendChat();}});
comp.addEventListener("input",function(){comp.style.height="44px";comp.style.height=Math.min(comp.scrollHeight,180)+"px";});

/* Home view delegation: KPI tiles, quick actions, recent-session preview, retry */
el("view-home").addEventListener("click",function(e){
  var g=e.target.closest?e.target.closest("[data-goto]"):null;if(g){switchView(g.getAttribute("data-goto"));return;}
  var a=e.target.closest?e.target.closest("[data-action]"):null;if(a){if(a.getAttribute("data-action")==="addendpoint"){switchView("endpoints");openEp(-1);}return;}
  var v=e.target.closest?e.target.closest("[data-viewses]"):null;if(v){viewSe(v.getAttribute("data-viewses"),"md");return;}
  var r=e.target.closest?e.target.closest("[data-retryhome]"):null;if(r){loadHome();return;}
  var c=e.target.closest?e.target.closest("[data-copytext]"):null;if(c){copyText(c.getAttribute("data-copytext"),c);return;}
});
(function(){var cached=null;try{cached=JSON.parse(localStorage.getItem("mux.palette")||"null");}catch(e){}
  if(cached&&cached.Colors)applyPalette(cached);else{var legacy=null;try{legacy=localStorage.getItem("mux.theme");}catch(e){}applyTheme(legacy||"light");}
  loadPalettes().catch(function(){});
  try{window.matchMedia("(prefers-color-scheme: dark)").addEventListener("change",function(){if(activePaletteId()==="system")applyPalette(resolvePalette("system"));});}catch(e){}})();
el("serverUrl").textContent=location.host+BASE;
/* i18n: apply saved locale to the static chrome, wire the language picker */
el("langSel").value=LOCALE;
el("langSel").addEventListener("change",function(){setLocale(el("langSel").value);});
applyI18n();
iconizeRefreshButtons();
document.title="mux · "+viewTitle("home");
loadStatus();setInterval(loadStatus,15000);
loadEndpoints();startSessionsWatch();
loadHome();
maybeStartWizard();
// A link such as /dashboard?session=<id> or /dashboard#session=<id> (Mux Cloud opens a conversation this way)
// opens that conversation in Chat. An unknown or unreadable id leaves the normal view untouched.
function sessionFromLocation(search,hash){var m=/(?:^|[?&#])session=([^&#]+)/.exec((search||"")+"&"+(hash||""));if(!m)return null;try{return decodeURIComponent(m[1])||null;}catch(e){return null;}}
function openSessionFromLocation(search,hash){
  var id=sessionFromLocation(search,hash);if(!id)return Promise.resolve(false);
  return api("/v3.0/api/sessions/detail?id="+encodeURIComponent(id)).then(function(d){
    if(!d||!d.Id)return false;switchView("chat");openConvo(d.Id);return true;
  }).catch(function(){return false;});
}
openSessionFromLocation(location.search,location.hash);
// A link such as /dashboard#settings (the tray agent's "Connect to Mux Cloud") opens that view.
(function(){var h=(location.hash||"").replace("#","");if(h&&h.indexOf("=")<0&&document.querySelector('.nav-item[data-view="'+h.replace(/[^a-z-]/g,"")+'"]'))switchView(h.replace(/[^a-z-]/g,""));})();
</script>
</body>
</html>
""";
    }
}
