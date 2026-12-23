import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { mux } from '../../api';
import { Icon } from '../../components/Icon';
import { insertMention, matchArgument, matchCommands, mentionAt, type SlashEntry } from './slash';

/** A file attached from this computer: its name and the context block the server built from it. */
export interface AttachedFile {
  name: string;
  block: string;
}

interface Suggestion {
  /** The text shown. */
  label: string;
  /** What the entry is (built-in, skill, command, endpoint, file), shown muted. */
  hint: string;
  apply: () => void;
}

const MAX_FILE_BYTES = 2 * 1024 * 1024;

/**
 * The message box. Enter sends, Shift+Enter adds a line, Escape stops a running turn (or closes the suggestion list).
 * While a turn runs, "Send now" (or Ctrl+Enter) sends the text into it; the model sees it before its next step.
 * Typing `/` offers commands and skills, `/endpoint ` offers endpoint names, and `@` offers files from the
 * conversation's folder on this machine. Files from this computer attach through `POST /context/file`.
 */
export function Composer({
  busy,
  disabled,
  entries,
  endpoints,
  workingDirectory,
  endpoint,
  onSend,
  onStop,
  onSendNow,
  focusKey,
}: {
  busy: boolean;
  disabled: boolean;
  entries: SlashEntry[];
  endpoints: string[];
  workingDirectory: string;
  endpoint: string;
  onSend: (text: string, files: AttachedFile[]) => boolean | void;
  onStop: () => void;
  /** Sends text into the running turn (steering). Omitted when the turn cannot be steered (a mirrored run). */
  onSendNow?: (text: string) => void;
  /** Changing this value focuses the box (new chat, plan revise). */
  focusKey: number;
}) {
  const { t } = useTranslation();
  const listId = useId();
  const box = useRef<HTMLTextAreaElement>(null);
  const picker = useRef<HTMLInputElement>(null);
  const [text, setText] = useState('');
  const [caret, setCaret] = useState(0);
  const [index, setIndex] = useState(0);
  const [dismissed, setDismissed] = useState<string | null>(null);
  const [files, setFiles] = useState<AttachedFile[]>([]);
  const [attaching, setAttaching] = useState(false);
  const [attachError, setAttachError] = useState('');
  const [mentionPaths, setMentionPaths] = useState<string[]>([]);
  const mention = mentionAt(text, caret);

  useEffect(() => box.current?.focus(), [focusKey]);

  useLayoutEffect(() => {
    const el = box.current;
    if (!el) return;
    el.style.height = 'auto';
    el.style.height = Math.min(el.scrollHeight, 240) + 'px';
  }, [text]);

  // @ mentions: ask the server for matching paths under the conversation's folder.
  const mentionPrefix = mention?.prefix ?? null;
  useEffect(() => {
    if (mentionPrefix === null) {
      setMentionPaths([]);
      return;
    }
    const controller = new AbortController();
    const timer = setTimeout(() => {
      mux.context
        .completeFileMentions(
          { prefix: mentionPrefix, workingDirectory: workingDirectory || undefined, max: 12 },
          { signal: controller.signal },
        )
        .then((reply) => setMentionPaths(reply.paths ?? []))
        .catch(() => setMentionPaths([]));
    }, 150);
    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [mentionPrefix, workingDirectory]);

  const setValue = (value: string, at: number) => {
    setText(value);
    setCaret(at);
    setIndex(0);
    requestAnimationFrame(() => {
      const el = box.current;
      if (el) {
        el.focus();
        el.setSelectionRange(at, at);
      }
    });
  };

  let suggestions: Suggestion[] = [];
  if (dismissed !== text) {
    const args = matchArgument(text, caret, 'endpoint', endpoints);
    if (args.length) {
      suggestions = args.map((value) => ({ label: value, hint: t('chat.hintEndpoint'), apply: () => setValue(value, value.length) }));
    } else if (mention && mentionPaths.length) {
      suggestions = mentionPaths.map((path) => ({
        label: '@' + path,
        hint: path.endsWith('/') ? t('chat.hintFolder') : t('chat.hintFile'),
        apply: () => {
          const next = insertMention(text, mention.start, caret, path);
          setValue(next.text, next.caret);
        },
      }));
    } else {
      suggestions = matchCommands(text, caret, entries).map((entry) => ({
        label: '/' + entry.name,
        hint:
          entry.description ||
          (entry.source === 'skill' ? t('chat.hintSkill') : entry.source === 'command' ? t('chat.hintCommand') : t('chat.hintBuiltin')),
        apply: () => setValue('/' + entry.name + ' ', entry.name.length + 2),
      }));
    }
  }
  const active = suggestions.length ? Math.min(index, suggestions.length - 1) : -1;

  const send = () => {
    if (busy || disabled) return;
    if (!text.trim() && !files.length) return;
    if (onSend(text, files) === false) return;
    setText('');
    setCaret(0);
    setFiles([]);
    setAttachError('');
  };

  const sendNow = () => {
    if (!busy || disabled || !onSendNow || !text.trim()) return;
    onSendNow(text);
    setText('');
    setCaret(0);
  };

  const onKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.nativeEvent.isComposing) return;
    if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && busy && onSendNow) {
      e.preventDefault();
      sendNow();
      return;
    }
    if (suggestions.length && !e.ctrlKey && !e.metaKey && !e.altKey) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        e.preventDefault();
        setIndex((active + (e.key === 'ArrowDown' ? 1 : suggestions.length - 1)) % suggestions.length);
        return;
      }
      if (e.key === 'Escape') {
        e.preventDefault();
        setDismissed(text);
        return;
      }
      if (e.key === 'Tab' || (e.key === 'Enter' && !e.shiftKey && suggestions[active].label.trim() !== text.trim())) {
        e.preventDefault();
        suggestions[active].apply();
        return;
      }
    }
    if (e.key === 'Escape' && busy) {
      e.preventDefault();
      onStop();
      return;
    }
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      send();
    }
  };

  const attach = async (list: FileList | null) => {
    if (!list?.length) return;
    setAttaching(true);
    setAttachError('');
    const added: AttachedFile[] = [];
    for (const file of Array.from(list)) {
      if (file.size > MAX_FILE_BYTES) {
        setAttachError(t('chat.attachTooLarge', { name: file.name }));
        continue;
      }
      try {
        const content = await file.text();
        if (content.includes('\u0000')) {
          setAttachError(t('chat.attachBinary', { name: file.name }));
          continue;
        }
        const reply = await mux.context.buildFileContext({ path: file.name, content, endpointName: endpoint || undefined });
        added.push({ name: file.name, block: reply.text });
      } catch {
        setAttachError(t('chat.attachFailed', { name: file.name }));
      }
    }
    setFiles((current) => [...current, ...added]);
    setAttaching(false);
    if (picker.current) picker.current.value = '';
  };

  return (
    <div className="chat-composer">
      {files.length || attachError ? (
        <div className="chat-files">
          {files.map((f) => (
            <span key={f.name} className="chip chat-file-chip">
              <Icon name="file" size={12} />
              {f.name}
              <button
                type="button"
                className="btn btn-ghost btn-sm"
                aria-label={t('chat.removeFile', { name: f.name })}
                onClick={() => setFiles((current) => current.filter((x) => x !== f))}
              >
                <Icon name="x" size={12} />
              </button>
            </span>
          ))}
          {attachError ? <span className="field-error">{attachError}</span> : null}
        </div>
      ) : null}
      <div className="chat-input-row">
        {suggestions.length ? (
          <ul className="chat-suggestions" id={listId} role="listbox" aria-label={t('chat.suggestions')}>
            {suggestions.map((s, i) => (
              <li key={s.label} id={listId + '-' + i} role="option" aria-selected={i === active}>
                <button
                  type="button"
                  tabIndex={-1}
                  className={'chat-suggestion' + (i === active ? ' selected' : '')}
                  onMouseDown={(e) => e.preventDefault()}
                  onClick={s.apply}
                >
                  <span className="mono">{s.label}</span>
                  <span className="muted small truncate">{s.hint}</span>
                </button>
              </li>
            ))}
          </ul>
        ) : null}
        <input
          ref={picker}
          type="file"
          multiple
          hidden
          onChange={(e) => void attach(e.target.files)}
          data-testid="chat-file-input"
        />
        <button
          type="button"
          className="btn btn-ghost chat-attach"
          onClick={() => picker.current?.click()}
          disabled={attaching || disabled}
          title={t('chat.attachHint')}
          aria-label={t('chat.attach')}
        >
          <Icon name="upload" size={18} />
        </button>
        <textarea
          ref={box}
          className="textarea chat-textarea"
          rows={1}
          value={text}
          placeholder={t('chat.placeholder')}
          aria-label={t('chat.message')}
          aria-autocomplete="list"
          aria-controls={suggestions.length ? listId : undefined}
          aria-expanded={suggestions.length > 0}
          aria-activedescendant={active >= 0 ? listId + '-' + active : undefined}
          onChange={(e) => {
            setText(e.target.value);
            setCaret(e.target.selectionStart ?? e.target.value.length);
          }}
          onSelect={(e) => setCaret(e.currentTarget.selectionStart ?? 0)}
          onKeyDown={onKeyDown}
          onBlur={() => setDismissed(text)}
          onFocus={() => setDismissed(null)}
          disabled={disabled}
          data-testid="chat-input"
        />
        {busy && onSendNow ? (
          <button
            type="button"
            className="btn btn-primary chat-send"
            onClick={sendNow}
            disabled={disabled || !text.trim()}
            title={t('chat.sendNowHint')}
            data-testid="chat-send-now"
          >
            <Icon name="send" size={18} />
            <span className="chat-send-label">{t('chat.sendNow')}</span>
          </button>
        ) : null}
        {busy ? (
          <button type="button" className="btn btn-danger chat-send" onClick={onStop} title={t('chat.stopHint')} data-testid="chat-stop">
            <Icon name="stop" size={18} />
            <span className="chat-send-label">{t('chat.stop')}</span>
          </button>
        ) : (
          <button
            type="button"
            className="btn btn-primary chat-send"
            onClick={send}
            disabled={disabled || attaching || (!text.trim() && !files.length)}
            data-testid="chat-send"
          >
            <Icon name="send" size={18} />
            <span className="chat-send-label">{t('chat.send')}</span>
          </button>
        )}
      </div>
      <p className="muted small chat-hint">{t('chat.keyboardHint')}</p>
    </div>
  );
}
