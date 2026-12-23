namespace Mux.Cli.Commands
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Documents an option mapping for mux's local command parser.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class CommandOptionAttribute : Attribute
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CommandOptionAttribute"/> class.
        /// </summary>
        /// <param name="template">The option template.</param>
        public CommandOptionAttribute(string template)
        {
            Template = template ?? string.Empty;
        }

        /// <summary>
        /// The option template.
        /// </summary>
        public string Template { get; }
    }
}
