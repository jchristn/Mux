namespace Mux.Core.Interaction
{
    using System.Collections.Generic;

    /// <summary>
    /// A question the model asks the user mid-turn through the <c>ask_user</c> tool: the question, its kind, the
    /// options, and whether several may be chosen. A <see cref="AskUserKindEnum.Choice"/> question has 2 to 4 options
    /// from the model; a <see cref="AskUserKindEnum.Confirm"/> question always has exactly the options
    /// <see cref="YesLabel"/> and <see cref="NoLabel"/> and is single select. The user can always answer in free text
    /// instead ("Other").
    /// </summary>
    public sealed class AskUserRequest
    {
        #region Public-Members

        /// <summary>The option label (and wire value) a <see cref="AskUserKindEnum.Confirm"/> question uses for yes. Never localized.</summary>
        public const string YesLabel = "Yes";

        /// <summary>The option label (and wire value) a <see cref="AskUserKindEnum.Confirm"/> question uses for no. Never localized.</summary>
        public const string NoLabel = "No";

        /// <summary>The wire name of <see cref="AskUserKindEnum.Choice"/>.</summary>
        public const string ChoiceKindName = "choice";

        /// <summary>The wire name of <see cref="AskUserKindEnum.Confirm"/>.</summary>
        public const string ConfirmKindName = "confirm";

        /// <summary>The question. Never null.</summary>
        public string Question { get; set; } = string.Empty;

        /// <summary>The question's kind. Defaults to <see cref="AskUserKindEnum.Choice"/>.</summary>
        public AskUserKindEnum Kind { get; set; } = AskUserKindEnum.Choice;

        /// <summary>The wire name of <see cref="Kind"/>: <c>choice</c> or <c>confirm</c>. Never null.</summary>
        public string KindName => Kind == AskUserKindEnum.Confirm ? ConfirmKindName : ChoiceKindName;

        /// <summary>The options, in the order the model gave them (Yes then No for a confirm question). Never null.</summary>
        public List<AskUserOption> Options { get; set; } = new List<AskUserOption>();

        /// <summary>Whether the user may pick more than one option. Always false for a confirm question.</summary>
        public bool MultiSelect { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Creates a yes/no question with the options <see cref="YesLabel"/> and <see cref="NoLabel"/>.
        /// </summary>
        /// <param name="question">The question. Null is treated as empty.</param>
        /// <returns>The request.</returns>
        public static AskUserRequest Confirm(string question)
        {
            AskUserRequest request = new AskUserRequest { Question = question ?? string.Empty, Kind = AskUserKindEnum.Confirm };
            request.Options.Add(new AskUserOption { Label = YesLabel });
            request.Options.Add(new AskUserOption { Label = NoLabel });
            return request;
        }

        #endregion
    }
}
