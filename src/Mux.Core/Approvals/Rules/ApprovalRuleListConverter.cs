namespace Mux.Core.Approvals.Rules
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Mux.Core.Enums;

    /// <summary>
    /// Reads an <c>approvalRules</c> array tolerantly, so a hand-edited rule can never make the whole settings file
    /// unreadable: entries that are not objects are skipped, property names and action values are matched without
    /// regard to case, <c>hard-deny</c> is read as a hard deny, and an unknown action reads as <c>ask</c> (the safe
    /// choice: the call is prompted for, never silently approved). Writes the rules as plain objects with lowercase
    /// actions. Thread safe (stateless).
    /// </summary>
    public sealed class ApprovalRuleListConverter : JsonConverter<List<ApprovalRule>>
    {
        #region Public-Methods

        /// <summary>
        /// Read the array.
        /// </summary>
        /// <param name="reader">The reader.</param>
        /// <param name="typeToConvert">The target type.</param>
        /// <param name="options">The serializer options.</param>
        /// <returns>The rules; empty for null or a non-array value. Never null.</returns>
        public override List<ApprovalRule> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            List<ApprovalRule> rules = new List<ApprovalRule>();
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return rules;

            foreach (JsonElement item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                rules.Add(ReadRule(item));
            }

            return rules;
        }

        /// <summary>
        /// Write the array.
        /// </summary>
        /// <param name="writer">The writer.</param>
        /// <param name="value">The rules; null writes an empty array.</param>
        /// <param name="options">The serializer options.</param>
        public override void Write(Utf8JsonWriter writer, List<ApprovalRule> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            if (value != null)
            {
                foreach (ApprovalRule rule in value)
                {
                    if (rule == null) continue;
                    writer.WriteStartObject();
                    writer.WriteString("tool", rule.Tool);
                    if (rule.Pattern != null) writer.WriteString("pattern", rule.Pattern);
                    writer.WriteString("action", rule.Action == ApprovalRuleActionEnum.Allow ? "allow" : rule.Action == ApprovalRuleActionEnum.Deny ? "deny" : "ask");
                    if (rule.Hard) writer.WriteBoolean("hard", true);
                    if (!string.IsNullOrEmpty(rule.Description)) writer.WriteString("description", rule.Description);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
        }

        #endregion

        #region Private-Methods

        private static ApprovalRule ReadRule(JsonElement item)
        {
            string tool = "*";
            string? pattern = null;
            string? description = null;
            ApprovalRuleActionEnum action = ApprovalRuleActionEnum.Ask;
            bool hard = false;
            bool hardFromAction = false;

            foreach (JsonProperty property in item.EnumerateObject())
            {
                string name = property.Name.ToLowerInvariant();
                JsonElement value = property.Value;
                if (name == "tool" && value.ValueKind == JsonValueKind.String) tool = value.GetString() ?? "*";
                else if (name == "pattern" && value.ValueKind == JsonValueKind.String) pattern = value.GetString();
                else if (name == "description" && value.ValueKind == JsonValueKind.String) description = value.GetString();
                else if (name == "hard" && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)) hard = value.GetBoolean();
                else if (name == "action") action = ReadAction(value, out hardFromAction);
            }

            return new ApprovalRule(tool, pattern, action, (hard || hardFromAction) && action == ApprovalRuleActionEnum.Deny) { Description = description };
        }

        private static ApprovalRuleActionEnum ReadAction(JsonElement value, out bool hard)
        {
            hard = false;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && Enum.IsDefined(typeof(ApprovalRuleActionEnum), number))
            {
                return (ApprovalRuleActionEnum)number;
            }

            if (value.ValueKind == JsonValueKind.String && ApprovalRuleEditing.TryParseAction(value.GetString(), out ApprovalRuleActionEnum parsed, out bool parsedHard))
            {
                hard = parsedHard;
                return parsed;
            }

            return ApprovalRuleActionEnum.Ask;
        }

        #endregion
    }
}
