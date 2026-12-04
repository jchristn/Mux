namespace Mux.Server.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The 2.x error shape <c>{ "Error", "Message" }</c>, used only for the <c>426</c> answer to <c>/v1.0</c> requests so
    /// a 2.x client shows a readable message (D12, D27).
    /// </summary>
    public class LegacyErrorResponse
    {
        #region Public-Members

        /// <summary>
        /// The error code. Never null.
        /// </summary>
        [JsonPropertyName("Error")]
        public string Error
        {
            get { return _Error; }
            set { _Error = value ?? String.Empty; }
        }

        /// <summary>
        /// The message. Never null.
        /// </summary>
        [JsonPropertyName("Message")]
        public string Message
        {
            get { return _Message; }
            set { _Message = value ?? String.Empty; }
        }

        #endregion

        #region Private-Members

        private string _Error = String.Empty;
        private string _Message = String.Empty;

        #endregion
    }
}
