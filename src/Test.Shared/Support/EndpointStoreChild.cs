namespace Test.Shared.Support
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Reflection;
    using Mux.Core.Endpoints;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// A second process for the endpoint store's cross-process cases: <c>Test.Automated</c> started with
    /// <see cref="Flag"/> adds endpoints to a configuration directory through <see cref="EndpointMutations"/> and exits.
    /// </summary>
    public static class EndpointStoreChild
    {
        #region Public-Members

        /// <summary>The command-line flag that runs the child instead of the suites.</summary>
        public const string Flag = "--endpoint-store-child";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Run the child: <c>--endpoint-store-child &lt;configDir&gt; &lt;namePrefix&gt; &lt;count&gt;</c> adds
        /// <c>count</c> endpoints named <c>namePrefix0</c> onward, one save each. A count of 0 adds until killed.
        /// </summary>
        /// <param name="args">The process arguments, starting with <see cref="Flag"/>.</param>
        /// <returns>0 on success, 2 for bad arguments.</returns>
        public static int Run(string[] args)
        {
            if (args == null || args.Length < 4 || !int.TryParse(args[3], out int count)) return 2;
            EndpointMutations mutations = new EndpointMutations(new EndpointStore(args[1]) { LockTimeout = TimeSpan.FromMinutes(1) }, EndpointChangeOriginEnum.Local);
            for (int i = 0; count == 0 || i < count; i++)
            {
                mutations.Add(new EndpointConfig { Name = args[2] + i, AdapterType = AdapterTypeEnum.Ollama, Model = "m" + i });
            }

            return 0;
        }

        /// <summary>
        /// The <c>Test.Automated</c> assembly to start as a child: the running one, or the one built beside this
        /// checkout for the current target framework.
        /// </summary>
        /// <returns>The assembly path, or null when it is not built.</returns>
        public static string? FindHost()
        {
            Assembly? entry = Assembly.GetEntryAssembly();
            if (entry != null && string.Equals(entry.GetName().Name, "Test.Automated", StringComparison.Ordinal)) return entry.Location;
            string framework = "net" + Environment.Version.Major + ".0";
            foreach (string configuration in new[] { "Debug", "Release" })
            {
                string path = RepositoryRoot.Combine("src/Test.Automated/bin/" + configuration + "/" + framework + "/Test.Automated.dll");
                if (File.Exists(path)) return path;
            }

            return null;
        }

        /// <summary>
        /// Start a child process.
        /// </summary>
        /// <param name="host">The <c>Test.Automated</c> assembly (see <see cref="FindHost"/>).</param>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="namePrefix">The endpoint name prefix.</param>
        /// <param name="count">How many endpoints to add; 0 adds until killed.</param>
        /// <returns>The started process.</returns>
        /// <exception cref="InvalidOperationException">The process did not start.</exception>
        public static Process Start(string host, string configDirectory, string namePrefix, int count)
        {
            ProcessStartInfo info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            info.ArgumentList.Add("exec");
            info.ArgumentList.Add(host);
            info.ArgumentList.Add(Flag);
            info.ArgumentList.Add(configDirectory);
            info.ArgumentList.Add(namePrefix);
            info.ArgumentList.Add(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Process.Start(info) ?? throw new InvalidOperationException("Could not start " + host + " as an endpoint store child.");
        }

        #endregion
    }
}
