namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Thrown when an approval rule list is not valid. <see cref="Errors"/> lists every problem.
    /// </summary>
    public sealed class ApprovalRuleValidationException : ArgumentException
    {
        #region Public-Members

        /// <summary>The problems, one message each (for example <c>rule 2: pattern contains a control character</c>). Never null.</summary>
        public IReadOnlyList<string> Errors { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ApprovalRuleValidationException"/> class.
        /// </summary>
        /// <param name="errors">The problems; null is treated as empty.</param>
        public ApprovalRuleValidationException(IReadOnlyList<string>? errors)
            : base("The approval rules are not valid: " + string.Join("; ", errors ?? Array.Empty<string>()))
        {
            Errors = errors ?? Array.Empty<string>();
        }

        #endregion
    }
}
