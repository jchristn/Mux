namespace Mux.Core.McpImport
{
    /// <summary>
    /// The answer a user gave about one configuration file, remembered so mux never asks twice.
    /// </summary>
    public enum McpImportDecisionEnum
    {
        /// <summary>
        /// The user imported from the file.
        /// </summary>
        Accepted,

        /// <summary>
        /// The user said no to the file.
        /// </summary>
        Declined
    }
}
