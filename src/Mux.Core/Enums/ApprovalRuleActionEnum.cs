namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;
    using System.Text.Json.Serialization;

    /// <summary>
    /// What an approval rule does to a tool call it matches.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ApprovalRuleActionEnum
    {
        /// <summary>Approve the call without asking.</summary>
        [EnumMember(Value = "allow")]
        [JsonStringEnumMemberName("allow")]
        Allow = 0,

        /// <summary>Ask the user, even when the approval policy or an earlier grant would approve the call.</summary>
        [EnumMember(Value = "ask")]
        [JsonStringEnumMemberName("ask")]
        Ask = 1,

        /// <summary>Refuse the call without asking.</summary>
        [EnumMember(Value = "deny")]
        [JsonStringEnumMemberName("deny")]
        Deny = 2
    }
}
