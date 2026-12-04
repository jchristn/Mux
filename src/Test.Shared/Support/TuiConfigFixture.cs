namespace Test.Shared.Support
{
    using System.Collections.Generic;
    using Mux.Cli.App;
    using Mux.Core.Models;

    /// <summary>
    /// A terminal shell running over a temporary configuration directory, with the endpoints and prompt profiles the
    /// shell applied to its session recorded in order.
    /// </summary>
    internal sealed class TuiConfigFixture
    {
        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="directory">The configuration directory.</param>
        /// <param name="app">The shell.</param>
        /// <param name="selected">The endpoints applied to the session, in order.</param>
        /// <param name="profiles">The prompt profiles applied to the session, in order.</param>
        internal TuiConfigFixture(string directory, MuxTuiApp app, List<EndpointConfig> selected, List<PromptProfile> profiles)
        {
            Directory = directory;
            App = app;
            Selected = selected;
            Profiles = profiles;
        }

        /// <summary>The configuration directory.</summary>
        internal string Directory { get; }

        /// <summary>The shell.</summary>
        internal MuxTuiApp App { get; }

        /// <summary>The endpoints applied to the session, in order.</summary>
        internal List<EndpointConfig> Selected { get; }

        /// <summary>The prompt profiles applied to the session, in order.</summary>
        internal List<PromptProfile> Profiles { get; }
    }
}
