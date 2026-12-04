import * as vscode from 'vscode';
import { AskUserPickItem, AskUserStrings, AskUserUi } from './askUser';

/** The `ask_user` pickers on VS Code's quick pick and input box; both stay open when focus moves away. */
export function vscodeAskUserUi(): AskUserUi {
    return {
        pick: async (items, options) => {
            if (options.canPickMany) {
                return vscode.window.showQuickPick(items, { title: options.title, canPickMany: true, ignoreFocusOut: true, placeHolder: vscode.l10n.t('Choose one or more answers') });
            }

            const one = await vscode.window.showQuickPick<AskUserPickItem>(items, { title: options.title, ignoreFocusOut: true, placeHolder: vscode.l10n.t('Choose an answer') });
            return one ? [one] : undefined;
        },
        input: (options) => Promise.resolve(vscode.window.showInputBox({ title: options.title, prompt: options.prompt, ignoreFocusOut: true })),
    };
}

/** The localized `ask_user` text. The wire answers for a yes/no question stay `Yes` and `No`. */
export function askUserStrings(): AskUserStrings {
    return {
        yes: vscode.l10n.t('Yes'),
        no: vscode.l10n.t('No'),
        other: vscode.l10n.t('Other...'),
        otherPrompt: vscode.l10n.t('Type your answer'),
    };
}
