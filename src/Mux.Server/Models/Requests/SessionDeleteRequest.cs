namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Body of <c>POST /v3.0/api/sessions/delete</c>: the sessions to delete in one call.
    /// </summary>
    public class SessionDeleteRequest
    {
        #region Public-Members

        /// <summary>
        /// The session ids to delete. Ids that name no session are skipped. Never null after deserialization.
        /// </summary>
        public List<string> Ids
        {
            get { return _Ids; }
            set { _Ids = value ?? new List<string>(); }
        }

        #endregion

        #region Private-Members

        private List<string> _Ids = new List<string>();

        #endregion
    }
}
