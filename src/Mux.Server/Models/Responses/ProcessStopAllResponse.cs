namespace Mux.Server.Models
{
    /// <summary>
    /// Answer of <c>POST /v3.0/api/processes/stop-all</c>.
    /// </summary>
    public class ProcessStopAllResponse
    {
        /// <summary>How many running processes were stopped.</summary>
        public int StoppedCount { get; set; } = 0;
    }
}
