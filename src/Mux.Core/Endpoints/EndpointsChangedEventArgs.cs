namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Enums;

    /// <summary>
    /// What <see cref="EndpointsFileWatcher"/> found when <c>endpoints.json</c> changed on disk. Carries ids and the
    /// kind of change only, never endpoint values or secrets, so it can be sent to any client as is.
    /// <para>Thread safety: not thread safe; treat an instance as read-only once raised.</para>
    /// </summary>
    public sealed class EndpointsChangedEventArgs : EventArgs
    {
        #region Public-Members

        /// <summary>What happened to the file.</summary>
        public ConfigFileChangeKindEnum Change { get; set; } = ConfigFileChangeKindEnum.Changed;

        /// <summary>
        /// Where the change came from. The watcher cannot tell writers apart, so it always reports
        /// <see cref="EndpointChangeOriginEnum.File"/>.
        /// </summary>
        public EndpointChangeOriginEnum Origin { get; set; } = EndpointChangeOriginEnum.File;

        /// <summary>
        /// The ids of the endpoints added, changed, or removed since the watcher last read the file, sorted. Endpoints
        /// without an id (a hand edit that left it out) are not listed; the next load assigns one and a second event
        /// follows. Empty when the file does not parse. Never null.
        /// </summary>
        public List<string> EndpointIds { get; set; } = new List<string>();

        /// <summary>
        /// The hash of the whole endpoint list now on disk (see <see cref="EndpointFields.ListHash"/>); empty when the
        /// file was removed or does not parse.
        /// </summary>
        public string ListHash { get; set; } = string.Empty;

        #endregion
    }
}
