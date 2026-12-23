namespace Mux.Cli
{
    using System.IO;

    /// <summary>
    /// A pass-through <see cref="TextWriter"/> that forwards every write to an inner writer while
    /// remembering whether the most recent write ended on a line break. Used to bracket command output
    /// with consistent spacing regardless of whether the command's last write terminated its line.
    /// </summary>
    internal sealed class OutputSpacingWriter : TextWriter
    {
        private readonly TextWriter _Inner;

        /// <summary>
        /// Initializes a new instance of the <see cref="OutputSpacingWriter"/> class.
        /// </summary>
        /// <param name="inner">The writer to forward output to.</param>
        public OutputSpacingWriter(TextWriter inner)
        {
            _Inner = inner;
        }

        /// <summary>
        /// True when the most recently written character was a line feed (or nothing has been written).
        /// </summary>
        public bool LastWriteEndedLine { get; private set; } = true;

        /// <inheritdoc />
        public override System.Text.Encoding Encoding => _Inner.Encoding;

        /// <inheritdoc />
        public override void Write(char value)
        {
            _Inner.Write(value);

            // Ignore carriage returns so a "\r\n" sequence is still recognized as ending a line.
            if (value != '\r')
            {
                LastWriteEndedLine = value == '\n';
            }
        }

        /// <inheritdoc />
        public override void Write(string? value)
        {
            _Inner.Write(value);

            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            char last = value[value.Length - 1];
            if (last != '\r')
            {
                LastWriteEndedLine = last == '\n';
            }
        }

        /// <inheritdoc />
        public override void Flush()
        {
            _Inner.Flush();
        }
    }
}
