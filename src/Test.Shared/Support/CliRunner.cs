namespace Test.Shared.Support
{
    using System;
    using System.IO;

    /// <summary>
    /// Runs <c>Mux.Cli.Program.Main</c> in process with stdout and stderr captured. Not thread safe: it swaps
    /// <see cref="Console.Out"/> and <see cref="Console.Error"/>, so callers run one invocation at a time.
    /// </summary>
    public static class CliRunner
    {
        /// <summary>
        /// Run the CLI with the given arguments.
        /// </summary>
        /// <param name="args">Command-line arguments. Must not be null.</param>
        /// <returns>The exit code and the captured output.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is null.</exception>
        public static CliInvocationResult Invoke(string[] args)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            TextWriter originalOut = Console.Out;
            TextWriter originalErr = Console.Error;
            StringWriter stdout = new StringWriter();
            StringWriter stderr = new StringWriter();
            try
            {
                Console.SetOut(stdout);
                Console.SetError(stderr);
                int exitCode = Mux.Cli.Program.Main(args);
                return new CliInvocationResult(exitCode, stdout.ToString(), stderr.ToString());
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalErr);
            }
        }
    }
}
