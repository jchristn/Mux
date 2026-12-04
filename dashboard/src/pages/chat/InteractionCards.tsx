import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../../components/Icon';
import { Markdown } from '../../components/Markdown';
import { confirmAnswer, confirmLabelKey } from './askModel';
import type { ChatItem } from './chatModel';

type QuestionItem = Extract<ChatItem, { kind: 'question' }>;
type PlanItem = Extract<ChatItem, { kind: 'plan' }>;
type TasksItem = Extract<ChatItem, { kind: 'tasks' }>;

/** The answer to an `ask_user` question. */
export interface Answer {
  answers: string[];
  other: string;
  skip: boolean;
}

/**
 * An `ask_user` question: choices (one, or several with multiSelect), free text under "Other", or a dismissal. A
 * `confirm` question shows Yes and No buttons in the page's language and answers with the wire labels `Yes` or `No`.
 */
export function AskUserCard({ item, onAnswer }: { item: QuestionItem; onAnswer: (answer: Answer) => void }) {
  const { t } = useTranslation();
  const [selected, setSelected] = useState<string[]>([]);
  const [other, setOther] = useState('');
  const [busy, setBusy] = useState(false);
  const pending = item.status === 'pending';
  const toggle = (label: string) => {
    if (item.multiSelect) setSelected((s) => (s.includes(label) ? s.filter((x) => x !== label) : [...s, label]));
    else setSelected([label]);
  };
  const submit = (answer: Answer) => {
    setBusy(true);
    onAnswer(answer);
  };
  const shown = item.answer ?? '';
  const shownKey = confirmLabelKey(shown);
  const confirm = item.questionKind === 'confirm';
  const outcome =
    item.status === 'answered'
      ? t('chat.answered', { answer: shownKey ? t(shownKey) : shown })
      : item.status === 'skipped'
        ? t('chat.questionSkipped')
        : item.status === 'closed'
          ? t('chat.questionClosed')
          : '';
  return (
    <div className={'chat-card chat-question' + (pending ? ' pending' : '')} data-testid="chat-question">
      <div className="chat-card-head">
        <Icon name="messages" size={16} />
        <span className="cell-title">{t('chat.questionTitle')}</span>
      </div>
      <Markdown source={item.question} />
      {pending ? (
        <form
          className="form-stack"
          onSubmit={(e) => {
            e.preventDefault();
            if (selected.length || other.trim()) submit({ answers: selected, other: other.trim(), skip: false });
          }}
        >
          {confirm ? (
            <div className="chat-card-actions chat-confirm" role="group" aria-label={t('chat.questionChoices')}>
              <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={() => submit(confirmAnswer(true))}>
                {t('chat.confirmYes')}
              </button>
              <button type="button" className="btn btn-sm" disabled={busy} onClick={() => submit(confirmAnswer(false))}>
                {t('chat.confirmNo')}
              </button>
            </div>
          ) : item.options.length ? (
            <fieldset className="plain-fieldset chat-options">
              <legend className="sr-only">{t('chat.questionChoices')}</legend>
              {item.options.map((option) => (
                <label key={option.label} className="checkbox">
                  <input
                    type={item.multiSelect ? 'checkbox' : 'radio'}
                    name={item.id}
                    checked={selected.includes(option.label)}
                    onChange={() => toggle(option.label)}
                  />
                  <span>
                    <span className="cell-title">{option.label}</span>
                    {option.description ? <span className="muted small chat-option-desc">{option.description}</span> : null}
                  </span>
                </label>
              ))}
            </fieldset>
          ) : null}
          {item.allowOther ? (
            <div className="field">
              <label htmlFor={item.id + '-other'}>{t('chat.questionOther')}</label>
              <input id={item.id + '-other'} className="input" value={other} onChange={(e) => setOther(e.target.value)} />
            </div>
          ) : null}
          <div className="chat-card-actions">
            {!confirm || item.allowOther ? (
              <button
                type="submit"
                className={'btn btn-sm' + (confirm ? '' : ' btn-primary')}
                disabled={busy || (!selected.length && !other.trim())}
              >
                {t('chat.questionSend')}
              </button>
            ) : null}
            {item.allowSkip ? (
              <button type="button" className="btn btn-sm" disabled={busy} onClick={() => submit({ answers: [], other: '', skip: true })}>
                {t('chat.questionDismiss')}
              </button>
            ) : null}
          </div>
        </form>
      ) : null}
      {outcome ? <p className="muted small">{outcome}</p> : null}
    </div>
  );
}

/** A plan the model proposed in plan mode: accept runs it (a follow-up turn without plan mode), revise keeps planning. */
export function PlanCard({
  item,
  disabled,
  onAccept,
  onRevise,
}: {
  item: PlanItem;
  disabled: boolean;
  onAccept: () => void;
  onRevise: () => void;
}) {
  const { t } = useTranslation();
  return (
    <div className={'chat-card chat-plan' + (item.status === 'pending' ? ' pending' : '')} data-testid="chat-plan">
      <div className="chat-card-head">
        <Icon name="list" size={16} />
        <span className="cell-title">{t('chat.planTitle')}</span>
      </div>
      <Markdown source={item.plan} />
      {item.steps.length ? (
        <ol className="steps">
          {item.steps.map((step, i) => (
            <li key={i}>{step}</li>
          ))}
        </ol>
      ) : null}
      {item.status === 'pending' ? (
        <div className="chat-card-actions">
          <button type="button" className="btn btn-primary btn-sm" disabled={disabled} onClick={onAccept} data-testid="chat-plan-accept">
            {t('chat.planAccept')}
          </button>
          <button type="button" className="btn btn-sm" disabled={disabled} onClick={onRevise}>
            {t('chat.planRevise')}
          </button>
        </div>
      ) : (
        <p className="muted small">{item.status === 'accepted' ? t('chat.planAccepted') : t('chat.planRevising')}</p>
      )}
    </div>
  );
}

const TASK_ICONS: Record<string, string> = {
  completed: 'check',
  in_progress: 'play',
  failed: 'x',
  skipped: 'chevronRight',
  blocked: 'lock',
};

/** The run's task plan (`task_plan_updated`), updated in place. */
export function TaskPlanCard({ item }: { item: TasksItem }) {
  const { t } = useTranslation();
  const statusLabel = (status: string) => {
    switch (status) {
      case 'completed':
        return t('chat.taskCompleted');
      case 'in_progress':
        return t('chat.taskInProgress');
      case 'failed':
        return t('chat.taskFailed');
      case 'skipped':
        return t('chat.taskSkipped');
      case 'blocked':
        return t('chat.taskBlocked');
      default:
        return t('chat.taskPending');
    }
  };
  return (
    <div className="chat-card chat-tasks" data-testid="chat-tasks">
      <div className="chat-card-head">
        <Icon name="check" size={16} />
        <span className="cell-title">{t('chat.tasksTitle')}</span>
        <span className="muted small">{t('chat.tasksProgress', { completed: item.completed, total: item.total })}</span>
      </div>
      <progress className="chat-progress" max={Math.max(1, item.total)} value={item.completed} />
      <ul className="chat-task-list">
        {item.tasks.map((task) => (
          <li key={task.id} className={'chat-task chat-task-' + task.status}>
            <span title={statusLabel(task.status)}>
              <Icon name={TASK_ICONS[task.status] ?? 'chevronRight'} size={14} label={statusLabel(task.status)} />
            </span>
            <span>{task.title}</span>
            {task.failureMessage ? <span className="muted small">{task.failureMessage}</span> : task.note ? <span className="muted small">{task.note}</span> : null}
          </li>
        ))}
      </ul>
    </div>
  );
}
