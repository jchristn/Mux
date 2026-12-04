/**
 * Answers an `ask_user` question from a run: a choice question becomes a quick pick (single or multi-select, each
 * option with its description, plus an "Other" entry that asks for free text), a `confirm` question becomes a yes/no
 * pick. Closing the pick dismisses the question. No `vscode` reference: the picker and input box come in through
 * {@link AskUserUi}, so the flow is unit-tested directly.
 */

import { askUserKind, askUserOptions, confirmAnswer, type AskUserAnswer, type AskUserEvent } from '@mux/sdk/rest';

/** One entry of the question's quick pick. */
export interface AskUserPickItem {
    /** The text shown (localized for the yes/no entries). */
    label: string;

    /** The option's description, when it has one. */
    description?: string;

    /** The wire value sent when chosen: an option label, or `Yes`/`No` for a confirm question. */
    value: string;

    /** True for the "Other" entry, which asks for free text. */
    other?: boolean;
}

/** The pickers the flow uses; the extension passes VS Code's quick pick and input box. */
export interface AskUserUi {
    /** Shows the entries; resolves with the chosen ones, or undefined when the user closes the pick. */
    pick(items: AskUserPickItem[], options: { title: string; canPickMany: boolean }): Promise<AskUserPickItem[] | undefined>;

    /** Asks for free text; resolves with it, or undefined when the user closes the box. */
    input(options: { title: string; prompt: string }): Promise<string | undefined>;
}

/** The localized text the flow shows. */
export interface AskUserStrings {
    /** The yes entry of a confirm question. */
    yes: string;

    /** The no entry of a confirm question. */
    no: string;

    /** The "Other" entry. */
    other: string;

    /** The prompt of the free-text box. */
    otherPrompt: string;
}

/** Shows the question and resolves with the answer to send; a closed pick or box dismisses (`skip`). */
export async function promptAskUser(event: AskUserEvent, ui: AskUserUi, strings: AskUserStrings): Promise<AskUserAnswer> {
    const title = event.question;
    if (askUserKind(event) === 'confirm') {
        const yes = confirmAnswer(true).answers?.[0] ?? 'Yes';
        const no = confirmAnswer(false).answers?.[0] ?? 'No';
        const picked = await ui.pick([{ label: strings.yes, value: yes }, { label: strings.no, value: no }], { title, canPickMany: false });
        if (!picked || picked.length === 0) {
            return { skip: true };
        }

        return confirmAnswer(picked[0].value === yes);
    }

    const items: AskUserPickItem[] = askUserOptions(event).map((o) => ({ label: o.label, description: o.description, value: o.label }));
    if (event.allowOther !== false) {
        items.push({ label: strings.other, value: '', other: true });
    }

    const picked = await ui.pick(items, { title, canPickMany: event.multiSelect === true });
    if (!picked || picked.length === 0) {
        return { skip: true };
    }

    const answers = picked.filter((p) => !p.other).map((p) => p.value);
    if (!picked.some((p) => p.other)) {
        return { answers };
    }

    const text = await ui.input({ title, prompt: strings.otherPrompt });
    if (text === undefined || text.trim().length === 0) {
        return answers.length > 0 ? { answers } : { skip: true };
    }

    return { answers, other: text.trim() };
}
