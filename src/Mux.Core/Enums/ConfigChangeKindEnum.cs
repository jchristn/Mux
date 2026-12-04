namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;

    /// <summary>
    /// The operation a configuration mutations service (<see cref="Mux.Core.ConfigRecords.ConfigRecordMutations{TDocument, TRecord}"/>
    /// or <see cref="Mux.Core.ConfigRecords.ConfigMapMutations{TDocument, TValue}"/>) applied.
    /// </summary>
    public enum ConfigChangeKindEnum
    {
        /// <summary>A record was added.</summary>
        [EnumMember(Value = "add")]
        Add,

        /// <summary>One record was replaced, keeping its id.</summary>
        [EnumMember(Value = "replace")]
        Replace,

        /// <summary>One record was deleted.</summary>
        [EnumMember(Value = "delete")]
        Delete,

        /// <summary>The whole list or map was replaced (the transitional whole-collection routes).</summary>
        [EnumMember(Value = "replaceAll")]
        ReplaceAll,

        /// <summary>One record became the active one (prompt profiles).</summary>
        [EnumMember(Value = "setActive")]
        SetActive,

        /// <summary>One record became the default (search providers).</summary>
        [EnumMember(Value = "setDefault")]
        SetDefault,

        /// <summary>Options stored beside the records changed (for example whether web search is enabled).</summary>
        [EnumMember(Value = "setOptions")]
        SetOptions,

        /// <summary>One keyed entry was set (keybindings, pricing).</summary>
        [EnumMember(Value = "set")]
        Set,

        /// <summary>One keyed entry was removed (keybindings, pricing).</summary>
        [EnumMember(Value = "remove")]
        Remove
    }
}
