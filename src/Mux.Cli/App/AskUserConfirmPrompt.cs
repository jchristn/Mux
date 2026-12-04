namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Builds the terminal prompt for a yes/no (<c>confirm</c>) <c>ask_user</c> question: rows for Yes, No, and a typed
    /// "Other" answer, with the single keys <c>y</c>, <c>n</c>, and <c>o</c> choosing a row directly. Row 0 is Yes and
    /// row 1 is No, matching the request's option order, so the chosen index maps straight to the wire label.
    /// </summary>
    internal static class AskUserConfirmPrompt
    {
        /// <summary>The hint appended to the question in the prompt's title.</summary>
        internal const string KeyHint = " (y/n)";

        /// <summary>
        /// Creates the prompt.
        /// </summary>
        /// <param name="question">The question. Must not be null.</param>
        /// <param name="yesText">The display text for Yes. Must not be null.</param>
        /// <param name="noText">The display text for No. Must not be null.</param>
        /// <param name="otherText">The display text for a typed answer. Must not be null.</param>
        /// <returns>The modal; it closes with 0 for Yes, 1 for No, 2 for Other, or -1 when dismissed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal static WideSelectModal Create(string question, string yesText, string noText, string otherText)
        {
            if (question == null) throw new ArgumentNullException(nameof(question));
            List<string> rows = new List<string>
            {
                yesText ?? throw new ArgumentNullException(nameof(yesText)),
                noText ?? throw new ArgumentNullException(nameof(noText)),
                otherText ?? throw new ArgumentNullException(nameof(otherText))
            };
            Dictionary<char, int> keys = new Dictionary<char, int>
            {
                ['y'] = 0, ['Y'] = 0,
                ['n'] = 1, ['N'] = 1,
                ['o'] = 2, ['O'] = 2
            };
            return WideSelectModal.Fit(question + KeyHint, rows, keys);
        }
    }
}
