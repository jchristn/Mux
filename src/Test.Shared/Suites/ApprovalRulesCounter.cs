namespace Test.Shared.Suites
{
    /// <summary>
    /// A mutable count shared with a callback in the approval rules router tests.
    /// </summary>
    internal sealed class ApprovalRulesCounter
    {
        /// <summary>
        /// The count so far.
        /// </summary>
        public int Value { get; set; }
    }
}
