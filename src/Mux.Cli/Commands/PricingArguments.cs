namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Core.Enums;

    /// <summary>
    /// The parsed arguments of <c>mux pricing</c> (see <see cref="PricingCommand"/>). <c>--config-dir</c> is accepted and
    /// skipped: the program applies it before dispatch.
    /// </summary>
    public sealed class PricingArguments
    {
        #region Public-Members

        /// <summary>The action: <c>status</c> (default), <c>source</c>, <c>refresh</c>, <c>show</c>, <c>providers</c>, or <c>estimate</c>; anything else is kept lowercase and rejected by the command.</summary>
        public string Action { get; private set; } = "status";

        /// <summary>The action's operand (a source name or model id), or null.</summary>
        public string? Target { get; private set; }

        /// <summary>Whether <c>--output-format json</c> was given.</summary>
        public bool Json { get; private set; }

        /// <summary>Whether <c>--no-refresh</c> was given (for <c>source</c>).</summary>
        public bool NoRefresh { get; private set; }

        /// <summary>The <c>--adapter</c> value (for <c>show</c>), or null.</summary>
        public AdapterTypeEnum? Adapter { get; private set; }

        /// <summary>The <c>--provider</c> value (for <c>estimate</c>), or null.</summary>
        public string? Provider { get; private set; }

        /// <summary>The <c>--model</c> value (for <c>estimate</c>), or the <c>show</c> target.</summary>
        public string? Model { get; private set; }

        /// <summary>The <c>--input</c> token count; 0 when absent.</summary>
        public long InputTokens { get; private set; }

        /// <summary>The <c>--cached</c> token count; 0 when absent.</summary>
        public long CachedTokens { get; private set; }

        /// <summary>The <c>--cache-write</c> token count; 0 when absent.</summary>
        public long CacheWriteTokens { get; private set; }

        /// <summary>The <c>--output</c> token count; 0 when absent.</summary>
        public long OutputTokens { get; private set; }

        /// <summary>The <c>--date</c> value (UTC), or null for now.</summary>
        public DateTime? Date { get; private set; }

        /// <summary>The first argument that could not be parsed, or null when every argument parsed.</summary>
        public string? Error { get; private set; }

        #endregion

        #region Constructors-and-Factories

        private PricingArguments()
        {
        }

        /// <summary>
        /// Parse the arguments after <c>pricing</c>.
        /// </summary>
        /// <param name="args">The arguments.</param>
        /// <returns>The parsed arguments; <see cref="Error"/> names the first bad one.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
        public static PricingArguments Parse(string[] args)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            PricingArguments parsed = new PricingArguments();
            List<string> positional = new List<string>();
            for (int i = 0; i < args.Length && parsed.Error == null; i++)
            {
                string arg = args[i];
                bool hasValue = i + 1 < args.Length;
                if (arg == "--output-format" && hasValue)
                {
                    string format = args[++i];
                    if (String.Equals(format, "json", StringComparison.OrdinalIgnoreCase)) parsed.Json = true;
                    else if (!String.Equals(format, "text", StringComparison.OrdinalIgnoreCase)) parsed.Error = format;
                }
                else if (String.Equals(arg, "--config-dir", StringComparison.OrdinalIgnoreCase) && hasValue) i++;
                else if (arg.StartsWith("--config-dir=", StringComparison.OrdinalIgnoreCase)) continue;
                else if (arg == "--json") parsed.Json = true;
                else if (arg == "--no-refresh") parsed.NoRefresh = true;
                else if (arg == "--adapter" && hasValue)
                {
                    string value = args[++i];
                    if (AdapterTypeEnumConverter.TryParse(value, out AdapterTypeEnum adapter)) parsed.Adapter = adapter;
                    else parsed.Error = value;
                }
                else if (arg == "--provider" && hasValue) parsed.Provider = args[++i];
                else if (arg == "--model" && hasValue) parsed.Model = args[++i];
                else if (arg == "--input" && hasValue) parsed.InputTokens = Count(args[++i], parsed);
                else if (arg == "--cached" && hasValue) parsed.CachedTokens = Count(args[++i], parsed);
                else if (arg == "--cache-write" && hasValue) parsed.CacheWriteTokens = Count(args[++i], parsed);
                else if (arg == "--output" && hasValue) parsed.OutputTokens = Count(args[++i], parsed);
                else if (arg == "--date" && hasValue)
                {
                    string value = args[++i];
                    if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime date)) parsed.Date = date;
                    else parsed.Error = value;
                }
                else if (arg.StartsWith("-", StringComparison.Ordinal)) parsed.Error = arg;
                else positional.Add(arg);
            }

            if (positional.Count > 0) parsed.Action = positional[0].ToLowerInvariant();
            if (positional.Count > 1) parsed.Target = positional[1].Trim();
            if (positional.Count > 2 && parsed.Error == null) parsed.Error = positional[2];
            if (parsed.Action == "show" && parsed.Target == null && !String.IsNullOrWhiteSpace(parsed.Model)) parsed.Target = parsed.Model;
            return parsed;
        }

        #endregion

        #region Private-Methods

        private static long Count(string value, PricingArguments parsed)
        {
            if (Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long count)) return count;
            parsed.Error = value;
            return 0;
        }

        #endregion
    }
}
