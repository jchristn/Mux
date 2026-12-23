namespace Mux.Core.Agent
{
    using Mux.Core.Enums;

    /// <summary>
    /// A routing rule chose a different endpoint for the run's next model call (or chose the first endpoint of a
    /// routed run). Surfaces show it as a transcript notice.
    /// </summary>
    public class RouteSelectedEvent : AgentEvent
    {
        #region Public-Members

        /// <summary>The routing profile. Never null.</summary>
        public string Profile { get; set; } = string.Empty;

        /// <summary>The rule's label (its name, <c>rule N</c>, or <c>default</c>). Never null.</summary>
        public string Rule { get; set; } = string.Empty;

        /// <summary>The endpoint the call goes to. Never null.</summary>
        public string EndpointName { get; set; } = string.Empty;

        /// <summary>The model the call uses. Never null.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>The call kind (<c>main</c>, <c>compaction</c>, <c>summary</c>, or <c>title</c>). Never null.</summary>
        public string CallKind { get; set; } = "main";

        /// <summary>Set when the matched rule's endpoint is not configured and the run's own endpoint is used.</summary>
        public string? Warning { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="RouteSelectedEvent"/> class.
        /// </summary>
        public RouteSelectedEvent()
        {
            EventType = AgentEventTypeEnum.RouteSelected;
        }

        #endregion
    }
}
