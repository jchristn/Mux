namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;

    /// <summary>
    /// What a configuration file watcher found when a watched file changed on disk.
    /// </summary>
    public enum ConfigFileChangeKindEnum
    {
        /// <summary>The file was created or its content changed, and it parses.</summary>
        [EnumMember(Value = "changed")]
        Changed,

        /// <summary>The file was removed.</summary>
        [EnumMember(Value = "removed")]
        Removed,

        /// <summary>The file changed but does not parse (for example a hand edit in progress).</summary>
        [EnumMember(Value = "invalid")]
        Invalid
    }
}
