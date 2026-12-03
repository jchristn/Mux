namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;

    /// <summary>
    /// The operation an <see cref="Mux.Core.Endpoints.EndpointMutations"/> call applied.
    /// </summary>
    public enum EndpointChangeKindEnum
    {
        /// <summary>A new endpoint.</summary>
        [EnumMember(Value = "add")]
        Add,

        /// <summary>Named fields of one endpoint changed.</summary>
        [EnumMember(Value = "patch")]
        Patch,

        /// <summary>One endpoint renamed; its id is kept.</summary>
        [EnumMember(Value = "rename")]
        Rename,

        /// <summary>One endpoint removed.</summary>
        [EnumMember(Value = "delete")]
        Delete,

        /// <summary>A copy of an endpoint, with a new id and its secrets.</summary>
        [EnumMember(Value = "duplicate")]
        Duplicate,

        /// <summary>Several new endpoints at once (for example one per model found on a provider).</summary>
        [EnumMember(Value = "import")]
        Import,

        /// <summary>The default endpoint changed.</summary>
        [EnumMember(Value = "setDefault")]
        SetDefault,

        /// <summary>The reasoning effort of one endpoint changed.</summary>
        [EnumMember(Value = "setEffort")]
        SetEffort,

        /// <summary>Whether one endpoint shows the model's thinking changed.</summary>
        [EnumMember(Value = "setThinking")]
        SetThinking,

        /// <summary>Whether one endpoint is kept on this machine only (never synced) changed.</summary>
        [EnumMember(Value = "setExclude")]
        SetExclude
    }
}
