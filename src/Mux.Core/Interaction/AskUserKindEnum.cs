namespace Mux.Core.Interaction
{
    /// <summary>
    /// The shape of an <c>ask_user</c> question. On the wire (tool arguments, frames, events, DTOs) the values are the
    /// lowercase names <c>choice</c> and <c>confirm</c>; see <see cref="AskUserRequest.KindName"/>.
    /// </summary>
    public enum AskUserKindEnum
    {
        /// <summary>A multiple-choice question with 2 to 4 options, optionally multi-select (the default).</summary>
        Choice = 0,

        /// <summary>A yes/no question: the options are always <c>Yes</c> and <c>No</c>, single select.</summary>
        Confirm = 1
    }
}
