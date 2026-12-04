import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n/runtime';
import { parseQuestion } from './askModel';
import type { ChatItem } from './chatModel';
import { AskUserCard } from './InteractionCards';

type QuestionItem = Extract<ChatItem, { kind: 'question' }>;

function question(frame: Record<string, unknown>, extra: Partial<QuestionItem> = {}): QuestionItem {
  const parsed = parseQuestion(frame);
  return {
    kind: 'question',
    id: 'q-item',
    runId: 'r1',
    questionId: 'q1',
    question: 'Which database?',
    questionKind: parsed.questionKind,
    options: parsed.options,
    multiSelect: parsed.multiSelect,
    allowOther: true,
    allowSkip: true,
    status: 'pending',
    ...extra,
  };
}

const options = [
  { label: 'Postgres', description: '' },
  { label: 'Sqlite', description: '' },
  { label: 'Mysql', description: '' },
];

beforeAll(() => {
  localStorage.setItem('mux.dashboard.locale', 'en');
  initI18n();
});
afterEach(cleanup);

describe('AskUserCard', () => {
  it('answers a single-choice question with one label', () => {
    const onAnswer = vi.fn();
    render(<AskUserCard item={question({ options })} onAnswer={onAnswer} />);
    expect(screen.getAllByRole('radio')).toHaveLength(3);
    fireEvent.click(screen.getByLabelText('Postgres'));
    fireEvent.click(screen.getByLabelText('Sqlite'));
    fireEvent.click(screen.getByRole('button', { name: 'Answer' }));
    expect(onAnswer).toHaveBeenCalledWith({ answers: ['Sqlite'], other: '', skip: false });
  });

  it('answers a multi-select question with every checked label', () => {
    const onAnswer = vi.fn();
    render(<AskUserCard item={question({ options, multiSelect: true })} onAnswer={onAnswer} />);
    expect(screen.getAllByRole('checkbox')).toHaveLength(3);
    fireEvent.click(screen.getByLabelText('Postgres'));
    fireEvent.click(screen.getByLabelText('Mysql'));
    fireEvent.click(screen.getByRole('button', { name: 'Answer' }));
    expect(onAnswer).toHaveBeenCalledWith({ answers: ['Postgres', 'Mysql'], other: '', skip: false });
  });

  it('sends free text under Other', () => {
    const onAnswer = vi.fn();
    render(<AskUserCard item={question({ options })} onAnswer={onAnswer} />);
    fireEvent.change(screen.getByLabelText('Another answer'), { target: { value: 'DuckDB' } });
    fireEvent.click(screen.getByRole('button', { name: 'Answer' }));
    expect(onAnswer).toHaveBeenCalledWith({ answers: [], other: 'DuckDB', skip: false });
  });

  it('dismisses a question', () => {
    const onAnswer = vi.fn();
    render(<AskUserCard item={question({ options })} onAnswer={onAnswer} />);
    fireEvent.click(screen.getByRole('button', { name: 'Dismiss' }));
    expect(onAnswer).toHaveBeenCalledWith({ answers: [], other: '', skip: true });
  });

  it('shows a confirm question as Yes and No and sends the wire labels', () => {
    const onAnswer = vi.fn();
    render(<AskUserCard item={question({ kind: 'confirm' }, { allowOther: false })} onAnswer={onAnswer} />);
    expect(screen.queryAllByRole('radio')).toHaveLength(0);
    expect(screen.queryByRole('button', { name: 'Answer' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'No' }));
    expect(onAnswer).toHaveBeenCalledWith({ answers: ['No'], other: '', skip: false });
  });

  it('displays a confirm answer in the page language', async () => {
    const i18n = initI18n();
    await i18n.changeLanguage('de');
    render(<AskUserCard item={question({ kind: 'confirm' }, { status: 'answered', answer: 'Yes' })} onAnswer={vi.fn()} />);
    expect(screen.getByText(/Ja/)).toBeTruthy();
    await i18n.changeLanguage('en');
  });
});
