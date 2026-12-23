namespace Mux.Cli.Commands
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Documents a positional argument mapping for mux's local command parser.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class CommandArgumentAttribute : Attribute
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CommandArgumentAttribute"/> class.
        /// </summary>
        /// <param name="position">The positional argument index.</param>
        /// <param name="template">The argument template.</param>
        public CommandArgumentAttribute(int position, string template)
        {
            Position = position;
            Template = template ?? string.Empty;
        }

        /// <summary>
        /// The positional argument index.
        /// </summary>
        public int Position { get; }

        /// <summary>
        /// The argument template.
        /// </summary>
        public string Template { get; }
    }
}
