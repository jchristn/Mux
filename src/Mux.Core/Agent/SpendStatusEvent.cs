namespace Mux.Core.Agent
{
    using Mux.Core.Enums;

    /// <summary>
    /// What the run and today have spent so far, emitted after each model call when a spend cap is set, and once with
    /// <see cref="UnpricedModel"/> when a model has no price (it then counts as $0).
    /// </summary>
    public class SpendStatusEvent : AgentEvent
    {
        #region Public-Members

        /// <summary>The run's spend so far, in US dollars.</summary>
        public double RunUsd { get; set; }

        /// <summary>Today's spend so far (earlier runs from usage telemetry plus this run), in US dollars.</summary>
        public double TodayUsd { get; set; }

        /// <summary>The per-run cap, or null when off.</summary>
        public double? MaxRunUsd { get; set; }

        /// <summary>The daily cap, or null when off.</summary>
        public double? MaxDailyUsd { get; set; }

        /// <summary>A model the pricing table has no price for (counted as $0), or null.</summary>
        public string? UnpricedModel { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="SpendStatusEvent"/> class.
        /// </summary>
        public SpendStatusEvent()
        {
            EventType = AgentEventTypeEnum.SpendStatus;
        }

        #endregion
    }
}
