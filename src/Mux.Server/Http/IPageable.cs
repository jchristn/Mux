namespace Mux.Server.Http
{
    using WatsonWebserver.Core;

    /// <summary>
    /// A collection result that can be cut into one page by the request's list query (<c>pageNumber</c>,
    /// <c>pageSize</c>, <c>q</c>).
    /// </summary>
    public interface IPageable
    {
        /// <summary>
        /// The page the request asks for.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>A <c>PagedResult</c>.</returns>
        object ToPage(HttpContextBase ctx);
    }
}
