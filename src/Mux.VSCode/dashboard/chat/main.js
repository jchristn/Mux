// The chat panel's webview script. It renders the transcript the extension host streams to it and sends the
// user's messages and approval decisions back. It is dependency-free; the only HTML it injects is the output
// of the Markdown renderer (which escapes untrusted model text first) — all other text goes through
// textContent, so a reply can never inject markup.

(function () {
    const vscode = acquireVsCodeApi();
    const strings = window.MUX_STRINGS || {};
    const transcript = document.getElementById('transcript');
    const notice = document.getElementById('notice');
    const form = document.getElementById('composer');
    const input = document.getElementById('input');
    const sendButton = document.getElementById('send');
    const sendNowButton = document.getElementById('send-now');
    MuxSlashCompletion.attach(input, document.getElementById('slash-completions'), window.MUX_SLASH_COMMANDS || []);

    let assistant = null; // { wrapper, body } while a reply is streaming
    let assistantRaw = '';
    let busy = false;

    function t(key) {
        return strings[key] || key;
    }

    function renderMd(text) {
        try {
            return typeof renderMarkdown === 'function' ? renderMarkdown(text) : null;
        } catch (e) {
            return null;
        }
    }

    function clearTranscript() {
        transcript.textContent = '';
        assistant = null;
        renderEmpty();
    }

    function renderEmpty() {
        if (transcript.childElementCount > 0) {
            return;
        }
        const empty = el('div', 'empty');
        const mark = el('div', 'empty-mark');
        mark.appendChild(muxLogo());
        empty.appendChild(mark);
        empty.appendChild(withText(el('div', 'empty-title'), t('empty.title')));
        empty.appendChild(withText(el('div', 'empty-hint'), t('empty.hint')));
        transcript.appendChild(empty);
    }

    function removeEmpty() {
        const e = transcript.querySelector('.empty');
        if (e) {
            e.remove();
        }
    }

    // Builds a message row: a role label plus a body. Returns the body so callers can fill it.
    function createMessage(role) {
        removeEmpty();
        const wrapper = el('div', 'msg role-' + role);
        const roleLabel = role === 'user' ? t('role.you') : role === 'assistant' ? t('role.mux') : role === 'notice' ? 'mux' : t('role.error');
        wrapper.appendChild(withText(el('div', 'msg-role'), roleLabel));
        const body = el('div', 'msg-body');
        wrapper.appendChild(body);
        transcript.appendChild(wrapper);
        scrollToEnd();
        return { wrapper: wrapper, body: body };
    }

    function fillBody(body, role, text) {
        const rendered = role === 'assistant' ? renderMd(text) : null;
        if (rendered !== null) {
            body.classList.add('markdown');
            body.innerHTML = rendered;
        } else {
            body.textContent = text;
        }
    }

    function addMessage(role, text) {
        const m = createMessage(role);
        fillBody(m.body, role, text);
        return m;
    }

    // Renders a persisted message, including a collapsed "💭 Thinking" disclosure when the assistant message
    // carries reasoning — so thinking survives a reload and appears the same as it did while streaming.
    function addHistoryMessage(item) {
        if (item.displayOnly) return addMessage('notice', item.content);
        const m = createMessage(item.role);
        if (item.role === 'assistant' && item.reasoning) {
            const details = document.createElement('details');
            details.className = 'thinking';
            const summary = document.createElement('summary');
            summary.textContent = '💭 ' + t('thinking.label');
            const tbody = el('div', 'thinking-body');
            tbody.textContent = item.reasoning;
            details.appendChild(summary);
            details.appendChild(tbody);
            m.wrapper.insertBefore(details, m.body);
        }
        fillBody(m.body, item.role, item.content);
        if (item.steering) markSteering(m);
        return m;
    }

    // Marks a user bubble as sent during a running turn (steering).
    function markSteering(m) {
        m.wrapper.classList.add('steering');
        m.wrapper.setAttribute('title', t('steering.label'));
    }

    function ensureAssistant() {
        if (!assistant) {
            assistant = createMessage('assistant');
            assistant.wrapper.classList.add('streaming');
            assistantRaw = '';
        }
        return assistant;
    }

    // Accumulates the model's thinking into a collapsible section above the answer, matching the web
    // dashboard's "💭 Thinking" disclosure. Created on the first thinking token of a turn.
    function addThinking(text) {
        const a = ensureAssistant();
        if (!a.thinking) {
            const details = document.createElement('details');
            details.className = 'thinking';
            const summary = document.createElement('summary');
            summary.textContent = '💭 ' + t('thinking.label');
            const tbody = el('div', 'thinking-body');
            details.appendChild(summary);
            details.appendChild(tbody);
            a.wrapper.insertBefore(details, a.body);
            a.thinking = tbody;
            a.thinkingRaw = '';
        }
        a.thinkingRaw += text;
        a.thinking.textContent = a.thinkingRaw;
        scrollToEnd();
    }

    // Replaces the streaming plain-text body with rendered Markdown once the turn completes, and appends the
    // per-turn stats footer (time and tokens), revealed in full on hover — matching the web and desktop apps.
    // Prefers the server's authoritative final content when provided, so a dropped stream token can't leave
    // the rendered answer incomplete.
    function finalizeAssistant(stats, content) {
        if (!assistant) {
            return;
        }
        assistant.wrapper.classList.remove('streaming');
        fillBody(assistant.body, 'assistant', content && content.length ? content : assistantRaw);
        if (stats) {
            assistant.wrapper.appendChild(buildStats(stats));
        }
        assistant = null;
        assistantRaw = '';
    }

    function buildStats(stats) {
        const wrap = el('div', 'msg-stats');
        const totalTokens = stats.totalTokens || (stats.inputTokens || 0) + (stats.outputTokens || 0);
        const summary = el('div', 'stats-summary');
        summary.textContent = '⚡ ' + fmtMs(stats.totalMs) + ' · ' + fmtNum(totalTokens) + ' ' + t('stats.tokens');

        const detail = el('div', 'stats-detail');
        detail.appendChild(statRow(t('stats.ttft'), fmtMs(stats.ttftMs)));
        detail.appendChild(statRow(t('stats.streaming'), fmtMs(stats.streamingMs)));
        detail.appendChild(statRow(t('stats.total'), fmtMs(stats.totalMs)));
        detail.appendChild(statDivider());
        detail.appendChild(statRow(t('stats.input'), fmtNum(stats.inputTokens || 0)));
        detail.appendChild(statRow(t('stats.output'), fmtNum(stats.outputTokens || 0)));
        detail.appendChild(statRow(t('stats.totalTokens'), fmtNum(totalTokens)));

        wrap.appendChild(summary);
        wrap.appendChild(detail);
        return wrap;
    }

    function statRow(label, value) {
        const row = el('div', 'stat-row');
        row.appendChild(withText(el('span', 'stat-label'), label));
        row.appendChild(withText(el('span', 'stat-value'), value));
        return row;
    }

    function statDivider() {
        return el('div', 'stat-divider');
    }

    function addHelp(help) {
        removeEmpty();
        const card = el('div', 'help-card');
        card.appendChild(withText(el('div', 'help-title'), help.title));
        (help.items || []).forEach(function (it) {
            const row = el('div', 'help-row');
            row.appendChild(withText(el('span', 'help-cmd'), it.cmd));
            row.appendChild(withText(el('span', 'help-desc'), it.desc));
            card.appendChild(row);
        });
        transcript.appendChild(card);
        scrollToEnd();
    }

    function addTool(tool) {
        removeEmpty();
        let e = transcript.querySelector('[data-tool="' + tool.id + '"]');
        if (!e) {
            e = el('div', 'tool');
            e.setAttribute('data-tool', tool.id);
            const glyph = el('span', 'tool-glyph');
            const name = el('span', 'tool-name');
            const time = el('span', 'tool-time');
            e.appendChild(glyph);
            e.appendChild(name);
            e.appendChild(time);
            transcript.appendChild(e);
        }
        const state = tool.status === 'ok' ? 'ok' : tool.status === 'fail' ? 'fail' : 'running';
        e.className = 'tool ' + state;
        e.querySelector('.tool-glyph').textContent = state === 'ok' ? '✓' : state === 'fail' ? '✗' : '⟳';
        e.querySelector('.tool-name').textContent = tool.name;
        e.querySelector('.tool-time').textContent = tool.elapsedMs ? fmtMs(tool.elapsedMs) : '';
        scrollToEnd();
    }

    function addApproval(req) {
        removeEmpty();
        const e = el('div', 'approval');
        e.appendChild(withText(el('div', 'approval-title'), t('approval.title').replace('{0}', req.name)));
        if (req.arguments) {
            const args = el('pre', 'approval-args');
            args.textContent = req.arguments;
            e.appendChild(args);
        }
        if (req.matchedRule) {
            e.appendChild(withText(el('div', 'approval-rule'), t('approval.askedBy').replace('{0}', req.matchedRule)));
        }
        const row = el('div', 'approval-actions');
        row.appendChild(button(t('approval.approve'), 'primary', () => decide(req, 'y', e)));
        row.appendChild(button(t('approval.always'), 'secondary', () => decide(req, 'always', e)));
        row.appendChild(button(t('approval.alwaysAllow').replace('{0}', req.name), 'secondary', () => decide(req, 'always-tool', e)));
        if (req.suggestedPattern) {
            const shown = req.suggestedPattern.length > 40 ? req.suggestedPattern.slice(0, 39) + '...' : req.suggestedPattern;
            row.appendChild(button(t('approval.alwaysAllow').replace('{0}', shown), 'secondary', () => decide(req, 'always-pattern:' + req.suggestedPattern, e)));
        }
        row.appendChild(button(t('approval.deny'), 'secondary', () => decide(req, 'n', e)));
        e.appendChild(row);
        transcript.appendChild(e);
        scrollToEnd();
        const label = el('div', 'approval-countdown');
        e.appendChild(label);
        let remaining = Math.max(0, req.toolAutoApproveSeconds || 0) * 1000;
        let last = performance.now();
        const tick = () => {
            const now = performance.now(), elapsed = now - last;
            last = now;
            if (!e.isConnected || e.classList.contains('resolved')) { clearInterval(e.approvalTimer); return; }
            if (!busy) { decide(req, 'n', e); return; }
            if (req.toolAutoApproveSeconds > 0) {
                if (!document.hidden) remaining -= elapsed;
                label.textContent = 'Auto-approve in ' + Math.ceil(Math.max(0, remaining) / 1000) + 's';
                if (remaining <= 0) decide(req, 'y', e);
            } else { label.textContent = 'Automatic approval disabled'; }
        };
        tick();
        e.approvalTimer = setInterval(tick, 100);
    }

    function decide(req, decision, e) {
        if (e.classList.contains('resolved')) return;
        clearInterval(e.approvalTimer);
        vscode.postMessage({ type: 'approve', runId: req.runId, toolCallId: req.toolCallId, decision: decision });
        e.classList.add('resolved');
        Array.prototype.forEach.call(e.querySelectorAll('button'), function (b) {
            b.disabled = true;
        });
    }

    // Puts the one Retry button on the last user message while idle (retry rewinds that turn and runs it again).
    function refreshRetry() {
        transcript.querySelectorAll('.retry-turn').forEach(function (b) { b.remove(); });
        const users = transcript.querySelectorAll('.msg.role-user');
        if (busy || users.length === 0) return;
        const b = button(t('retry.label'), 'retry-turn', function () {
            if (!busy) vscode.postMessage({ type: 'retry' });
        });
        b.title = t('retry.title');
        users[users.length - 1].appendChild(b);
    }

    function setBusy(value) {
        busy = value;
        if (!value) transcript.querySelectorAll('.approval:not(.resolved)').forEach(e => {
            clearInterval(e.approvalTimer);
            e.classList.add('resolved');
            e.querySelectorAll('button').forEach(b => { b.disabled = true; });
        });
        sendButton.textContent = value ? t('composer.stop') : t('composer.send');
        sendButton.classList.toggle('stop', value);
        if (sendNowButton) sendNowButton.hidden = !value;
        if (!value) {
            assistant = null;
        }
        refreshRetry();
    }

    // ---- helpers ----
    function el(tag, cls) {
        const node = document.createElement(tag);
        if (cls) {
            node.className = cls;
        }
        return node;
    }

    // The mux "M" mark, the same 7x5 pixel glyph as dashboard/media/mux.svg and the dashboard / desktop logo,
    // drawn in currentColor so it follows the accent color set on its container.
    function muxLogo() {
        const ns = 'http://www.w3.org/2000/svg';
        const svg = document.createElementNS(ns, 'svg');
        svg.setAttribute('viewBox', '1 5 21 15');
        svg.setAttribute('fill', 'currentColor');
        svg.setAttribute('aria-hidden', 'true');
        const path = document.createElementNS(ns, 'path');
        path.setAttribute('d', 'M1 5h6v15H1zM16 5h6v15h-6zM7 8h3v3H7zM13 8h3v3h-3zM10 11h3v3h-3z');
        svg.appendChild(path);
        return svg;
    }

    function withText(node, text) {
        node.textContent = text;
        return node;
    }

    function button(text, kind, onClick) {
        const b = el('button', kind);
        b.type = 'button';
        b.textContent = text;
        b.addEventListener('click', onClick);
        return b;
    }

    function scrollToEnd() {
        transcript.scrollTop = transcript.scrollHeight;
    }

    function fmtMs(ms) {
        if (ms === undefined || ms === null || ms < 0) {
            return '—';
        }
        return ms < 1000 ? Math.round(ms) + ' ms' : (ms / 1000).toFixed(1) + ' s';
    }

    function fmtNum(n) {
        return String(n).replace(/\B(?=(\d{3})+(?!\d))/g, ',');
    }

    form.addEventListener('submit', function (e) {
        e.preventDefault();
        if (busy) {
            vscode.postMessage({ type: 'stop' });
            return;
        }
        const text = input.value.trim();
        if (!text) {
            return;
        }
        addMessage('user', text);
        input.value = '';
        autosize();
        vscode.postMessage({ type: 'send', text: text });
    });

    // "Send now": while a turn runs, send the text into it; the model sees it before its next step.
    function sendNow() {
        const text = input.value.trim();
        if (!busy || !text) {
            return;
        }
        input.value = '';
        autosize();
        vscode.postMessage({ type: 'sendNow', text: text });
    }
    if (sendNowButton) sendNowButton.addEventListener('click', sendNow);

    function autosize() {
        input.style.height = 'auto';
        input.style.height = Math.min(input.scrollHeight, 200) + 'px';
    }
    input.addEventListener('input', autosize);
    input.addEventListener('keydown', function (e) {
        if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && busy && !e.isComposing) {
            e.preventDefault();
            sendNow();
        } else if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
            e.preventDefault();
            form.requestSubmit();
        }
    });

    window.addEventListener('message', function (event) {
        const message = event.data;
        switch (message.type) {
            case 'reset':
                clearTranscript();
                break;
            case 'modelSwitch':
                addMessage('notice', message.message);
                break;
            case 'load':
                transcript.textContent = '';
                assistant = null;
                (message.messages || []).forEach(function (m) {
                    addHistoryMessage(m);
                });
                renderEmpty();
                refreshRetry();
                break;
            case 'echo':
                addMessage('user', message.text);
                break;
            case 'steered': {
                markSteering(addMessage('user', message.text));
                // The reply after a steering message starts a new bubble, below it.
                assistant = null;
                break;
            }
            case 'token': {
                // ensureAssistant() creates the bubble (and resets assistantRaw) on the first token; append
                // AFTER it so the first token is never wiped by that reset.
                const a = ensureAssistant();
                assistantRaw += message.text;
                a.body.textContent = assistantRaw;
                scrollToEnd();
                break;
            }
            case 'thinking':
                addThinking(message.text);
                break;
            case 'tool':
                addTool(message.tool);
                break;
            case 'approval':
                addApproval(message.request);
                break;
            case 'notice':
                notice.textContent = message.message;
                break;
            case 'help':
                addHelp(message);
                break;
            case 'done':
                finalizeAssistant(message.stats, message.content);
                notice.textContent = '';
                break;
            case 'stopped':
                finalizeAssistant(null);
                notice.textContent = t('stopped');
                break;
            case 'error':
                addMessage('error', message.message);
                break;
            case 'busy':
                setBusy(message.busy);
                break;
            default:
                break;
        }
    });

    renderEmpty();
    vscode.postMessage({ type: 'ready' });
})();
